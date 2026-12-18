using System.Text.Json;
using Application.Entities;
using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using WebApi;

public static class DatabaseChecks
{
    public static async Task Run(string connection, Action<bool, string> check)
    {
        await GuestStorageMigrationChecks.Run(connection, check);
        // Always create and drop a unique disposable database, never migrate the configured application DB.
        var cs = new NpgsqlConnectionStringBuilder(connection) { Database = "assistant_checks_" + Guid.NewGuid().ToString("N") };
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(cs.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("TRUNCATE corebackend.events, corebackend.logins, corebackend.roles RESTART IDENTITY CASCADE");
            await db.Database.ExecuteSqlRawAsync("""
                WITH e AS (INSERT INTO corebackend.events(id,name,event_date,owner_id,created_at,is_archived) VALUES (1,'Assistant test',CURRENT_DATE,1,now(),false)),
                l AS (INSERT INTO corebackend.logins(id,login,password_hash,created_at,must_change_password) VALUES(1,'test','test',now(),false)),
                r AS (INSERT INTO corebackend.roles(id,name,created_at) VALUES(1,'test',now())),
                g AS (INSERT INTO corebackend.groups(id,event_id,name,quota,created_at) VALUES(1,1,'Root',100,now()))
                INSERT INTO corebackend.users(id,login_id,event_id,role_id,group_id,name,surname,created_at) VALUES(1,1,1,1,1,'Test','Test',now());
                INSERT INTO corebackend.groups(id,event_id,parent_group_id,name,quota,created_at) VALUES(2,1,1,'Allowed',40,now()),(3,1,1,'Sibling',30,now()),(4,1,2,'Child',10,now());
                INSERT INTO corebackend.events(id,name,event_date,owner_id,created_at,is_archived) VALUES(2,'Other event',CURRENT_DATE,1,now(),false);
                INSERT INTO corebackend.groups(id,event_id,name,quota,created_at) VALUES(5,2,'Other event root',100,now());
                """);
            db.Placements.AddRange(
                new Placement { Id = 1, EventId = 1, GroupId = 2, Name = "Allowed seat", Quota = 10 },
                new Placement { Id = 2, EventId = 1, GroupId = 3, Name = "Sibling seat", Quota = 20 });
            await db.SaveChangesAsync();
            Guest Guest(long id, long group, string name, long eventId = 1, bool deleted = false) => new() {
                Id = id, EventId = eventId, GroupId = group, Name = name, CreatedByUserId = 1,
                Status = "approved", CreatedAt = DateTimeOffset.UtcNow, IsDeleted = deleted,
                Email = "secret@example.com", Phone = "+70000000000", PlacementId = group == 2 ? 1 : null,
                PlacementSeatNumber = group == 2 ? (int)id : null
            };
            db.Guests.AddRange(Guest(1, 2, "Alice Allowed"), Guest(2, 4, "Alice Child"), Guest(3, 3, "Alice Sibling"), Guest(4, 5, "Alice Other", 2), Guest(5, 2, "Alice Deleted", deleted: true));
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var user = new User { Id = 1, LoginId = 1, EventId = 1, GroupId = 2, Name = "Test", Surname = "Test" };
            var membership = Stub<IUserService>.Create((_, args) => Task.FromResult<User?>((long)args![1]! == 1 ? user : null));
            var permissions = Stub<IPermissionService>.Create((_, _) => Task.FromResult(new List<string> { "create_group" }));
            var tools = new AssistantTools(db, membership, permissions);
            async Task<JsonElement> Call(string name, string args = "{}", long eventId = 1) => JsonSerializer.SerializeToElement(await tools.ExecuteAsync(name, JsonSerializer.Deserialize<JsonElement>(args), 1, eventId, default));
            var summary = await Call("get_event_summary");
            check(summary.GetProperty("total").GetInt32() == 2, "PostgreSQL summary excludes deleted, sibling and foreign guests");
            var search = await Call("search_guests", "{\"query\":\"alice\"}");
            check(search.GetProperty("total").GetInt32() == 2, "PostgreSQL case-insensitive scoped search");
            check(!search.GetRawText().Contains("secret@example.com") && !search.GetRawText().Contains("+70000000000"), "PostgreSQL projection excludes contacts");
            var guestList = await Call("list_guests");
            check(guestList.GetProperty("total").GetInt32() == 2
                && guestList.GetProperty("items")[0].GetProperty("Name").GetString() == "Alice Allowed"
                && guestList.GetProperty("items")[1].GetProperty("Name").GetString() == "Alice Child",
                "PostgreSQL guest list is sorted and restricted to the current group branch");
            check(!guestList.GetRawText().Contains("secret@example.com") && !guestList.GetRawText().Contains("+70000000000"),
                "PostgreSQL guest list excludes contacts");
            db.Guests.AddRange(Enumerable.Range(0, 101).Select(index => Guest(100 + index, 4, $"Bulk guest {index:D3}")));
            await db.SaveChangesAsync();
            var longGuestList = await Call("list_guests");
            check(longGuestList.GetProperty("total").GetInt32() == 103
                && longGuestList.GetProperty("items").GetArrayLength() == 100
                && longGuestList.GetProperty("truncated").GetBoolean(),
                "PostgreSQL guest list reports total and truncates after 100 items");
            var groups = await Call("get_groups");
            check(groups.GetProperty("total").GetInt32() == 2, "PostgreSQL group scope excludes siblings and other events");
            var placements = await Call("get_placements");
            check(placements.GetProperty("total").GetInt32() == 1
                && placements.GetProperty("totalSeats").GetInt32() == 10
                && placements.GetProperty("occupiedSeats").GetInt32() == 1
                && placements.GetProperty("availableSeats").GetInt32() == 9
                && placements.GetProperty("items")[0].GetProperty("occupiedSeats").GetInt32() == 1
                && placements.GetProperty("items")[0].GetProperty("occupiedSeatNumbers")[0].GetInt32() == 1
                && placements.GetProperty("items")[0].GetProperty("availableSeatNumbers")[0].GetInt32() == 2,
                "PostgreSQL placement availability excludes deleted guests");
            var neighborGuest = Guest(6, 2, "Bob Neighbor");
            neighborGuest.PlacementSeatNumber = 2;
            db.Guests.Add(neighborGuest);
            await db.SaveChangesAsync();
            var neighbors = await Call("get_guest_neighbors", "{\"query\":\"Alice Allowed\"}");
            check(neighbors.GetProperty("seated").GetBoolean()
                && neighbors.GetProperty("adjacentSeats")[0].GetProperty("guest").GetProperty("Name").GetString() == "Bob Neighbor"
                && neighbors.GetProperty("availableAdjacentSeatNumbers")[0].GetInt32() == 10,
                "PostgreSQL table neighbors include occupied next seat and circular free previous seat");
            check((await Call("search_guests", "{\"query\":\"alice\"}", 2)).GetProperty("error").GetString() == "access_denied", "PostgreSQL foreign event denied");
            check((await Call("search_guests", "{\"query\":\"a\"}")).GetProperty("error").GetString() == "query_length", "short query rejected");
            check((await Call("search_guests", "{\"query\":\"' OR 1=1 --\"}")).GetProperty("total").GetInt32() == 0, "SQL-like query treated as literal text");

            var catalogPermissions = Stub<IPermissionService>.Create((method, _) => method.Name switch
            {
                "HasPermissionAsync" or "HasPermissionInAnyEventAsync" => Task.FromResult(true),
                "GetUserPermissionsAsync" => Task.FromResult(new List<string> { "create_guest" }),
                _ => throw new NotSupportedException(method.Name)
            });
            var catalog = new AssistantActionCatalog(membership, catalogPermissions, db);
            db.Categories.Add(new Category { Id = 1, EventId = 1, Name = "Only category", Color = "#292962", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            var minimalCreate = await catalog.BuildAsync(JsonSerializer.Deserialize<JsonElement>(
                "{\"operation\":\"create_guest\",\"data\":{\"body\":{\"name\":\"Minimal guest\"}}}"), 1, 1);
            check(minimalCreate.Request.Body!.Value.GetProperty("categoryId").GetInt64() == 1
                && minimalCreate.Request.Body!.Value.GetProperty("groupId").GetInt64() == user.GroupId,
                "single category and current group complete minimal guest creation");
            check(minimalCreate.CompactSummary is not null
                && minimalCreate.CompactSummary.Contains("категория «Only category»")
                && minimalCreate.CompactSummary.Contains("группа «Allowed»")
                && !minimalCreate.CompactSummary.Contains("email", StringComparison.OrdinalIgnoreCase),
                "guest confirmation resolves catalog names and omits unspecified optional fields");
            var partialUpdate = await catalog.BuildAsync(JsonSerializer.Deserialize<JsonElement>(
                "{\"operation\":\"update_guest\",\"data\":{\"guestId\":1,\"body\":{\"groupId\":4}}}"), 1, 1);
            var mergedBody = partialUpdate.Request.Body!.Value;
            check(mergedBody.GetProperty("groupId").GetInt64() == 4
                && mergedBody.GetProperty("name").GetString() == "Alice Allowed"
                && mergedBody.GetProperty("email").GetString() == "secret@example.com"
                && mergedBody.GetProperty("phone").GetString() == "+70000000000"
                && mergedBody.GetProperty("placementId").GetInt64() == 1,
                "partial guest update preserves current fields in reviewed API body");
            check(partialUpdate.CompactSummary is not null && partialUpdate.CompactSummary.Contains("группа «Child»")
                && !partialUpdate.CompactSummary.Contains("email", StringComparison.OrdinalIgnoreCase)
                && !partialUpdate.CompactSummary.Contains("телефон", StringComparison.OrdinalIgnoreCase),
                "guest update confirmation contains only explicitly changed optional fields");
            var reseat = await catalog.BuildAsync(JsonSerializer.Deserialize<JsonElement>(
                "{\"operation\":\"reseat_guest\",\"data\":{\"guestId\":1,\"placementId\":1,\"seatNumber\":2}}"), 1, 1);
            check(reseat.Request.Path == "/events/1/guests/1"
                && reseat.Request.Body!.Value.GetProperty("name").GetString() == "Alice Allowed"
                && reseat.Request.Body!.Value.GetProperty("placementId").GetInt64() == 1
                && reseat.Request.Body!.Value.GetProperty("placementSeatNumber").GetInt32() == 2
                && reseat.CompactSummary!.Contains("место 2"),
                "reseating uses the guest update API and preserves the remaining guest fields");

            var eventRepository = new EventRepository(db);
            var userRepository = new UserRepository(db);
            var audit = new EventLogService(new EventLogRepository(db), userRepository);
            var eventService = new EventService(eventRepository, null!, null!, userRepository, null!, new EventStateGuard(eventRepository), audit, db);
            using var store = new AssistantActionStore();
            var codes = new List<string> { "create_event" };
            var writePermissions = Stub<IPermissionService>.Create((_, _) => Task.FromResult(codes.ToList()));
            var actions = new AssistantActions(db, membership, writePermissions, eventService, store, audit,
                new AssistantActionCatalog(membership, writePermissions));
            var batchActions = new AssistantActions(db, membership, catalogPermissions, eventService, store, audit, catalog);
            var batch = await batchActions.PrepareClientActionsAsync(JsonSerializer.Deserialize<JsonElement>("""
                {"title":"Создать две категории","actions":[
                  {"operation":"create_category","data":{"body":{"name":"Batch one"}}},
                  {"operation":"create_category","data":{"body":{"name":"Batch two"}}}
                ]}
                """), 1, 1, default);
            check(batch.Action.Items?.Count == 2 && batch.Action.CompactSummary == "Подготовлено действий: 2",
                "multiple operations produce one confirmation card");
            var approvedBatch = await batchActions.DecideAsync(batch.Action.Id, 1, 1, true, default);
            check(approvedBatch.Requests?.Count == 2
                && approvedBatch.Requests.All(x => x.Path == "/events/1/categories")
                && await db.Categories.CountAsync() == 1,
                "one confirmation approves all requests without executing them on the model path");
            async Task Reject(Func<Task> action, int status, string label) {
                try { await action(); } catch (AssistantActionException e) when (e.Status == status) { check(true, label); return; }
                throw new Exception("Expected action rejection: " + label);
            }
            JsonElement Args(string text) => JsonSerializer.Deserialize<JsonElement>(text);
            var proposal = await actions.PrepareAsync("propose_event_update", Args("{\"name\":\"Renamed by assistant\"}"), 1, 1, default);
            check((await db.Events.AsNoTracking().SingleAsync(e => e.Id == 1)).Name == "Assistant test", "proposal does not write before confirmation");
            check(!JsonSerializer.Serialize(proposal).Contains(proposal.Action.Id), "confirmation ID is excluded from model tool result");
            await Reject(() => actions.DecideAsync(proposal.Action.Id, 77, 1, true, default), 403, "another login cannot confirm proposal");
            await Reject(() => actions.DecideAsync(proposal.Action.Id, 1, 2, true, default), 403, "another event cannot confirm proposal");
            codes.Clear();
            await Reject(() => actions.DecideAsync(proposal.Action.Id, 1, 1, true, default), 403, "revoked permission blocks confirmation");
            await Reject(() => actions.PrepareAsync("propose_event_update", Args("{\"name\":\"Forbidden\"}"), 1, 1, default), 403, "missing permission blocks preparation");
            codes.Add("create_event");
            var confirmed = await actions.DecideAsync(proposal.Action.Id, 1, 1, true, default);
            check(confirmed.Status == "completed" && (await db.Events.AsNoTracking().SingleAsync(e => e.Id == 1)).Name == "Renamed by assistant", "confirmation updates through event service");
            check(await db.EventLogs.CountAsync(e => e.Action == "assistant_updated") == 1, "assistant action is audited with actor");
            await actions.DecideAsync(proposal.Action.Id, 1, 1, true, default);
            check(await db.EventLogs.CountAsync(e => e.Action == "assistant_updated") == 1, "replayed confirmation does not repeat write or audit");
            proposal = await actions.PrepareAsync("propose_event_update", Args("{\"description\":\"Cancelled description\"}"), 1, 1, default);
            check((await actions.DecideAsync(proposal.Action.Id, 1, 1, false, default)).Status == "cancelled", "user can cancel proposal");
            check((await actions.DecideAsync(proposal.Action.Id, 1, 1, true, default)).Status == "cancelled", "cancelled proposal cannot be executed");
            proposal = await actions.PrepareAsync("propose_event_update", Args("{\"description\":\"Stale description\"}"), 1, 1, default);
            await db.Events.Where(e => e.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(e => e.Description, "Edited elsewhere"));
            await Reject(() => actions.DecideAsync(proposal.Action.Id, 1, 1, true, default), 409, "stale preview cannot overwrite another edit");
            await Reject(() => actions.PrepareAsync("propose_event_update", Args("{\"eventDate\":\"invalid\"}"), 1, 1, default), 400, "invalid date rejected");
            await Reject(() => actions.PrepareAsync("propose_event_update", Args("{\"eventId\":2,\"name\":\"Wrong event\"}"), 1, 1, default), 400, "model cannot override mutation event");
            proposal = await actions.PrepareAsync("propose_event_archive", Args("{\"isArchived\":true}"), 1, 1, default);
            await actions.DecideAsync(proposal.Action.Id, 1, 1, true, default);
            check((await db.Events.AsNoTracking().SingleAsync(e => e.Id == 1)).IsArchived, "archive proposal can be confirmed");
            await Reject(() => actions.PrepareAsync("propose_event_update", Args("{\"name\":\"Archived edit\"}"), 1, 1, default), 409, "archived event cannot be edited");
            proposal = await actions.PrepareAsync("propose_event_archive", Args("{\"isArchived\":false}"), 1, 1, default);
            await actions.DecideAsync(proposal.Action.Id, 1, 1, true, default);
            check(!(await db.Events.AsNoTracking().SingleAsync(e => e.Id == 1)).IsArchived, "restore event proposal can be confirmed");

            await db.Roles.Where(role => role.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(role => role.Name, "Manager"));
            var seatingPermissions = Stub<IPermissionService>.Create((method, arguments) => method.Name switch
            {
                "GetUserGroupInEventAsync" => Task.FromResult<long?>(2),
                "HasPermissionAsync" => Task.FromResult(true),
                "IsGroupInUserScopeAsync" => Task.FromResult((long)arguments![1]! is 2 or 4),
                _ => throw new NotSupportedException(method.Name)
            });
            var seatingGuard = Stub<IEventStateGuard>.Create((_, _) => Task.CompletedTask);
            var scopedPlacements = new PlacementService(db, seatingPermissions, seatingGuard);
            async Task DenyPlacement(Func<Task> action, string label)
            {
                try { await action(); }
                catch (UnauthorizedAccessException) { check(true, label); return; }
                throw new Exception("Expected placement access denial: " + label);
            }
            await scopedPlacements.CheckAccess(1, 1, false);
            check((await scopedPlacements.List(1)).Count == 2, "manager can view placements across groups");
            check((await scopedPlacements.Guests(1, 3)).Any(guest => guest.Id == 3), "manager can view guests in another group");
            await DenyPlacement(() => scopedPlacements.CheckAccess(1, 1, true), "manager cannot edit schema even with create_group permission");
            await DenyPlacement(() => scopedPlacements.AssignForUser(1, 2, 3, false, 1), "manager cannot seat a guest from another group");
            await DenyPlacement(() => scopedPlacements.AssignForUser(1, 2, 3, true, 1), "manager cannot remove another group's guest from a seat");
            check(await scopedPlacements.AssignForUser(1, 1, 1, false, 1), "manager can seat a guest from own group");
            check(await scopedPlacements.AssignForUser(1, 1, 2, false, 1), "manager can seat a guest from a child group");
            await db.Roles.Where(role => role.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(role => role.Name, "Administrator"));
            await scopedPlacements.CheckAccess(1, 1, true);
            check(true, "administrator retains schema editing access");

            var lifecycleCanApprove = true;
            var lifecycleCanCreate = true;
            var lifecycleInScope = true;
            var lifecycleHasMembership = true;
            var lifecyclePermissions = Stub<IPermissionService>.Create((method, arguments) => method.Name switch
            {
                "HasPermissionAsync" => Task.FromResult((string)arguments![2]! == "approve_guest" ? lifecycleCanApprove : lifecycleCanCreate),
                "GetUserGroupInEventAsync" => Task.FromResult<long?>(lifecycleHasMembership ? 2 : null),
                "IsGroupInUserScopeAsync" => Task.FromResult(lifecycleInScope && (long)arguments![1]! is 2 or 4),
                "CanCreateGuestInGroupAsync" => Task.FromResult(lifecycleInScope && (long)arguments![2]! is 2 or 4),
                _ => throw new NotSupportedException(method.Name)
            });
            GuestService LifecycleService(ApplicationDbContext context) => new(
                new PlacementService(context, lifecyclePermissions, new EventStateGuard(new EventRepository(context))),
                new GuestRepository(context), new GroupRepository(context), new CategoryRepository(context), new TagRepository(context),
                lifecyclePermissions, new UserRepository(context), new EventStateGuard(new EventRepository(context)),
                new EventLogService(new EventLogRepository(context), new UserRepository(context)));
            async Task DenyGuestChange(Func<Task> action, string label)
            {
                try { await action(); }
                catch (InvalidOperationException) { check(true, label); return; }
                throw new Exception("Expected guest change rejection: " + label);
            }
            Guest FamilyGuest(long id, string status, long? parentId = null, long groupId = 2) => new() {
                Id = id, EventId = 1, GroupId = groupId, Name = "Family guest " + id, Status = status,
                ParentGuestId = parentId, CreatedByUserId = 1, CreatedAt = DateTimeOffset.UtcNow
            };
            await db.Groups.Where(group => group.EventId == 1).ExecuteUpdateAsync(setters => setters.SetProperty(group => group.Quota, 10000));
            await db.Groups.Where(group => group.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(group => group.Quota, 50000));
            await db.Groups.Where(group => group.Id == 4).ExecuteUpdateAsync(setters => setters.SetProperty(group => group.Quota, 1000));
            db.Guests.AddRange(FamilyGuest(1000, "on_review"), FamilyGuest(1001, "saved", 1000),
                FamilyGuest(1002, "on_review", 1000), FamilyGuest(1003, "approved", 1000, 4),
                FamilyGuest(1004, "invited", 1000, 3), FamilyGuest(1005, "rejected", 1000));
            var deletedCompanion = FamilyGuest(1006, "approved", 1000);
            deletedCompanion.IsDeleted = true;
            db.Guests.Add(deletedCompanion);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var lifecycle = LifecycleService(db);
            await lifecycle.RejectGuestAsync(1000, 1);
            check(await db.Guests.AsNoTracking().Where(guest => guest.Id == 1000 || guest.ParentGuestId == 1000).AllAsync(guest => guest.Status == "rejected"), "rejecting main guest rejects companions in every status and group");
            check(await db.GuestDecisions.CountAsync(decision => decision.GuestId >= 1000 && decision.Action == "rejected") == 5, "cascade rejection audits each changed guest once");
            await DenyGuestChange(() => lifecycle.SaveCompanionsAsync(1000, 1, [(null, "New companion", 2, 1)]), "cannot add companions to a rejected main guest");
            await DenyGuestChange(() => lifecycle.RestoreGuestToSavedAsync(1001, 1), "cannot restore companion while main guest is rejected");
            await DenyGuestChange(() => lifecycle.RestoreDeletedGuestAsync(1006, 1), "cannot restore deleted companion while main guest is rejected");
            foreach (var transition in new[] { "saved", "on_review", "approved" })
            {
                await db.Guests.Where(guest => guest.Id == 1001).ExecuteUpdateAsync(setters => setters.SetProperty(guest => guest.Status, transition));
                Func<Task> advance = transition switch {
                    "saved" => () => lifecycle.SubmitGuestForReviewAsync(1001, 1),
                    "on_review" => () => lifecycle.ApproveGuestAsync(1001, 1),
                    _ => () => lifecycle.InviteGuestAsync(1001, 1)
                };
                await DenyGuestChange(advance, "legacy companion cannot advance from " + transition + " while main guest is rejected");
            }
            await db.Guests.Where(guest => guest.Id == 1001).ExecuteUpdateAsync(setters => setters.SetProperty(guest => guest.Status, "rejected"));
            var companionSelection = new GuestSelection(false, [1001], [], null, [], false, [], [], [], [], false);
            check(!(await lifecycle.GetBulkSummaryAsync(1, 1, companionSelection)).Actions.Any(action => action.Action == "restore_to_saved"), "bulk restore is unavailable for companions of a rejected main guest");
            await db.Roles.Where(role => role.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(role => role.Name, "Creator"));
            db.ChangeTracker.Clear();
            lifecycleCanApprove = false;
            lifecycleInScope = false;
            await DenyPlacement(() => lifecycle.RestoreGuestToSavedAsync(1000, 1), "creator cannot restore a guest outside own group branch");
            lifecycleInScope = true;
            lifecycleCanCreate = false;
            await DenyPlacement(() => lifecycle.RestoreGuestToSavedAsync(1000, 1), "restore requires create or approve permission");
            lifecycleCanCreate = true;
            await lifecycle.RestoreGuestToSavedAsync(1000, 1);
            check(await db.Guests.AsNoTracking().Where(guest => guest.ParentGuestId == 1000).AllAsync(guest => guest.Status == "rejected"), "creator restores main guest independently of companions");
            await DenyGuestChange(() => lifecycle.RestoreGuestToSavedAsync(1000, 1), "return to saved requires rejected status");
            await lifecycle.RestoreDeletedGuestAsync(1006, 1);
            check(await db.Guests.AsNoTracking().AnyAsync(guest => guest.Id == 1006), "deleted companion can be restored after main guest returns to saved");
            check((await lifecycle.GetBulkSummaryAsync(1, 1, companionSelection)).Actions.Any(action => action.Action == "restore_to_saved"), "creator can bulk restore companion after restoring main guest");
            await lifecycle.RestoreGuestToSavedAsync(1001, 1);
            await lifecycle.SubmitGuestForReviewAsync(1001, 1);
            await db.Roles.Where(role => role.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(role => role.Name, "Administrator"));
            db.ChangeTracker.Clear();
            lifecycleCanApprove = true;
            await lifecycle.ApproveGuestAsync(1001, 1);
            check((await db.Guests.AsNoTracking().SingleAsync(guest => guest.Id == 1001)).Status == "approved"
                && (await db.Guests.AsNoTracking().SingleAsync(guest => guest.Id == 1000)).Status == "saved", "companion approval does not advance main guest");
            await lifecycle.SubmitGuestForReviewAsync(1000, 1);
            await lifecycle.ApproveGuestAsync(1000, 1);
            check((await db.Guests.AsNoTracking().SingleAsync(guest => guest.Id == 1002)).Status == "rejected", "main guest approval does not advance companions");
            db.Guests.Add(FamilyGuest(2000, "approved"));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('corebackend.event_guests', 'id'), (SELECT MAX(id) FROM corebackend.event_guests))");
            var addedCompanions = await lifecycle.SaveCompanionsAsync(2000, 1, [(null, "Independent companion", 2, 1)]);
            check(addedCompanions.Single().Status == "saved", "companion added to approved main guest starts saved");

            await db.Guests.Where(guest => guest.Id == 1000 || guest.Id == 1001).ExecuteUpdateAsync(setters => setters.SetProperty(guest => guest.Status, "on_review"));
            async Task ConcurrentFamilyChange(bool reject)
            {
                await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(cs.ConnectionString).Options);
                var service = LifecycleService(context);
                if (reject) await service.RejectGuestAsync(1000, 1);
                else { try { await service.ApproveGuestAsync(1001, 1); } catch (InvalidOperationException) { } }
            }
            await Task.WhenAll(ConcurrentFamilyChange(true), ConcurrentFamilyChange(false));
            check(await db.Guests.AsNoTracking().Where(guest => guest.ParentGuestId == 1000).AllAsync(guest => guest.Status == "rejected"), "concurrent companion approval and main guest rejection remain consistent");
            async Task ConcurrentCompanionAddition(bool reject)
            {
                await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(cs.ConnectionString).Options);
                var service = LifecycleService(context);
                if (reject) await service.RejectGuestAsync(2000, 1);
                else
                {
                    var companion = addedCompanions.Single();
                    try { await service.SaveCompanionsAsync(2000, 1, [(companion.Id, companion.Name, 2, 1), (null, "Concurrent companion", 2, 1)]); }
                    catch (InvalidOperationException) { }
                }
            }
            await Task.WhenAll(ConcurrentCompanionAddition(true), ConcurrentCompanionAddition(false));
            check(await db.Guests.AsNoTracking().Where(guest => guest.ParentGuestId == 2000).AllAsync(guest => guest.Status == "rejected"), "concurrent companion addition and main guest rejection remain consistent");
            await db.Events.Where(item => item.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IsArchived, true));
            db.ChangeTracker.Clear();
            await DenyGuestChange(() => lifecycle.RestoreGuestToSavedAsync(2000, 1), "cannot restore rejected guest in an archived event");
            await db.Events.Where(item => item.Id == 1).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IsArchived, false));
            db.ChangeTracker.Clear();
            var migrator = db.GetService<IMigrator>();
            var beforeStorageReplay = await db.Guests.AsNoTracking().Select(x => new { x.Id, x.PublicId, x.Name, x.Email, x.Phone }).ToListAsync();
            await migrator.MigrateAsync("20261102090000_AddGuestCompanions");
            await db.Database.ExecuteSqlRawAsync("UPDATE corebackend.guests SET status = 'approved' WHERE id = 1001");
            await migrator.MigrateAsync();
            db.ChangeTracker.Clear();
            var afterStorageReplay = await db.Guests.AsNoTracking().Select(x => new { x.Id, x.PublicId, x.Name, x.Email, x.Phone }).ToListAsync();
            check(beforeStorageReplay.OrderBy(x => x.Id).SequenceEqual(afterStorageReplay.OrderBy(x => x.Id)), "storage migration preserves participation IDs, QR identifiers and personal data through downgrade and upgrade");
            check((await db.Guests.AsNoTracking().SingleAsync(guest => guest.Id == 1001)).Status == "rejected", "migration fixes existing companions of rejected main guests");
            check(await db.GuestDecisions.AnyAsync(decision => decision.GuestId == 1001 && decision.Action == "rejected" && decision.ActorName == "Система"), "legacy correction records a system decision");
            check(await db.EventLogs.AnyAsync(log => log.EntityId == 1001 && log.Action == "rejected" && log.ActorName == "Система"), "legacy correction records an event log");

            var familySelection = new GuestSelection(false, [1000], [], null, [], false, [], [], [], [], false, IncludeCompanions: true);
            var familyIds = await db.Guests.AsNoTracking().Where(guest => guest.Id == 1000 || guest.ParentGuestId == 1000).Select(guest => guest.Id).ToListAsync();
            var selectionRepository = new GuestRepository(db);
            var selectedFamily = await selectionRepository.GetForBulkAsync(1, familySelection);
            check(selectedFamily.Select(guest => guest.Id).ToHashSet().SetEquals(familyIds), "selecting main guest includes all active companions");
            var withoutCompanion = await selectionRepository.GetForBulkAsync(1, familySelection with { ExcludedGuestIds = [1001] });
            check(withoutCompanion.Any(guest => guest.Id == 1000) && withoutCompanion.All(guest => guest.Id != 1001)
                && withoutCompanion.Count == familyIds.Count - 1, "companion can be unchecked while main guest stays selected");
            var independentCompanion = await selectionRepository.GetForBulkAsync(1, familySelection with { GuestIds = [1001], ExcludedGuestIds = [1000] });
            check(independentCompanion.Count == 1 && independentCompanion[0].Id == 1001, "companion can be selected independently of main guest");
            var matchingFamily = familySelection with { SelectAllMatching = true, GuestIds = [], Search = "Family guest 1000" };
            check((await selectionRepository.GetForBulkAsync(1, matchingFamily)).Select(guest => guest.Id).ToHashSet().SetEquals(familyIds), "select all matching main guests includes companions outside search filter");
            var uncheckedFamily = matchingFamily with { Search = "Family guest 100", ExcludedGuestIds = [1000] };
            check((await selectionRepository.GetForBulkAsync(1, uncheckedFamily)).Count == 0, "unchecking main guest clears family in select-all mode");
            check((await selectionRepository.GetForBulkAsync(1, uncheckedFamily with { GuestIds = [1001] })).Single().Id == 1001,
                "individual companion can be checked after main guest is unchecked in select-all mode");
            check((await selectionRepository.GetForBulkAsync(1, familySelection with { IncludeCompanions = false })).Single().Id == 1000,
                "explicit API selections preserve individual guest behavior by default");

            var creationFamily = await lifecycle.CreateGuestWithCompanionsAsync(1, 1, "Creation-tab guest", null, null, 2, 1, [],
                [("Creation-tab companion 1", 2, 1), ("Creation-tab companion 2", 4, 1)]);
            check(creationFamily.Guest.Status == "saved" && creationFamily.Companions.Count == 2 &&
                creationFamily.Companions.All(guest => guest.ParentGuestId == creationFamily.Guest.Id && guest.Status == "saved"),
                "creation form can create main guest and independent saved companions together");
            lifecycleCanCreate = false;
            lifecycleCanApprove = false;
            lifecycleInScope = false;
            check((await lifecycle.GetCompanionsAsync(creationFamily.Guest.Id, 1)).Count == 2,
                "event members can view companions across groups without guest mutation permissions");
            lifecycleHasMembership = false;
            await DenyPlacement(() => lifecycle.GetCompanionsAsync(creationFamily.Guest.Id, 1),
                "companion reading requires event membership");
            lifecycleHasMembership = true;
            lifecycleCanCreate = true;
            lifecycleCanApprove = true;
            lifecycleInScope = true;
            var pageWithCompanions = await lifecycle.GetGuestsPageByEventAsync(1, 1, 1, "Creation-tab guest", includeCompanions: true);
            check(pageWithCompanions.TotalCount == 1 && pageWithCompanions.PageSize == 1
                && pageWithCompanions.Items.Single().Id == creationFamily.Guest.Id
                && pageWithCompanions.Companions!.Select(guest => guest.Id).ToHashSet().SetEquals(creationFamily.Companions.Select(guest => guest.Id)),
                "guest page includes complete companions outside the filter without changing pagination totals");
            check(pageWithCompanions.Companions!.All(guest => guest.ParentGuest?.Status == "saved"
                && guest.Group != null && guest.GuestCategory?.Category != null && guest.CreatedByUser?.Role != null),
                "batched companions include the related data required for display and editing");
            var legacyPage = await lifecycle.GetGuestsPageByEventAsync(1, 1, 1, "Creation-tab guest");
            check(legacyPage.Companions == null && legacyPage.TotalCount == pageWithCompanions.TotalCount,
                "existing list clients do not load companions unless requested");
            var companionOnlyPage = await lifecycle.GetGuestsPageByEventAsync(1, 1, 1, "Creation-tab companion 1", includeCompanions: true);
            check(companionOnlyPage.TotalCount == 1 && companionOnlyPage.Items.Count == 1
                && companionOnlyPage.Items[0].ParentGuestId == creationFamily.Guest.Id
                && companionOnlyPage.Items[0].ParentGuest?.Name == "Creation-tab guest"
                && companionOnlyPage.Companions!.Count == 0,
                "companion-only page keeps its page size and never loads off-page parents or siblings");
            var wholeFamilyPage = await lifecycle.GetGuestsPageByEventAsync(1, 1, 3, "Creation-tab", includeCompanions: true);
            check(wholeFamilyPage.TotalCount == 3 && wholeFamilyPage.Items.Count == 3 && wholeFamilyPage.Companions!.Count == 0,
                "companions already in the paginated guest list are not returned twice");
            var otherEventPage = await lifecycle.GetGuestsPageByEventAsync(2, 1, 20, null, includeCompanions: true);
            check(otherEventPage.Companions!.Count == 0 && otherEventPage.Items.All(guest => guest.EventId == 2),
                "companion batching never includes another event's families");
            var guestsController = new Api.Controllers.GuestsController(lifecycle);
            var pageAction = await guestsController.GetGuests(1, pageSize: 1, search: "Creation-tab guest", includeCompanions: true);
            var pageDto = (Api.Contracts.GuestPageDto)((Microsoft.AspNetCore.Mvc.OkObjectResult)pageAction.Result!).Value!;
            check(pageDto.Companions!.Count == 2 && pageDto.Companions.All(guest => guest.ParentGuestStatus == "saved" && guest.CategoryId == 1),
                "guest list HTTP response maps full companion DTOs in the same response");
            var deletedChildId = creationFamily.Companions[0].Id;
            await db.Guests.Where(guest => guest.Id == deletedChildId).ExecuteUpdateAsync(setters => setters.SetProperty(guest => guest.IsDeleted, true));
            var withDeleted = await lifecycle.GetGuestsPageByEventAsync(1, 1, 1, "Creation-tab guest", includeDeleted: true, includeCompanions: true);
            check(withDeleted.Companions!.Count == 1 && withDeleted.Companions.All(guest => !guest.IsDeleted),
                "expanded companion families exclude deleted children even when deleted rows are included in the page");
            await db.Guests.Where(guest => guest.Id == deletedChildId).ExecuteUpdateAsync(setters => setters.SetProperty(guest => guest.IsDeleted, false));
            var guestCountBeforeFailedCreation = await db.Guests.CountAsync();
            await DenyGuestChange(() => lifecycle.CreateGuestWithCompanionsAsync(1, 1, "Rollback creation-tab guest", null, null, 2, 1, [],
                [("Rollback creation-tab companion 1", 2, 1), ("Rollback creation-tab companion 2", 2, 999999)]),
                "invalid companion rejects combined guest creation");
            db.ChangeTracker.Clear();
            check(await db.Guests.CountAsync() == guestCountBeforeFailedCreation,
                "combined creation rolls back main guest and companions on failure");
            check(!await db.EventLogs.AnyAsync(log => log.Description != null && log.Description.Contains("Rollback creation-tab")),
                "combined creation rolls back audit entries on failure");
            var tooManyCompanions = Enumerable.Range(1, 51).Select(index => ("Limit companion " + index, 2L, (long?)1)).ToArray();
            await DenyGuestChange(() => lifecycle.CreateGuestWithCompanionsAsync(1, 1, "Over-limit creation-tab guest", null, null, 2, 1, [], tooManyCompanions),
                "combined creation enforces the 50 companion limit");
            await InvitationChecks.Run(db, check);
            await MailQueueChecks.Run(db, check);
            await GuestStorageChecks.Run(db, check);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}

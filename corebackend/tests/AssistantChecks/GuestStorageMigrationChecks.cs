using Application.Entities;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

public static class GuestStorageMigrationChecks
{
    public static async Task Run(string connection, Action<bool, string> check)
    {
        var cs = new NpgsqlConnectionStringBuilder(connection) { Database = "guest_storage_checks_" + Guid.NewGuid().ToString("N") };
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(cs.ConnectionString).Options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261129090000_AddEmailInvitations");
            await db.Database.ExecuteSqlRawAsync("""
                TRUNCATE corebackend.events, corebackend.logins, corebackend.roles RESTART IDENTITY CASCADE;
                WITH e AS (INSERT INTO corebackend.events(id,name,event_date,owner_id,created_at,is_archived) VALUES(1,'Migration test',CURRENT_DATE,1,now(),false)),
                  l AS (INSERT INTO corebackend.logins(id,login,password_hash,created_at,must_change_password) VALUES(1,'migration','test',now(),false)),
                  r AS (INSERT INTO corebackend.roles(id,name,created_at) VALUES(1,'Migration role',now())),
                  g AS (INSERT INTO corebackend.groups(id,event_id,name,quota,created_at) VALUES(1,1,'Migration group',100,now()))
                INSERT INTO corebackend.users(id,login_id,event_id,role_id,group_id,name,surname,created_at) VALUES(1,1,1,1,1,'Migration','User',now());
                INSERT INTO corebackend.consent_documents(id,event_id,file_name,data,created_at) VALUES(1,1,'migration-consent.pdf',decode('255044462d','hex'),now());
                INSERT INTO corebackend.guests(id,public_id,event_id,group_id,created_by_user_id,name,email,phone,status,created_at,manager_approved,
                  consent_accepted_at,consent_document_id,invitation_token_hash,invitation_email,invitation_sent_at,invitation_response_at,invitation_page_snapshot,invitation_ticket_snapshot,ticket_sent_at)
                VALUES(11,'00000000-0000-0000-0000-000000000011',1,1,1,'Migration main','migration@example.test','+70000000001','invitation_accepted',now(),true,
                  now(),1,repeat('A',64),'migration@example.test',now(),now(),'{{}}','{{}}',now());
                INSERT INTO corebackend.guests(id,public_id,event_id,group_id,parent_guest_id,delivery_owner_guest_id,created_by_user_id,name,status,created_at,manager_approved)
                VALUES(12,'00000000-0000-0000-0000-000000000012',1,1,11,11,1,'Migration companion','invited',now(),true);
                SELECT setval(pg_get_serial_sequence('corebackend.guests','id'),12);
                INSERT INTO corebackend.guest_tickets(id,guest_id,template_snapshot,data,created_at)
                VALUES(21,11,'{{}}',decode('255044462d','hex'),now()),(22,12,'{{}}',decode('255044462d','hex'),now());
                INSERT INTO corebackend.guest_decisions(guest_id,actor_user_id,actor_name,action,created_at) VALUES(11,1,'Migration operator','invited',now());
                INSERT INTO corebackend.categories(id,event_id,name,color,created_at) VALUES(1,1,'Migration category','#000000',now());
                INSERT INTO corebackend.tags(id,event_id,name,color,created_at) VALUES(1,1,'Migration tag','#000000',now());
                INSERT INTO corebackend.guest_categories(guest_id,category_id) VALUES(11,1);
                INSERT INTO corebackend.guest_tags(guest_id,tag_id) VALUES(11,1);
                """);
            await migrator.MigrateAsync();
            var main = await db.Guests.SingleAsync(x => x.Id == 11);
            var companion = await db.Guests.SingleAsync(x => x.Id == 12);
            check(main.PublicId == Guid.Parse("00000000-0000-0000-0000-000000000011") && main.Name == "Migration main" && main.Email == "migration@example.test" && main.Phone == "+70000000001",
                "upgrading populated legacy storage preserves real participation IDs, QR identifiers and personal data");
            check(main.Person.Surname == "Migration" && main.Person.FirstName == "main" && main.Person.Patronymic == "",
                "guest name parts are populated for existing people without changing their full names");
            check(main.Status == "invitation_accepted" && main.ManagerApproved && main.InvitationTokenHash == new string('A', 64) && main.InvitationSentAt.HasValue && main.InvitationResponseAt.HasValue && main.TicketSentAt.HasValue && main.InvitationEmail == main.Email
                && main.InvitationPageSnapshot == "{}" && main.InvitationTicketSnapshot == "{}",
                "upgrading legacy storage preserves issued invitation hashes, recipient snapshots and registration state");
            check(companion.ParentGuestId == main.Id && companion.DeliveryOwnerGuestId == main.Id && companion.PersonId != main.PersonId,
                "upgrading legacy storage preserves companion delivery links without merging people");
            check(main.ConsentDocumentId == 1 && main.ConsentAcceptedAt.HasValue && (await db.ConsentDocuments.SingleAsync(x => x.Id == 1)).EventId is null,
                "legacy consent remains attached to the same immutable document promoted to the global version");
            check(await db.GuestTickets.CountAsync(x => x.IsCurrent) == 2 && (await db.GuestTickets.SingleAsync(x => x.Id == 21)).Data.SequenceEqual("%PDF-"u8.ToArray()),
                "legacy PDF bytes and file IDs survive the storage migration as current versions");
            check(await db.GuestDecisions.AnyAsync(x => x.GuestId == 11 && x.ActorName == "Migration operator" && x.FromStatus == null && x.ToStatus == null)
                && await db.GuestTags.AnyAsync(x => x.GuestId == 11 && x.TagId == 1) && await db.GuestCategories.AnyAsync(x => x.GuestId == 11 && x.CategoryId == 1),
                "legacy audit, tags and categories remain linked to the same participation without inventing old status transitions");
            var added = new Guest { EventId = 1, GroupId = 1, CreatedByUserId = 1, Name = "After migration", CreatedAt = DateTimeOffset.UtcNow };
            db.Add(added); await db.SaveChangesAsync();
            check(added.Id > 12 && added.PersonId > 12, "identity sequences continue safely after migrated IDs");
            db.GuestMailAttempts.Add(new GuestMailAttempt { GuestId = 11, RecipientEmail = main.Email!, Status = "accepted" });
            await db.SaveChangesAsync();
            try { await migrator.MigrateAsync("20261129090000_AddEmailInvitations"); throw new Exception("Destructive downgrade was allowed"); }
            catch (PostgresException ex) when (ex.SqlState == "P0001")
            {
                check(await db.GuestMailAttempts.CountAsync() == 1 && await db.Guests.CountAsync() == 3,
                    "downgrade refuses to erase new mail history and leaves the upgraded database intact");
            }
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}

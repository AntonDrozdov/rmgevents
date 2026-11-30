using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Infrastructure.Services;

public sealed record PlacementView(long Id, long? ParentId, long? GroupId, string Name, int? Quota, int GuestCount, List<int> OccupiedSeatNumbers, bool DisplayChildrenAsRows = false, int? CanvasX = null, int? CanvasY = null, int? CanvasWidth = null, int? CanvasHeight = null, Guid? RowBatchId = null, bool IsRow = false, string? Color = null, Dictionary<int, string>? SeatLabels = null, bool IsLabel = false, int? FontSize = null, int Rotation = 0, int SeatStartNumber = 1, bool SeatNumberingReversed = false, string? SeatName = null);
public sealed record PlacementInput(string Name, long? ParentId, long? GroupId, int? Quota, int Count = 1, int StartNumber = 1, bool DisplayChildrenAsRows = false, int? CanvasX = null, int? CanvasY = null, int? CanvasWidth = null, int? CanvasHeight = null, bool IsRow = false, bool PreserveRowBatch = false, string? Color = null, bool IsLabel = false, int? FontSize = null, int Rotation = 0, int SeatStartNumber = 1, bool SeatNumberingReversed = false, string? SeatName = null);
public sealed record PlacementGuest(long Id, string Name, string? CategoryName, long GroupId, string GroupName, long? PlacementId, int? SeatNumber);

public sealed class PlacementService(ApplicationDbContext db, IPermissionService permissions, IEventStateGuard guard)
{
    private static readonly string[] SeatingEligibleStatuses = ["approved", "invited", "invitation_accepted"];

    public async Task<T> Transaction<T>(long eventId, Func<Task<T>> action, bool validateSeatNames = false)
    {
        if (db.Database.CurrentTransaction != null)
        {
            var nestedResult = await action();
            if (validateSeatNames) await EnsureUniqueSeatNames(eventId);
            return nestedResult;
        }
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            // Serialize placement/quota mutations within an event, including guest form saves.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({eventId})");
            var result = await action();
            if (validateSeatNames) await EnsureUniqueSeatNames(eventId);
            await tx.CommitAsync();
            return result;
        });
    }

    public async Task<T> GuestTransaction<T>(long guestId, Func<Task<T>> action, bool includeDeleted = false)
    {
        var query = includeDeleted ? db.Guests.IgnoreQueryFilters() : db.Guests;
        var eventId = await query.AsNoTracking().Where(guest => guest.Id == guestId)
            .Select(guest => (long?)guest.EventId).SingleOrDefaultAsync()
            ?? throw new InvalidOperationException("Guest not found");
        return await Transaction(eventId, async () =>
        {
            var guest = await query.SingleOrDefaultAsync(guest => guest.Id == guestId)
                ?? throw new InvalidOperationException("Guest not found");
            await db.Entry(guest).ReloadAsync();
            if (guest.IsDeleted && !includeDeleted) throw new InvalidOperationException("Guest is deleted");
            if (guest.ParentGuestId.HasValue)
            {
                var parent = await db.Guests.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == guest.ParentGuestId.Value);
                if (parent is not null) await db.Entry(parent).ReloadAsync();
            }
            return await action();
        });
    }

    public async Task CheckAccess(long eventId, long loginId, bool write)
    {
        if (!(await permissions.GetUserGroupInEventAsync(loginId, eventId)).HasValue)
            throw new UnauthorizedAccessException();
        if (write)
        {
            await guard.EnsureActiveAsync(eventId);
            var roleName = await db.Users.AsNoTracking()
                .Where(user => user.LoginId == loginId && user.EventId == eventId)
                .Select(user => user.Role!.Name).SingleOrDefaultAsync();
            if (string.Equals(roleName, "Manager", StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException();
            if (!await permissions.HasPermissionAsync(loginId, eventId, "create_group"))
                throw new UnauthorizedAccessException();
        }
    }

    public async Task<List<PlacementView>> List(long eventId)
    {
        var placements = await db.Placements.AsNoTracking().Where(x => x.EventId == eventId).OrderBy(x => x.Id).ToListAsync();
        var occupied = await db.Guests.AsNoTracking()
            .Where(g => g.EventId == eventId && g.PlacementId.HasValue && g.PlacementSeatNumber.HasValue)
            .GroupBy(g => g.PlacementId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.PlacementSeatNumber!.Value).ToList());
        var guestCounts = await db.Guests.AsNoTracking().Where(g => g.EventId == eventId && g.PlacementId.HasValue)
            .GroupBy(g => g.PlacementId!.Value).ToDictionaryAsync(g => g.Key, g => g.Count());
        return placements.Select(p => new PlacementView(p.Id, p.ParentId, p.GroupId, p.Name, p.Quota,
            guestCounts.GetValueOrDefault(p.Id), occupied.GetValueOrDefault(p.Id, []), p.DisplayChildrenAsRows, p.CanvasX, p.CanvasY, p.CanvasWidth, p.CanvasHeight, p.RowBatchId, p.IsRow, p.Color, ParseSeatLabels(p.SeatLabelsJson), p.IsLabel, p.FontSize, p.Rotation, p.SeatStartNumber, p.SeatNumberingReversed, p.SeatName)).ToList();
    }

    public async Task<HashSet<long>> GroupScope(long eventId, long groupId)
    {
        var groups = await db.Groups.AsNoTracking().Where(x => x.EventId == eventId).Select(x => new { x.Id, x.ParentGroupId }).ToListAsync();
        if (!groups.Any(x => x.Id == groupId)) throw new InvalidOperationException("Группа не найдена в мероприятии.");
        var ids = new HashSet<long> { groupId };
        while (true)
        {
            var added = false;
            foreach (var g in groups) if (g.ParentGroupId.HasValue && ids.Contains(g.ParentGroupId.Value)) added |= ids.Add(g.Id);
            if (!added) return ids;
        }
    }

    public async Task<int?> ResolveSeat(long eventId, long groupId, long? placementId, long? guestId = null, int? requestedSeatNumber = null)
    {
        if (!placementId.HasValue) return null;
        var seatingGuest = guestId.HasValue
            ? await db.Guests.AsNoTracking()
                .Where(guest => guest.Id == guestId.Value && guest.EventId == eventId)
                .Select(guest => new { guest.Status, guest.PlacementId, guest.PlacementSeatNumber })
                .FirstOrDefaultAsync()
            : null;
        var keepsExistingSeat = seatingGuest?.PlacementId == placementId
            && seatingGuest.PlacementSeatNumber == requestedSeatNumber;
        if (seatingGuest == null || (!SeatingEligibleStatuses.Contains(seatingGuest.Status) && !keepsExistingSeat))
            throw new InvalidOperationException("На место можно посадить только согласованного или приглашённого гостя.");
        var p = await db.Placements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == placementId && x.EventId == eventId)
            ?? throw new InvalidOperationException("Объект размещения не найден.");
        if (!p.Quota.HasValue || !p.GroupId.HasValue) throw new InvalidOperationException("Для размещения укажите количество мест и группу.");
        if (!(await GroupScope(eventId, p.GroupId.Value)).Contains(groupId)) throw new InvalidOperationException("Гость должен принадлежать группе объекта или её подгруппе.");
        var occupied = (await db.Guests.AsNoTracking().Where(x => x.PlacementId == p.Id && x.Id != guestId && x.PlacementSeatNumber.HasValue)
            .Select(x => x.PlacementSeatNumber!.Value).ToListAsync()).ToHashSet();
        var seatNumber = requestedSeatNumber;
        if (!seatNumber.HasValue)
            for (var candidate = 1; candidate <= p.Quota; candidate++) if (!occupied.Contains(candidate)) { seatNumber = candidate; break; }
        if (!seatNumber.HasValue) throw new InvalidOperationException("All placement seats are occupied.");
        if (seatNumber < 1 || seatNumber > p.Quota) throw new InvalidOperationException("The specified placement seat does not exist.");
        if (occupied.Contains(seatNumber.Value)) throw new InvalidOperationException("This placement seat is already occupied.");
        return seatNumber;

    }

    public async Task ValidateGroupMove(long eventId, long groupId, long? newParentId)
    {
        var parents = await db.Groups.AsNoTracking().Where(g => g.EventId == eventId).ToDictionaryAsync(g => g.Id, g => g.ParentGroupId);
        parents[groupId] = newParentId;
        var assignments = await (from guest in db.Guests
            join placement in db.Placements on guest.PlacementId equals placement.Id
            where guest.EventId == eventId
            select new { GuestGroup = guest.GroupId, PlacementGroup = placement.GroupId }).ToListAsync();
        foreach (var assignment in assignments)
        {
            long? current = assignment.GuestGroup;
            var seen = new HashSet<long>();
            while (current.HasValue && current != assignment.PlacementGroup && seen.Add(current.Value)) current = parents.GetValueOrDefault(current.Value);
            if (!assignment.PlacementGroup.HasValue || current != assignment.PlacementGroup)
                throw new InvalidOperationException("Перенос группы нарушит размещение гостей. Сначала снимите или измените их размещение.");
        }
    }

    private async Task ValidateInput(long eventId, PlacementInput input, long? id = null)
    {
        _ = NormalizeColor(input.Color);
        if (!input.IsLabel && !input.DisplayChildrenAsRows && (input.SeatStartNumber < 1 || (long)input.SeatStartNumber + (input.Quota ?? 0) - 1 > int.MaxValue))
            throw new InvalidOperationException("Начальный номер места должен быть положительным, номера не должны превышать 2147483647.");
        if (input.SeatName?.Trim().Length > 60) throw new InvalidOperationException("Название места: не более 60 символов.");
        if (input.Rotation is < 0 or > 359) throw new InvalidOperationException("Угол поворота: от 0 до 359 градусов.");
        if (input.FontSize is < 8 or > 200) throw new InvalidOperationException("Размер шрифта: от 8 до 200 пикселей.");
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 140) throw new InvalidOperationException("Название: от 1 до 140 символов.");
        if (input.Quota < 0) throw new InvalidOperationException("Количество мест не может быть отрицательным.");
        if (input.CanvasWidth < 0 || input.CanvasHeight < 0) throw new InvalidOperationException("Размер объекта не может быть отрицательным.");
        if (!input.DisplayChildrenAsRows && input.Quota is > 50) throw new InvalidOperationException("В ряду или за столом может быть не более 50 мест.");
        if (input.IsLabel && (input.Quota.HasValue || input.IsRow || input.DisplayChildrenAsRows))
            throw new InvalidOperationException("Надпись не может содержать места или быть рядом либо контейнером.");
        if (!input.IsLabel && !input.GroupId.HasValue) throw new InvalidOperationException("Укажите группу.");
        var scope = input.GroupId.HasValue ? await GroupScope(eventId, input.GroupId.Value) : new HashSet<long>();
        var all = await db.Placements.AsNoTracking().Where(x => x.EventId == eventId).ToDictionaryAsync(x => x.Id);
        if (input.IsRow && (!input.Quota.HasValue || input.Quota <= 0))
            throw new InvalidOperationException("Ряд должен содержать хотя бы одно место.");
        if (input.DisplayChildrenAsRows && input.Quota.HasValue)
            throw new InvalidOperationException("Контейнер рядов не может иметь места.");
        if (input.ParentId.HasValue && (!all.TryGetValue(input.ParentId.Value, out var directParent) || !directParent.DisplayChildrenAsRows))
            throw new InvalidOperationException("Родительским объектом может быть только контейнер без мест.");
        var parent = input.ParentId;
        var visited = new HashSet<long>();
        while (parent.HasValue)
        {
            if (parent == id || !visited.Add(parent.Value)) throw new InvalidOperationException("Нельзя создать цикл в структуре.");
            if (!all.TryGetValue(parent.Value, out var node)) throw new InvalidOperationException("Родительский объект не найден.");
            parent = node.ParentId;
        }
        if (id.HasValue)
        {
            var guestGroups = await db.Guests.Where(g => g.PlacementId == id).Select(g => g.GroupId).ToListAsync();
            if (guestGroups.Count > 0 && (!input.Quota.HasValue || guestGroups.Count > input.Quota))
                throw new InvalidOperationException("Сначала снимите гостей: новое количество мест меньше числа гостей или включено «Без мест».");
            if (guestGroups.Any(g => !scope.Contains(g))) throw new InvalidOperationException("Назначенные гости не входят в новую группу. Сначала снимите их размещение.");
        }
    }

    private static string? NormalizeColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color)) return null;
        var normalized = color.Trim();
        if (normalized.Length != 7 || normalized[0] != '#' || normalized.Skip(1).Any(value => !Uri.IsHexDigit(value)))
            throw new InvalidOperationException("Цвет объекта должен быть указан в формате #RRGGBB.");
        return normalized.ToUpperInvariant();
    }

    private static Dictionary<int, string> ParseSeatLabels(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<int, string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static string SerializeSeatLabels(IReadOnlyDictionary<int, string>? labels, int? quota = null)
    {
        var normalized = (labels ?? new Dictionary<int, string>())
            .Where(item => item.Key > 0 && (!quota.HasValue || item.Key <= quota.Value) && !string.IsNullOrWhiteSpace(item.Value))
            .ToDictionary(item => item.Key, item => item.Value.Trim());
        return JsonSerializer.Serialize(normalized);
    }

    private static string NormalizeSeatNamePart(string value) => string.Join(" ", value
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string DefaultSeatLabel(Placement placement, int seatNumber)
    {
        var quota = placement.Quota ?? 0;
        var offset = placement.SeatNumberingReversed
            ? placement.IsRow
                ? quota - seatNumber
                : (quota - seatNumber + 1) % quota
            : seatNumber - 1;
        var number = placement.SeatStartNumber + offset;
        return string.IsNullOrWhiteSpace(placement.SeatName)
            ? number.ToString()
            : $"{placement.SeatName.Trim()} {number}";
    }

    private async Task EnsureUniqueSeatNames(long eventId)
    {
        var placements = await db.Placements.AsNoTracking()
            .Where(placement => placement.EventId == eventId)
            .ToListAsync();
        var byId = placements.ToDictionary(placement => placement.Id);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var placement in placements.Where(placement => placement.Quota is > 0))
        {
            var path = new Stack<string>();
            var current = placement;
            var visited = new HashSet<long>();
            while (visited.Add(current.Id))
            {
                path.Push(NormalizeSeatNamePart(current.Name));
                if (!current.ParentId.HasValue || !byId.TryGetValue(current.ParentId.Value, out var parent)) break;
                current = parent;
            }

            var labels = ParseSeatLabels(placement.SeatLabelsJson);
            for (var seatNumber = 1; seatNumber <= placement.Quota!.Value; seatNumber++)
            {
                var seatLabel = labels.TryGetValue(seatNumber, out var customLabel)
                    ? customLabel
                    : DefaultSeatLabel(placement, seatNumber);
                var nameParts = path.Append(NormalizeSeatNamePart(seatLabel)).ToArray();
                var key = string.Join('\u001F', nameParts);
                if (usedNames.Add(key)) continue;

                throw new InvalidOperationException(
                    $"Название места «{string.Join(" / ", nameParts)}» уже используется. Измените название контейнера, объекта или места.");
            }
        }
    }

    private async Task PreserveGuestSeatNumbersAfterDirectionChange(
        long eventId,
        IReadOnlyCollection<Placement> placements,
        int? nextQuota,
        int nextSeatStartNumber,
        bool nextSeatNumberingReversed)
    {
        if (!nextQuota.HasValue || nextQuota <= 0) return;

        var changedPlacements = placements
            .Where(placement => placement.SeatNumberingReversed != nextSeatNumberingReversed
                && placement.Quota == nextQuota
                && placement.SeatStartNumber == nextSeatStartNumber)
            .ToDictionary(placement => placement.Id);
        if (changedPlacements.Count == 0) return;

        var placementIds = changedPlacements.Keys.ToArray();
        var assignments = await db.Guests.AsNoTracking()
            .Where(guest => guest.EventId == eventId
                && guest.PlacementId.HasValue
                && placementIds.Contains(guest.PlacementId.Value)
                && guest.PlacementSeatNumber.HasValue)
            .Select(guest => new
            {
                guest.Id,
                PlacementId = guest.PlacementId!.Value,
                SeatNumber = guest.PlacementSeatNumber!.Value
            })
            .ToListAsync();
        if (assignments.Count == 0) return;

        var remappedSeats = assignments.ToDictionary(
            assignment => assignment.Id,
            assignment =>
            {
                var placement = changedPlacements[assignment.PlacementId];
                return placement.IsRow
                    ? nextQuota.Value - assignment.SeatNumber + 1
                    : assignment.SeatNumber == 1
                        ? 1
                        : nextQuota.Value - assignment.SeatNumber + 2;
            });
        var guestIds = remappedSeats.Keys.ToArray();

        // Move every occupied slot out of the positive range first so swapped seats
        // do not temporarily violate the unique placement/seat constraint.
        await db.Guests
            .Where(guest => guestIds.Contains(guest.Id))
            .ExecuteUpdateAsync(update => update.SetProperty(
                guest => guest.PlacementSeatNumber,
                guest => guest.PlacementSeatNumber * -1));

        var guests = await db.Guests.Where(guest => guestIds.Contains(guest.Id)).ToListAsync();
        foreach (var guest in guests) guest.PlacementSeatNumber = remappedSeats[guest.Id];
    }

    public Task<List<PlacementView>> Create(long eventId, PlacementInput input) => Transaction(eventId, async () =>
    {
        await ValidateInput(eventId, input);
        if (input.Count < 1 || input.Count > 100 || input.StartNumber < 1 || (long)input.StartNumber + input.Count > int.MaxValue)
            throw new InvalidOperationException("Можно создать от 1 до 100 объектов; начальный номер должен быть положительным.");
        if (input.DisplayChildrenAsRows && input.Count != 1)
            throw new InvalidOperationException("ЗАЛ создаётся одним пустым объектом. Ряды добавляются отдельно.");
        if (input.IsLabel && input.Count != 1)
            throw new InvalidOperationException("Надпись создаётся одним объектом.");
        if (input.Count > 1 && $"{input.Name.Trim()} {input.StartNumber + input.Count - 1}".Length > 150)
            throw new InvalidOperationException("Название с номером не должно превышать 150 символов.");
        var rowBatchId = input.Count > 1 ? Guid.NewGuid() : (Guid?)null;
        for (var i = 0; i < input.Count; i++)
        {
            var column = input.IsRow ? 0 : i % 3;
            var row = input.IsRow ? i : i / 3;
            db.Placements.Add(new Placement
            {
                EventId = eventId, ParentId = input.ParentId, GroupId = input.GroupId, Quota = input.Quota, DisplayChildrenAsRows = input.DisplayChildrenAsRows,
                CanvasX = input.CanvasX.HasValue ? input.CanvasX.Value + column * 220 : null,
                CanvasY = input.CanvasY.HasValue ? input.CanvasY.Value + row * (input.IsRow ? 54 : 220) : null,
                CanvasWidth = input.CanvasWidth,
                CanvasHeight = input.CanvasHeight,
                Color = NormalizeColor(input.Color), FontSize = input.IsLabel ? input.FontSize ?? 18 : null,
                SeatStartNumber = !input.IsLabel && !input.DisplayChildrenAsRows ? input.SeatStartNumber : 1, SeatNumberingReversed = !input.IsLabel && !input.DisplayChildrenAsRows && input.SeatNumberingReversed, SeatName = !input.IsLabel && !input.DisplayChildrenAsRows && !string.IsNullOrWhiteSpace(input.SeatName) ? input.SeatName.Trim() : null, Rotation = input.IsRow ? input.Rotation : 0, RowBatchId = rowBatchId, IsRow = input.IsRow, IsLabel = input.IsLabel,
                Name = input.Name.Trim() + (input.Count > 1 ? $" {input.StartNumber + i}" : "")
            });
        }
        await db.SaveChangesAsync();
        return await List(eventId);
    }, validateSeatNames: true);

    public sealed record RowRotation(long Id, int Rotation);

    public Task<List<PlacementView>> RotateRows(long eventId, IReadOnlyList<RowRotation> updates) => Transaction(eventId, async () =>
    {
        if (updates.Count == 0 || updates.Select(x => x.Id).Distinct().Count() != updates.Count || updates.Any(x => x.Rotation is < 0 or > 359))
            throw new InvalidOperationException("Некорректные параметры поворота рядов.");
        var ids = updates.Select(x => x.Id).ToArray();
        var rows = await db.Placements.Where(x => x.EventId == eventId && ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        if (rows.Count != ids.Length || rows.Values.Any(x => !x.IsRow))
            throw new InvalidOperationException("Один из рядов не найден.");
        foreach (var update in updates) rows[update.Id].Rotation = update.Rotation;
        await db.SaveChangesAsync();
        return await List(eventId);
    });

    public Task<List<PlacementView>> Update(long eventId, long id, PlacementInput input) => Transaction(eventId, async () =>
    {
        var p = await db.Placements.FirstOrDefaultAsync(x => x.Id == id && x.EventId == eventId) ?? throw new InvalidOperationException("Объект не найден.");
        await ValidateInput(eventId, input, id);
        if (input.Count < 1 || input.Count > 100 || input.StartNumber < 1 || (long)input.StartNumber + input.Count > int.MaxValue)
            throw new InvalidOperationException("Можно указать от 1 до 100 рядов; начальный номер должен быть положительным.");
        if (input.IsRow && input.Count > 1 && $"{input.Name.Trim()} {input.StartNumber + input.Count - 1}".Length > 150)
            throw new InvalidOperationException("Название с номером не должно превышать 150 символов.");

        var nextSeatStartNumber = !input.IsLabel && !input.DisplayChildrenAsRows ? input.SeatStartNumber : 1;
        var nextSeatNumberingReversed = !input.IsLabel && !input.DisplayChildrenAsRows && input.SeatNumberingReversed;
        var nextSeatName = !input.IsLabel && !input.DisplayChildrenAsRows && !string.IsNullOrWhiteSpace(input.SeatName) ? input.SeatName.Trim() : null;
        var seatNamingChanged = p.SeatStartNumber != nextSeatStartNumber
            || p.SeatNumberingReversed != nextSeatNumberingReversed
            || !string.Equals(p.SeatName, nextSeatName, StringComparison.Ordinal);
        await PreserveGuestSeatNumbersAfterDirectionChange(eventId, [p], input.Quota, nextSeatStartNumber, nextSeatNumberingReversed);
        p.ParentId = input.ParentId; p.GroupId = input.GroupId; p.Quota = input.Quota;
        p.DisplayChildrenAsRows = input.DisplayChildrenAsRows; p.CanvasX = input.CanvasX; p.CanvasY = input.CanvasY; p.CanvasWidth = input.CanvasWidth; p.CanvasHeight = input.CanvasHeight; p.Color = NormalizeColor(input.Color); p.SeatStartNumber = nextSeatStartNumber; p.SeatNumberingReversed = nextSeatNumberingReversed; p.SeatName = nextSeatName; p.IsRow = input.IsRow; p.Rotation = input.IsRow ? input.Rotation : 0; p.IsLabel = input.IsLabel; p.FontSize = input.IsLabel ? input.FontSize ?? 18 : null;
        p.SeatLabelsJson = seatNamingChanged ? SerializeSeatLabels(null) : SerializeSeatLabels(ParseSeatLabels(p.SeatLabelsJson), input.Quota);
        var preserveRowBatch = input.PreserveRowBatch && p.RowBatchId.HasValue;
        if (!preserveRowBatch && input.IsRow && input.Count > 1)
        {
            var batchId = p.RowBatchId ?? Guid.NewGuid();
            p.RowBatchId = batchId;
            p.Name = input.Name.Trim() + " " + input.StartNumber;
            for (var i = 1; i < input.Count; i++) db.Placements.Add(new Placement
            {
                EventId = eventId, ParentId = input.ParentId, GroupId = input.GroupId, Quota = input.Quota, DisplayChildrenAsRows = false,
                CanvasX = input.CanvasX, CanvasY = (input.CanvasY ?? 40) + i * 54, Color = NormalizeColor(input.Color), SeatStartNumber = input.SeatStartNumber, SeatNumberingReversed = input.SeatNumberingReversed, SeatName = string.IsNullOrWhiteSpace(input.SeatName) ? null : input.SeatName.Trim(), Rotation = input.Rotation, RowBatchId = batchId, IsRow = true,
                Name = input.Name.Trim() + " " + (input.StartNumber + i)
            });
        }
        else if (!preserveRowBatch)
        {
            p.RowBatchId = null;
            p.Name = input.Name.Trim();
        }
        await db.SaveChangesAsync();
        return await List(eventId);
    }, validateSeatNames: true);

    public Task<List<PlacementView>> UpdateRowBatch(long eventId, Guid batchId, PlacementInput input) => Transaction(eventId, async () =>
    {
        var groupedPlacements = await db.Placements.Where(x => x.EventId == eventId && x.RowBatchId == batchId).ToListAsync();
        if (groupedPlacements.Any(x => !x.IsRow))
            throw new InvalidOperationException("Свойства рядов можно менять только у однородной группы рядов.");
        var rows = groupedPlacements.OrderBy(x => x.Id).ToList();
        if (rows.Count == 0) throw new InvalidOperationException("Группа рядов не найдена.");
        if (input.DisplayChildrenAsRows || !input.Quota.HasValue || input.Quota <= 0 || input.Count < 1 || input.Count > 100)
            throw new InvalidOperationException("Для группы рядов укажите положительное количество мест и от 1 до 100 рядов.");
        await ValidateInput(eventId, input, rows[0].Id);
        if (input.Count < rows.Count)
        {
            var removed = rows.Skip(input.Count).ToList();
            if (await db.Guests.AnyAsync(x => x.EventId == eventId && x.PlacementId.HasValue && removed.Select(r => r.Id).Contains(x.PlacementId.Value)))
                throw new InvalidOperationException("Сначала снимите гостей с удаляемых рядов.");
            db.Placements.RemoveRange(removed);
            rows = rows.Take(input.Count).ToList();
        }
        await PreserveGuestSeatNumbersAfterDirectionChange(eventId, rows, input.Quota, input.SeatStartNumber, input.SeatNumberingReversed);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var seatNamingChanged = row.SeatStartNumber != input.SeatStartNumber
                || row.SeatNumberingReversed != input.SeatNumberingReversed
                || !string.Equals(row.SeatName, string.IsNullOrWhiteSpace(input.SeatName) ? null : input.SeatName.Trim(), StringComparison.Ordinal);
            row.Name = input.Name.Trim() + (input.Count > 1 ? " " + (input.StartNumber + i) : "");
            row.ParentId = input.ParentId; row.GroupId = input.GroupId; row.Quota = input.Quota; row.DisplayChildrenAsRows = false; row.Color = NormalizeColor(input.Color); row.SeatStartNumber = input.SeatStartNumber; row.SeatNumberingReversed = input.SeatNumberingReversed; row.SeatName = string.IsNullOrWhiteSpace(input.SeatName) ? null : input.SeatName.Trim(); row.IsRow = true; row.Rotation = input.Rotation;
            row.SeatLabelsJson = seatNamingChanged ? SerializeSeatLabels(null) : SerializeSeatLabels(ParseSeatLabels(row.SeatLabelsJson), input.Quota);
            row.RowBatchId = input.Count > 1 ? batchId : null;
        }
        for (var i = rows.Count; i < input.Count; i++) db.Placements.Add(new Placement
        {
            EventId = eventId, ParentId = input.ParentId, GroupId = input.GroupId, Quota = input.Quota, DisplayChildrenAsRows = false, Color = NormalizeColor(input.Color), SeatStartNumber = input.SeatStartNumber, SeatNumberingReversed = input.SeatNumberingReversed, SeatName = string.IsNullOrWhiteSpace(input.SeatName) ? null : input.SeatName.Trim(), Rotation = input.Rotation, RowBatchId = batchId, IsRow = true,
            Name = input.Name.Trim() + " " + (input.StartNumber + i), CanvasX = rows[0].CanvasX, CanvasY = (rows[0].CanvasY ?? 40) + i * 54
        });
        await db.SaveChangesAsync();
        return await List(eventId);
    }, validateSeatNames: true);

    public Task<List<PlacementView>> GroupRows(long eventId, IReadOnlyCollection<long> ids) => Transaction(eventId, async () =>
    {
        var all = await db.Placements.Where(x => x.EventId == eventId).ToListAsync();
        var groupedIds = ids.Distinct().ToHashSet();
        if (groupedIds.Count < 2 || groupedIds.Any(id => all.All(item => item.Id != id)))
            throw new InvalidOperationException("Выберите не менее двух объектов размещения.");

        // A container moves together with everything placed inside it.
        while (true)
        {
            var count = groupedIds.Count;
            foreach (var placement in all)
                if (placement.ParentId.HasValue && groupedIds.Contains(placement.ParentId.Value)) groupedIds.Add(placement.Id);
            if (count == groupedIds.Count) break;
        }

        var batchId = Guid.NewGuid();
        foreach (var placement in all.Where(item => groupedIds.Contains(item.Id))) placement.RowBatchId = batchId;
        await db.SaveChangesAsync();
        return await List(eventId);
    });

    public Task<List<PlacementView>> Copy(long eventId, IReadOnlyCollection<long> ids) => Transaction(eventId, async () =>
    {
        var all = await db.Placements.Where(x => x.EventId == eventId).ToListAsync();
        var copiedIds = ids.Distinct().ToHashSet();
        if (copiedIds.Count == 0 || copiedIds.Any(id => all.All(item => item.Id != id)))
            throw new InvalidOperationException("Выберите объекты для копирования.");

        while (true)
        {
            var count = copiedIds.Count;
            foreach (var placement in all)
                if (placement.ParentId.HasValue && copiedIds.Contains(placement.ParentId.Value)) copiedIds.Add(placement.Id);
            if (count == copiedIds.Count) break;
        }

        var source = all.Where(item => copiedIds.Contains(item.Id)).ToList();
        var copiedBatches = source.Where(item => item.RowBatchId.HasValue)
            .GroupBy(item => item.RowBatchId!.Value)
            .Where(batch => batch.Count() > 1)
            .ToDictionary(batch => batch.Key, _ => Guid.NewGuid());
        var map = new Dictionary<long, long>();

        while (map.Count < source.Count)
        {
            var ready = source.Where(item => !map.ContainsKey(item.Id)
                && (!item.ParentId.HasValue || !copiedIds.Contains(item.ParentId.Value) || map.ContainsKey(item.ParentId.Value))).ToList();
            if (ready.Count == 0) throw new InvalidOperationException("Некорректная структура объектов размещения.");

            foreach (var item in ready)
            {
                var copy = new Placement
                {
                    EventId = eventId,
                    ParentId = item.ParentId.HasValue && copiedIds.Contains(item.ParentId.Value) ? map[item.ParentId.Value] : item.ParentId,
                    GroupId = item.GroupId,
                    Name = item.Name,
                    Quota = item.Quota,
                    DisplayChildrenAsRows = item.DisplayChildrenAsRows,
                    CanvasX = item.CanvasX.HasValue ? item.CanvasX.Value + 48 : null,
                    CanvasY = item.CanvasY.HasValue ? item.CanvasY.Value + 48 : null,
                    CanvasWidth = item.CanvasWidth,
                    CanvasHeight = item.CanvasHeight,
                    Color = item.Color,
                    SeatLabelsJson = item.SeatLabelsJson,
                    RowBatchId = item.RowBatchId.HasValue && copiedBatches.TryGetValue(item.RowBatchId.Value, out var batchId) ? batchId : null,
                    IsRow = item.IsRow,
                    SeatStartNumber = item.SeatStartNumber, SeatNumberingReversed = item.SeatNumberingReversed, SeatName = item.SeatName, Rotation = item.Rotation, FontSize = item.FontSize, IsLabel = item.IsLabel
                };
                db.Placements.Add(copy);
                await db.SaveChangesAsync();
                map[item.Id] = copy.Id;
            }
        }

        return await List(eventId);
    }, validateSeatNames: true);

    public Task<List<PlacementView>> UngroupRows(long eventId, Guid batchId) => Transaction(eventId, async () =>
    {
        var rows = await db.Placements.Where(x => x.EventId == eventId && x.RowBatchId == batchId).ToListAsync();
        if (rows.Count == 0) throw new InvalidOperationException("Группа рядов не найдена.");
        foreach (var row in rows) row.RowBatchId = null;
        await db.SaveChangesAsync();
        return await List(eventId);
    });

    public Task<List<PlacementView>> UpdateSeatLabel(long eventId, long id, int seatNumber, string? label) => Transaction(eventId, async () =>
    {
        var placement = await db.Placements.FirstOrDefaultAsync(item => item.Id == id && item.EventId == eventId)
            ?? throw new InvalidOperationException("Объект размещения не найден.");
        if (!placement.Quota.HasValue || seatNumber < 1 || seatNumber > placement.Quota.Value)
            throw new InvalidOperationException("Указанное место не существует.");

        var normalized = label?.Trim() ?? "";
        if (normalized.Length > 60) throw new InvalidOperationException("Название места не должно превышать 60 символов.");
        var labels = ParseSeatLabels(placement.SeatLabelsJson);
        if (normalized.Length == 0) labels.Remove(seatNumber);
        else labels[seatNumber] = normalized;
        placement.SeatLabelsJson = SerializeSeatLabels(labels, placement.Quota);
        await db.SaveChangesAsync();
        return await List(eventId);
    }, validateSeatNames: true);

    public async Task<List<PlacementGuest>> Guests(long eventId, long groupId) {
        var scope = await GroupScope(eventId, groupId);
        return await db.Guests.AsNoTracking().Where(g => g.EventId == eventId && scope.Contains(g.GroupId) && SeatingEligibleStatuses.Contains(g.Status)).OrderBy(g => g.Name)
            .Select(g => new PlacementGuest(g.Id, g.Name, g.GuestCategory == null ? null : g.GuestCategory.Category!.Name, g.GroupId, g.Group!.Name, g.PlacementId, g.PlacementSeatNumber)).ToListAsync();
    }

    public async Task<List<PlacementGuest>> SeatedGuests(long eventId) => await db.Guests.AsNoTracking()
        .Where(g => g.EventId == eventId && g.PlacementId.HasValue && g.PlacementSeatNumber.HasValue)
        .OrderBy(g => g.Name)
        .Select(g => new PlacementGuest(g.Id, g.Name, g.GuestCategory == null ? null : g.GuestCategory.Category!.Name, g.GroupId, g.Group!.Name, g.PlacementId, g.PlacementSeatNumber))
        .ToListAsync();

    public Task<bool> AssignForUser(long eventId, long id, long guestId, bool remove, long loginId) => Transaction(eventId, async () =>
    {
        await guard.EnsureActiveAsync(eventId);
        var userGroupId = await permissions.GetUserGroupInEventAsync(loginId, eventId);
        if (!userGroupId.HasValue || !await permissions.HasPermissionAsync(loginId, eventId, "create_guest"))
            throw new UnauthorizedAccessException();
        var guest = await db.Guests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == guestId && item.EventId == eventId)
            ?? throw new InvalidOperationException("Гость не найден.");
        if (!await permissions.IsGroupInUserScopeAsync(eventId, guest.GroupId, userGroupId.Value))
            throw new UnauthorizedAccessException();
        return await Assign(eventId, id, guestId, remove);
    });

    public Task<bool> Assign(long eventId, long id, long guestId, bool remove) => Transaction(eventId, async () =>
    {
        if (!await db.Placements.AnyAsync(p => p.Id == id && p.EventId == eventId)) throw new InvalidOperationException("Объект не найден.");
        var guest = await db.Guests.FirstOrDefaultAsync(g => g.Id == guestId && g.EventId == eventId) ?? throw new InvalidOperationException("Гость не найден.");
        if (remove) { if (guest.PlacementId == id) { guest.PlacementId = null; guest.PlacementSeatNumber = null; } }
        else { guest.PlacementSeatNumber = await ResolveSeat(eventId, guest.GroupId, id, guest.Id); guest.PlacementId = id; }
        await db.SaveChangesAsync(); return true;
    });

    public Task<bool> Delete(long eventId, long? id, bool confirmed) => Transaction(eventId, async () =>
    {
        var all = await db.Placements.Where(x => x.EventId == eventId).ToListAsync();
        var ids = id.HasValue ? new HashSet<long> { id.Value } : all.Select(x => x.Id).ToHashSet();
        while (true) { var n = ids.Count; foreach (var p in all) if (p.ParentId.HasValue && ids.Contains(p.ParentId.Value)) ids.Add(p.Id); if (n == ids.Count) break; }
        if (!confirmed && await db.Guests.AnyAsync(g => g.EventId == eventId && g.PlacementId.HasValue && ids.Contains(g.PlacementId.Value)))
            throw new InvalidOperationException("В ветке есть гости. Подтвердите снятие их размещения.");
        await db.Guests.Where(g => g.EventId == eventId && g.PlacementId.HasValue && ids.Contains(g.PlacementId.Value)).ExecuteUpdateAsync(s => s.SetProperty(g => g.PlacementId, (long?)null).SetProperty(g => g.PlacementSeatNumber, (int?)null));
        db.Placements.RemoveRange(all.Where(p => ids.Contains(p.Id)));
        await db.SaveChangesAsync(); return true;
    });

    public async Task<object> Templates() => await db.PlacementTemplates.AsNoTracking().OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.CreatedAt }).ToListAsync();

    public Task<bool> SaveTemplate(long eventId, string name) => Transaction(eventId, async () =>
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 150) throw new InvalidOperationException("Укажите название шаблона до 150 символов.");
        var list = await List(eventId);
        if (list.Count == 0) throw new InvalidOperationException("Структура пуста.");
        db.PlacementTemplates.Add(new PlacementTemplate { Name = name.Trim(), CreatedAt = DateTimeOffset.UtcNow,
            Structure = JsonSerializer.Serialize(list.Select(x => x with { GroupId = null, GuestCount = 0, OccupiedSeatNumbers = [] })) });
        await db.SaveChangesAsync(); return true;
    });

    public Task<List<PlacementView>> ApplyTemplate(long eventId, long templateId, bool confirmed) => Transaction(eventId, async () =>
    {
        var template = await db.PlacementTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == templateId) ?? throw new InvalidOperationException("Шаблон не найден.");
        var source = JsonSerializer.Deserialize<List<PlacementView>>(template.Structure) ?? [];
        var rootGroupId = await db.Groups.AsNoTracking()
            .Where(group => group.EventId == eventId && group.ParentGroupId == null)
            .Select(group => (long?)group.Id)
            .SingleOrDefaultAsync() ?? throw new InvalidOperationException("Корневая группа мероприятия не найдена.");
        await Delete(eventId, null, confirmed);
        var map = new Dictionary<long, long>();
        while (map.Count < source.Count)
        {
            var ready = source.Where(x => !map.ContainsKey(x.Id) && (!x.ParentId.HasValue || map.ContainsKey(x.ParentId.Value))).ToList();
            if (ready.Count == 0) throw new InvalidOperationException("Некорректная структура шаблона.");
            foreach (var item in ready)
            {
                var p = new Placement { EventId = eventId, GroupId = rootGroupId, Name = item.Name, Quota = item.Quota, DisplayChildrenAsRows = item.DisplayChildrenAsRows, CanvasX = item.CanvasX, CanvasY = item.CanvasY, CanvasWidth = item.CanvasWidth, CanvasHeight = item.CanvasHeight, Color = NormalizeColor(item.Color), SeatLabelsJson = SerializeSeatLabels(item.SeatLabels, item.Quota), RowBatchId = item.RowBatchId, IsRow = item.IsRow, SeatStartNumber = item.SeatStartNumber, SeatNumberingReversed = item.SeatNumberingReversed, SeatName = item.SeatName, Rotation = item.Rotation, FontSize = item.FontSize, IsLabel = item.IsLabel, ParentId = item.ParentId.HasValue ? map[item.ParentId.Value] : null };
                db.Placements.Add(p); await db.SaveChangesAsync(); map[item.Id] = p.Id;
            }
        }
        return await List(eventId);
    }, validateSeatNames: true);
}

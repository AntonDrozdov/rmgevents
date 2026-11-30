using Application.Entities;
using Application.Services;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public sealed class GuestDirectoryService(ApplicationDbContext db, IPermissionService permissions)
{
    public async Task<IQueryable<GuestPerson>> VisiblePeople(long loginId)
    {
        var memberships = await db.Users.AsNoTracking().Where(x => x.LoginId == loginId).Select(x => new { x.EventId, x.GroupId }).ToListAsync();
        var scope = new HashSet<long>();
        foreach (var membership in memberships)
        {
            var groups = await db.Groups.AsNoTracking().Where(x => x.EventId == membership.EventId).Select(x => new { x.Id, ParentId = x.ParentGroupId }).ToListAsync();
            var branch = new HashSet<long> { membership.GroupId };
            while (true)
            {
                var count = branch.Count;
                foreach (var group in groups.Where(x => x.ParentId.HasValue && branch.Contains(x.ParentId.Value))) branch.Add(group.Id);
                if (branch.Count == count) break;
            }
            scope.UnionWith(branch);
        }
        return db.GuestPeople.Where(x => x.Participations.Any(p => !p.IsDeleted && scope.Contains(p.GroupId)));
    }
    public async Task<GuestPerson> Resolve(long eventId, long loginId, long personId)
    {
        if (!await permissions.HasPermissionAsync(loginId, eventId, "create_guest")) throw new UnauthorizedAccessException();
        var person = await (await VisiblePeople(loginId)).SingleOrDefaultAsync(x => x.Id == personId)
            ?? throw new UnauthorizedAccessException("Карточка человека недоступна.");
        if (await db.Guests.IgnoreQueryFilters().AnyAsync(x => x.EventId == eventId && x.PersonId == personId))
            throw new InvalidOperationException("Этот человек уже добавлен в мероприятие, в том числе в удалённые записи. Используйте существующее участие или восстановите его.");
        return person;
    }
}

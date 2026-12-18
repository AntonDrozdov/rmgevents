using Application.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Data;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<MailJob> MailJobs => Set<MailJob>();
    public DbSet<PasswordMailAttempt> PasswordMailAttempts => Set<PasswordMailAttempt>();
    public DbSet<ImageEntity> Images => Set<ImageEntity>();
    public DbSet<Login> Logins => Set<Login>();
    public DbSet<PasswordSetupToken> PasswordSetupTokens => Set<PasswordSetupToken>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<Group> Groups => Set<Group>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<GuestPerson> GuestPeople => Set<GuestPerson>();
    public DbSet<GuestMailAttempt> GuestMailAttempts => Set<GuestMailAttempt>();
    public DbSet<GuestMailAttachment> GuestMailAttachments => Set<GuestMailAttachment>();
    public DbSet<Placement> Placements => Set<Placement>();
    public DbSet<PlacementEditLock> PlacementEditLocks => Set<PlacementEditLock>();
    public DbSet<PlacementTemplate> PlacementTemplates => Set<PlacementTemplate>();
    public DbSet<TicketTemplate> TicketTemplates => Set<TicketTemplate>();
    public DbSet<InvitationTemplate> InvitationTemplates => Set<InvitationTemplate>();
    public DbSet<ConsentDocument> ConsentDocuments => Set<ConsentDocument>();
    public DbSet<GuestTicket> GuestTickets => Set<GuestTicket>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<GuestCategory> GuestCategories => Set<GuestCategory>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<GuestTag> GuestTags => Set<GuestTag>();
    public DbSet<GuestDecision> GuestDecisions => Set<GuestDecision>();
    public DbSet<EventLog> EventLogs => Set<EventLog>();
    public DbSet<OrganizationDepartment> OrganizationDepartments => Set<OrganizationDepartment>();
    public DbSet<OrganizationEmployee> OrganizationEmployees => Set<OrganizationEmployee>();
    public DbSet<GroupTemplate> GroupTemplates => Set<GroupTemplate>();
    public DbSet<GroupTemplateItem> GroupTemplateItems => Set<GroupTemplateItem>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.AddInterceptors(ProfileQueries);
    private static readonly GuestProfileQueryInterceptor ProfileQueries = new();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var changedPeople = ChangeTracker.Entries<GuestPerson>().Where(x => x.State == EntityState.Modified).ToList();
        foreach (var person in changedPeople)
        {
            person.Entity.UpdatedAt = DateTimeOffset.UtcNow;
            if (person.Property(x => x.Email).IsModified && !string.Equals(person.Property(x => x.Email).OriginalValue?.Trim(), person.Entity.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                var links = await Guests.IgnoreQueryFilters().Where(x => x.PersonId == person.Entity.Id && x.InvitationTokenHash != null).ToListAsync(cancellationToken);
                foreach (var link in links)
                {
                    var linkEntry = Entry(link);
                    if (linkEntry.Property(x => x.InvitationEmail).IsModified
                        && linkEntry.Property(x => x.Status).OriginalValue == "invited"
                        && link.Status == "invitation_accepted"
                        && string.Equals(link.InvitationEmail, person.Entity.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
                        continue;
                    link.InvitationTokenHash = null;
                    // Retain the historical recipient and accepted responses. Pending invites can be sent anew.
                    if (link.Status == "invited") link.Status = "approved";
                }
            }
        }
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<Guest>().Where(x => x.State == EntityState.Modified).ToList())
        {
            var before = entry.Property(x => x.Status).OriginalValue;
            if (before == entry.Entity.Status) continue;
            var decision = ChangeTracker.Entries<GuestDecision>().Where(x => x.State == EntityState.Added)
                .Select(x => x.Entity).LastOrDefault(x => x.FromStatus == null && (ReferenceEquals(x.Guest, entry.Entity) || x.GuestId == entry.Entity.Id));
            if (decision is null)
            {
                decision = new GuestDecision { Guest = entry.Entity, Action = "status_changed", ActorName = "Система", InitiatorKind = "system", CreatedAt = DateTimeOffset.UtcNow };
                GuestDecisions.Add(decision);
            }
            decision.FromStatus = before; decision.ToStatus = entry.Entity.Status;
        }
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    [DbFunction("regexp_replace", IsBuiltIn = true)]
    public static string RegexpReplace(string input, string pattern, string replacement, string flags)
        => throw new NotSupportedException("This method is translated to PostgreSQL regexp_replace.");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("corebackend");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}

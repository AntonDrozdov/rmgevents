using Application.Repositories;
using Application.Services;
using Infrastructure.Data;
using Infrastructure.Repositories;
using Infrastructure.Services;
using Application.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString, npgsqlOptions =>
            {
                npgsqlOptions.EnableRetryOnFailure();
                npgsqlOptions.MigrationsHistoryTable("__EFMigrationsHistory", "corebackend");
            }));
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddScoped<PlacementService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<IPasswordHasher<Login>, PasswordHasher<Login>>();
        services.AddOptions<MailQueueOptions>().BindConfiguration("MailQueue")
            .Validate(x => x.InteractiveTtlSeconds > 0 && x.BulkTtlSeconds > 0 && x.LeaseSeconds >= 10 &&
                x.PollMs > 0 && x.BulkDelayMs >= 0 && x.CleanupBatchSize > 0 && x.PauseSeconds > 0 &&
                x.CleanupHourMoscow is >= 0 and < 24 && x.RetryMinutes.All(m => m > 0)).ValidateOnStart();
        services.AddScoped<MailQueue>();
        services.AddSingleton<MailAvailability>();
        services.AddHostedService<InteractiveMailWorker>();
        services.AddHostedService<BulkMailWorker>();
        services.AddScoped<PasswordSetupService>();
        services.AddScoped<IPasswordSetupService>(sp => sp.GetRequiredService<PasswordSetupService>());
        services.AddScoped<ITicketRenderer, TicketRenderer>();
        services.AddScoped<InvitationService>();
        services.AddScoped<IInvitationService>(sp => sp.GetRequiredService<InvitationService>());
        services.AddScoped<PlacementEditLockService>();
        
        services.AddScoped<IImageRepository, ImageRepository>();
        services.AddScoped<IImageService, ImageService>();
        services.AddSingleton<ISidProtector, SidProtector>();
        services.AddSingleton<IAdminTokenService, AdminTokenService>();
        
        // New repositories
        services.AddScoped<ILoginRepository, LoginRepository>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IGroupRepository, GroupRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IGuestRepository, GuestRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ITagRepository, TagRepository>();
        services.AddScoped<IEventLogRepository, EventLogRepository>();
        
        // New services
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IGuestService, GuestService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IEventStateGuard, EventStateGuard>();
        services.AddScoped<IEventLogService, EventLogService>();
        services.AddScoped<IOrganizationStructureService, OrganizationStructureService>();
        services.AddScoped<IGroupTemplateService, GroupTemplateService>();

        return services;
    }
}

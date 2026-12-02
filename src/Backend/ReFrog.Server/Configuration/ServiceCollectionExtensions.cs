using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Administration.Persistence;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.IdentityVerification;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Server.Persistence;

namespace ReFrog.Server.Configuration;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddReFrogCore(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<AuthDbContext>(options => options.UseSqlServer(configuration.GetConnectionString("ReFrog")));
        services.AddScoped<VolunteerAccessAccountLock>();
        services.AddIdentityCore<AuthAccount>(options =>
        {
            options.Password.RequiredLength = 6;
            options.Password.RequiredUniqueChars = 1;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireDigit = true;
            options.Password.RequireNonAlphanumeric = true;
            options.User.RequireUniqueEmail = true;
            options.Tokens.PasswordResetTokenProvider = RecoveryTokenProvider.ProviderName;
            // The user name is the verified email, which registration already validates
            // (FR-AUTH-account-signup: any domain), so Identity's narrower character list must not apply.
            options.User.AllowedUserNameCharacters = string.Empty;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AuthDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddTokenProvider<RecoveryTokenProvider>(RecoveryTokenProvider.ProviderName);

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddCookie(IdentityConstants.ApplicationScheme, options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = AuthCookieValidation.ValidateAsync;
            });
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
        services.AddSingleton<IPostConfigureOptions<CookieAuthenticationOptions>, CookieTimeProviderConfiguration>();
        services.AddAuthorization();
        services.AddAntiforgery();
        services.AddScoped<EfVerificationChallengeStore>();
        services.AddScoped<IVerificationChallengeStore>(provider => provider.GetRequiredService<EfVerificationChallengeStore>());
        services.AddScoped<VerificationChallengeService>();
        services.AddScoped<ITcuVerificationReader, EfTcuVerificationReader>();
        services.AddHttpContextAccessor();
        services.AddScoped<EfVolunteerAccessStateProvider>();
        services.AddScoped<IVolunteerAccessStateProvider>(provider => provider.GetRequiredService<EfVolunteerAccessStateProvider>());
        services.AddScoped<IEventVolunteerAccessProvider>(provider => provider.GetRequiredService<EfVolunteerAccessStateProvider>());
        services.AddScoped<IEventVolunteerAccessWriter>(provider => provider.GetRequiredService<EfVolunteerAccessStateProvider>());
        services.AddScoped<VolunteerEmailApprovalStore>();
        services.AddScoped<VolunteerRemovalAccessStore>();
        services.AddScoped<VolunteerEmailApprovalService>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<AffiliationService>();
        services.AddScoped<IAuthRepository, EfAuthRepository>();
        services.AddScoped<IAccountEmailDirectory, EfAccountEmailDirectory>();
        services.AddScoped<IAdministratorSignInAudit, EfAdministratorSignInAudit>();
        services.AddScoped<RegistrationService>();
        services.AddScoped<SessionService>();
        services.AddScoped<IRecoveryRepository, EfRecoveryRepository>();
        services.AddScoped<RecoveryService>();
        services.AddScoped<SqlUnitOfWork>();
        services.AddDbContext<InfoDbContext>((provider, options) =>
            InfoDbContext.Configure(options, provider.GetRequiredService<SqlUnitOfWork>().Connection));
        services.AddScoped<IEventInfoStore, EfEventInfoStore>();
        services.AddScoped<InfoService>();
        services.AddScoped<IRoleGuideStore, EfRoleGuideStore>();
        services.AddScoped<RoleGuideService>();
        services.AddScoped<IEventConfigStore, EfEventConfigStore>();
        services.AddScoped<EventConfigService>();
        services.AddDbContext<AdmDbContext>((provider, options) =>
            AdmDbContext.Configure(options, provider.GetRequiredService<SqlUnitOfWork>().Connection));
        services.AddScoped<IAdminAuditLog, EfAdminAuditLog>();
        services.AddScoped<AdminAuthorization>();
        services.AddScoped<IShiftStore, EfShiftStore>();
        services.AddScoped<ShiftService>();
        services.AddScoped<ShiftAdminService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<VolunteerRequestReviewService>();
        services.AddScoped<VolunteerRemovalReceiptStore>();
        services.AddScoped<VolunteerRemovalService>();
        services.AddDbContext<VolDbContext>((provider, options) =>
            VolDbContext.Configure(options, provider.GetRequiredService<SqlUnitOfWork>().Connection));
        services.AddScoped<IVolStore, EfVolStore>();
        services.AddScoped<IAssignmentQueryService, AssignmentQueryService>();
        services.AddScoped<VolunteerAuthorization>();
        services.AddScoped<AssignmentService>();
        services.AddScoped<ScheduleService>();
        services.AddScoped<VolunteerAccessRequestStore>();
        services.AddScoped<VolunteerAccessRequestService>();
        services.AddScoped<VolunteerAccessRequestReviewService>();
        if (string.Equals(configuration["Email:Provider"], "MicrosoftGraph", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IEmailSender, MicrosoftGraphEmailSender>();
        }
        else if (string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddScoped<IEmailSender, UnavailableEmailSender>();
        }
        services.AddSingleton(provider =>
        {
            var activeVersion = configuration.GetValue<int>("Authentication:ActiveVerificationKeyVersion");
            var keys = configuration.GetSection("Authentication:VerificationKeys").GetChildren()
                .ToDictionary(section => int.Parse(section.Key, System.Globalization.CultureInfo.InvariantCulture),
                    section => Convert.FromBase64String(section.Value ?? string.Empty));
            if (!keys.TryGetValue(activeVersion, out var activeKey) || activeKey.Length < 32 ||
                keys.Values.Any(key => key.Length < 32))
            {
                throw new InvalidOperationException("Verification HMAC keys are not configured.");
            }

            return new VerificationCode(keys, activeVersion);
        });
        return services;
    }
}

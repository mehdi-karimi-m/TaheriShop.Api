using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Authentication;
using TaheriShop.Infrastructure.Identity.Captcha;
using TaheriShop.Infrastructure.Identity.Sms;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity;

public static class IdentityServiceCollectionExtensions
{
    public static IServiceCollection AddTaheriIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<IdentityDataContext>(options => options.UseSqlServer(
            configuration.GetConnectionString("TaheriShop") ?? throw new InvalidOperationException("Configure ConnectionStrings:TaheriShop.")));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                configuration.GetSection("Identity").Bind(options);
                options.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<IdentityDataContext>()
            .AddDefaultTokenProviders()
            .AddUserValidator<ProfileValidator>();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "__Host-TaheriShop.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Events.OnRedirectToLogin = context => SetStatus(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => SetStatus(context, StatusCodes.Status403Forbidden);
            options.Events.OnValidatePrincipal = async context =>
            {
                await SecurityStampValidator.ValidatePrincipalAsync(context);
                if (context.Principal is null) return;
                var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                var user = await users.GetUserAsync(context.Principal);
                if (user is null || !user.IsActive)
                {
                    context.RejectPrincipal();
                    return;
                }
                if (user.TwoFactorEnabled && !context.Principal.HasClaim(ClaimTypes.AuthenticationMethod, "mfa"))
                {
                    var db = context.HttpContext.RequestServices.GetRequiredService<IdentityDataContext>();
                    var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                    var settings = await db.SecuritySettings.AsNoTracking().SingleAsync(entry => entry.Id == 1);
                    var now = clock.GetUtcNow().UtcDateTime;
                    if (!user.TwoFactorSuspendedIndefinitely && !settings.TwoFactorSuspendedIndefinitely &&
                        !(user.TwoFactorSuspendedUntilUtc > now) && !(settings.TwoFactorSuspendedUntilUtc > now))
                        context.RejectPrincipal();
                }
            };
        });
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.Zero;
            options.OnRefreshingPrincipal = context =>
            {
                var method = context.CurrentPrincipal?.FindFirst(ClaimTypes.AuthenticationMethod);
                if (method is not null && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                    identity.AddClaim(method);
                return Task.CompletedTask;
            };
        });
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "__Host-TaheriShop.Antiforgery";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        services.AddAuthorization(options =>
        {
            foreach (var permission in UserPermissions.All)
                options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(permission)));
        });
        services.AddScoped<IAuthorizationHandler, PermissionHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddOptions<Authentication.AuthenticationOptions>().Bind(configuration.GetSection("Authentication"))
            .Validate(options => options.ChallengeLifetimeMinutes > 0 && options.MaximumChallengeAttempts > 0 && options.SmsCooldownSeconds >= 0,
                "Challenge lifetime and attempt limit must be positive; SMS cooldown cannot be negative.").ValidateOnStart();
        services.AddScoped<ChallengeService>();
        services.AddScoped<Customers.CustomerProvisioner>();
        services.AddScoped<Customers.CustomerQueries>();
        services.AddScoped<Catalog.CatalogQueries>();
        services.AddScoped<Finance.FinancialPostingService>();
        services.AddScoped<Finance.FinancialQueries>();
        services.AddScoped<Finance.InstallmentService>();
        services.AddOptions<CaptchaOptions>().Bind(configuration.GetSection("Captcha"))
            .Validate(options => options.Provider is CaptchaService.GoogleProvider or CaptchaService.InternalProvider,
                "Captcha:Provider must be GoogleRecaptcha or InternalImage.")
            .Validate(options => double.IsFinite(options.MinimumScore) && options.MinimumScore is >= 0 and <= 1,
                "Captcha:MinimumScore must be between zero and one.").ValidateOnStart();
        services.AddHttpClient<GoogleCaptchaVerifier>(client => client.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
        services.AddScoped<CaptchaService>();
        services.AddOptions<Payments.OnlinePaymentOptions>().Bind(configuration.GetSection("OnlinePayments"))
            .Validate(o => !o.Enabled || (o.Provider == "PayPing" && o.AmountUnit is "Rial" or "Toman" && o.ReportAmountUnit is "Rial" or "Toman" && !string.IsNullOrWhiteSpace(o.AccessToken) &&
                Uri.TryCreate(o.PublicBaseUrl, UriKind.Absolute, out var u) && u.Scheme == "https" && string.IsNullOrEmpty(u.Query) && string.IsNullOrEmpty(u.Fragment)),
                "Enabled PayPing payments require a private token and an HTTPS public base URL.").ValidateOnStart();
        services.AddHttpClient<TaheriShop.Application.Contract.Payments.IPaymentGateway, Payments.PayPingGateway>(client => client.Timeout = TimeSpan.FromSeconds(15)).RemoveAllLoggers();
        services.AddScoped<Payments.OnlinePaymentService>();
        services.AddScoped<CardTransfers.CardTransferService>();
        services.AddHostedService<Payments.OnlinePaymentWorker>();
        services.AddVerificationSms(configuration);
        return services;
    }

    private static Task SetStatus(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }
}

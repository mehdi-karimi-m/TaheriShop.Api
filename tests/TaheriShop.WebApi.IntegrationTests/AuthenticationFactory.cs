using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Application.Contract.Messaging;
using TaheriShop.Infrastructure.Identity.Captcha;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class AuthenticationFactory : WebApplicationFactory<Program>
{
    public const string Password = "Synthetic-test-pass1!";
    private readonly SqliteConnection _connection = new(new SqliteConnectionStringBuilder { DataSource = ":memory:" }.ToString());
    public TestClock Clock { get; } = new();
    public FakeSms Sms { get; } = new();
    public string CaptchaResponse { get; set; } = "valid";
    public Guid AdminId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid OperatorId { get; private set; }
    public string? StaticRoot { get; init; }
    public Action<IServiceCollection>? ExtraServices { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (StaticRoot is not null) builder.UseWebRoot(StaticRoot);
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Captcha:Provider"] = "GoogleRecaptcha",
            ["Captcha:SecretKey"] = "synthetic-key",
            ["Captcha:AllowedHostnames:0"] = "example.test",
            ["Authentication:RequestsPerMinute"] = "10000",
            ["Authentication:SmsCooldownSeconds"] = "0"
        }));
        builder.ConfigureServices(services =>
        {
            _connection.Open();
            services.RemoveAll<DbContextOptions<IdentityDataContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityDataContext>>();
            services.AddDbContext<IdentityDataContext>(options => options.UseSqlite(_connection));
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ISmsSender>(Sms);
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.Configure<SecurityStampValidatorOptions>(options => options.TimeProvider = Clock);
            services.Configure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options => options.TimeProvider = Clock);
            services.AddHttpClient<GoogleCaptchaVerifier>().ConfigurePrimaryHttpMessageHandler(() => new FakeGoogleHandler(this));
            services.AddLogging(logging => logging.ClearProviders());
            ExtraServices?.Invoke(services);
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        await db.Database.EnsureCreatedAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { UserRoles.SuperAdmin, UserRoles.Operator, UserRoles.Customer })
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(role))).Succeeded);
        AdminId = await AddUser(users, "admin", UserRoles.SuperAdmin, "09120000001");
        OperatorId = await AddUser(users, "operator", UserRoles.Operator, "09120000002");
        CustomerId = await AddUser(users, "customer", UserRoles.Customer, "09120000003");
        await using var transaction = await db.Database.BeginTransactionAsync();
        await scope.ServiceProvider.GetRequiredService<TaheriShop.Infrastructure.Identity.Customers.CustomerProvisioner>().CreateAsync(CustomerId, AdminId);
        await transaction.CommitAsync();
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://example.test"),
        AllowAutoRedirect = false
    });

    private static async Task<Guid> AddUser(UserManager<ApplicationUser> users, string name, string role, string mobile)
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = name, FirstName = "Example", LastName = "User", PhoneNumber = mobile };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        return user.Id;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }

    private sealed class FakeGoogleHandler(AuthenticationFactory factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (factory.CaptchaResponse == "unavailable") throw new HttpRequestException("Offline");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    success = factory.CaptchaResponse != "invalid",
                    score = factory.CaptchaResponse == "low-score" ? 0.1 : 0.9,
                    action = factory.CaptchaResponse == "wrong-action" ? "register" : "login",
                    hostname = factory.CaptchaResponse == "wrong-host" ? "attacker.test" : "example.test",
                    challenge_ts = factory.Clock.GetUtcNow().AddMinutes(factory.CaptchaResponse == "expired" ? -3 : 0)
                }))
            });
        }
    }
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan amount) => _now += amount;
}

public sealed class FakeSms : ISmsSender
{
    public List<(string Mobile, string Code)> Messages { get; } = [];
    public bool Fail { get; set; }
    public Task SendVerificationCodeAsync(string mobileNumber, string code, CancellationToken cancellationToken)
    {
        if (Fail) throw new TaheriShop.Infrastructure.Identity.Sms.SmsDeliveryException();
        Messages.Add((mobileNumber, code));
        return Task.CompletedTask;
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Authentication;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public class AuthenticationTests
{
    [Fact]
    public async Task PasswordLogin_DefaultsToSingleFactorAndIssuesSecureCookie()
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();

        var response = await Login(client, "customer");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SignedIn", (await Json(response)).GetProperty("status").GetString());
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("__Host-TaheriShop.Session="));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Empty(factory.Sms.Messages);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("low-score")]
    [InlineData("wrong-action")]
    [InlineData("wrong-host")]
    [InlineData("expired")]
    public async Task Captcha_InvalidProofCannotIssueSession(string response)
    {
        using var factory = await CreateFactory();
        factory.CaptchaResponse = response;
        using var client = factory.NewClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await Login(client, "customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Captcha_OutageDoesNotSilentlyEnableFallbackOrBypass()
    {
        using var factory = await CreateFactory();
        factory.CaptchaResponse = "unavailable";
        using var client = factory.NewClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Login(client, "customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        var captcha = await Json(await client.GetAsync("/api/auth/captcha"));
        Assert.Equal("GoogleRecaptcha", captcha.GetProperty("provider").GetString());
    }

    [Fact]
    public async Task Login_WithoutAntiforgeryTokenIsRejected()
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest("customer", AuthenticationFactory.Password, new CaptchaProof("valid", null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("customer")]
    [InlineData("operator")]
    public async Task NonSuperAdmin_CannotCreateUsersOrChangeSecurity(string name)
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await Login(client, name)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(client, "/api/admin/security/two-factor-suspension",
            new SuspensionRequest(AuthenticationFactory.Password, "Test", null, true), HttpMethod.Put)).StatusCode);
    }

    [Fact]
    public async Task SuperAdmin_CreatesStaffAndRejectsSharedMobileAndMissingProfile()
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();
        await Login(client, "admin");
        var profile = new UserProfileRequest { FirstName = "Example", LastName = "Operator", MobileNumber = "09120000004" };
        Assert.Equal(HttpStatusCode.Created, (await Post(client, "/api/admin/users",
            new CreateUserRequest("operator2", AuthenticationFactory.Password, profile, UserRoles.Operator))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, "/api/admin/users",
            new CreateUserRequest("duplicate", AuthenticationFactory.Password, profile with { MobileNumber = "+989120000004" }, UserRoles.Customer))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, "/api/admin/users",
            new CreateUserRequest("missing", AuthenticationFactory.Password, profile with { FirstName = "" }, UserRoles.Customer))).StatusCode);
    }

    [Fact]
    public async Task SmsEnrollment_ProvesNumberAndLoginRequiresSingleUseSecondFactor()
    {
        using var factory = await CreateFactory();
        using var setupClient = factory.NewClient();
        await Login(setupClient, "customer");
        var send = await Json(await Post(setupClient, "/api/security/two-factor/sms/send",
            new SmsChallengeRequest(AuthenticationFactory.Password, ChallengeService.EnableSmsPurpose)));
        Assert.Equal(HttpStatusCode.OK, (await Post(setupClient, "/api/security/two-factor/sms/enable",
            new SmsEnableRequest(send.GetProperty("challengeId").GetGuid(), factory.Sms.Messages.Last().Code))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setupClient.GetAsync("/api/auth/me")).StatusCode);

        using var client = factory.NewClient();
        var passwordResponse = await Login(client, "customer");
        var login = await Json(passwordResponse);
        Assert.Equal("TwoFactorRequired", login.GetProperty("status").GetString());
        Assert.False(passwordResponse.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(cookie => cookie.StartsWith("__Host-TaheriShop.Session=")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        var id = login.GetProperty("challengeId").GetGuid();
        var code = factory.Sms.Messages.Last().Code;
        Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/auth/two-factor", new CompleteLoginRequest(id, code))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        using var replayClient = factory.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(replayClient, "/api/auth/two-factor", new CompleteLoginRequest(id, code))).StatusCode);
    }

    [Fact]
    public async Task AuthenticatorEnrollment_UsesTotpAndIssuesRecoveryCodes()
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();
        await Login(client, "customer");
        var setup = await Json(await Post(client, "/api/security/two-factor/authenticator/setup", new PasswordRequest(AuthenticationFactory.Password)));
        var key = setup.GetProperty("sharedKey").GetString()!;
        var enabled = await Json(await Post(client, "/api/security/two-factor/authenticator/enable",
            new AuthenticatorEnableRequest(AuthenticationFactory.Password, Totp(key))));
        var recoveryCodes = enabled.GetProperty("recoveryCodes").EnumerateArray().Select(value => value.GetString()!).ToArray();
        Assert.Equal(10, recoveryCodes.Length);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        using var loginClient = factory.NewClient();
        var login = await Json(await Login(loginClient, "customer"));
        Assert.Equal("Authenticator", login.GetProperty("method").GetString());
        Assert.Equal(HttpStatusCode.OK, (await Post(loginClient, "/api/auth/two-factor",
            new CompleteLoginRequest(login.GetProperty("challengeId").GetGuid(), Totp(key)))).StatusCode);

        using var recoveryClient = factory.NewClient();
        var recovery = await Json(await Login(recoveryClient, "customer"));
        Assert.Equal(HttpStatusCode.OK, (await Post(recoveryClient, "/api/auth/two-factor",
            new CompleteLoginRequest(recovery.GetProperty("challengeId").GetGuid(), recoveryCodes[0], true))).StatusCode);
        using var duplicateClient = factory.NewClient();
        var duplicate = await Json(await Login(duplicateClient, "customer"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(duplicateClient, "/api/auth/two-factor",
            new CompleteLoginRequest(duplicate.GetProperty("challengeId").GetGuid(), recoveryCodes[0], true))).StatusCode);
    }

    [Fact]
    public async Task SmsOutageDoesNotSignInOrKeepUsableChallenge()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        factory.Sms.Fail = true;
        using var client = factory.NewClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Login(client, "customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        Assert.True(await db.AuthenticationChallenges.AllAsync(entry => entry.Consumed));
    }

    [Fact]
    public async Task RepeatedWrongCodesCannotSignIn()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        using var client = factory.NewClient();
        var login = await Json(await Login(client, "customer"));
        var id = login.GetProperty("challengeId").GetGuid();
        var correct = factory.Sms.Messages.Last().Code;
        for (var index = 0; index < 5; index++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/two-factor", new CompleteLoginRequest(id, "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/two-factor", new CompleteLoginRequest(id, correct))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task TemporarySuspensionExpiresWithoutRemovingEnrollmentOrLeavingPasswordSessionValid()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        using var admin = factory.NewClient();
        await Login(admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, $"/api/admin/users/{factory.CustomerId}/two-factor-suspension",
            new SuspensionRequest(AuthenticationFactory.Password, "Provider outage", factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(10)), HttpMethod.Put)).StatusCode);
        using var customer = factory.NewClient();
        Assert.Equal("SignedIn", (await Json(await Login(customer, "customer"))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/auth/me")).StatusCode);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/auth/me")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("customer");
        Assert.True(user!.TwoFactorEnabled);
        Assert.Equal(ChallengeService.SmsMethod, user.TwoFactorMethod);
    }

    [Fact]
    public async Task GlobalManualSuspensionAndResumeAreAuditedAndDoNotEraseEnrollment()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        using var admin = factory.NewClient();
        await Login(admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, "/api/admin/security/two-factor-suspension",
            new SuspensionRequest(AuthenticationFactory.Password, "Provider outage", null, true), HttpMethod.Put)).StatusCode);
        using var customer = factory.NewClient();
        Assert.Equal("SignedIn", (await Json(await Login(customer, "customer"))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, "/api/admin/security/two-factor-suspension",
            new SuspensionRequest(AuthenticationFactory.Password, "Provider restored", null), HttpMethod.Put)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/auth/me")).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        Assert.Equal(2, await db.SecurityAudit.CountAsync(entry => entry.Action == "GlobalTwoFactorSuspensionChanged"));
    }

    [Fact]
    public async Task OperatorPermissionsAreChangedBySuperAdminAndEnforcedWithoutRelogin()
    {
        using var factory = await CreateFactory();
        using var admin = factory.NewClient();
        await Login(admin, "admin");
        var change = new PermissionChangeRequest(AuthenticationFactory.Password, "Test restriction",
            new Dictionary<string, bool> { [UserPermissions.RecordPayments] = false, [UserPermissions.ManageCustomers] = true });
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, $"/api/admin/users/{factory.OperatorId}/permissions", change, HttpMethod.Put)).StatusCode);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByNameAsync("operator"))!;
        var principal = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync(user);
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        Assert.False((await authorization.AuthorizeAsync(principal, null, UserPermissions.RecordPayments)).Succeeded);
        Assert.True((await authorization.AuthorizeAsync(principal, null, UserPermissions.ManageCustomers)).Succeeded);
        using var operatorClient = factory.NewClient();
        await Login(operatorClient, "operator");
        Assert.Equal(HttpStatusCode.Forbidden, (await operatorClient.GetAsync("/api/admin/security")).StatusCode);
    }

    [Fact]
    public async Task InternalCaptchaIsRasterSingleUseAndCanBeSelectedOnlyBySuperAdmin()
    {
        using var factory = await CreateFactory();
        using var admin = factory.NewClient();
        await Login(admin, "admin");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, "/api/admin/security/captcha",
            new CaptchaProviderRequest(AuthenticationFactory.Password, "Google outage", "InternalImage"), HttpMethod.Put)).StatusCode);
        using var client = factory.NewClient();
        var image = await Json(await client.GetAsync("/api/auth/captcha"));
        Assert.StartsWith("data:image/png;base64,", image.GetProperty("image").GetString());
        var id = image.GetProperty("challengeId").GetGuid();
        var proof = new CaptchaProof(null, id, "incorrect");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, "/api/auth/login", new LoginRequest("customer", AuthenticationFactory.Password, proof))).StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().CaptchaChallenges.FindAsync(id))!.Consumed);
    }

    [Fact]
    public async Task InternalCaptcha_CorrectAnswerCanSignInOnlyOnce()
    {
        using var factory = await CreateFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var settings = await db.SecuritySettings.SingleAsync();
        settings.CaptchaProvider = "InternalImage";
        await db.SaveChangesAsync();
        using var client = factory.NewClient();
        var captcha = await Json(await client.GetAsync("/api/auth/captcha"));
        var id = captcha.GetProperty("challengeId").GetGuid();
        var challenge = (await db.CaptchaChallenges.FindAsync(id))!;
        var answer = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("TaheriShop.Captcha.v1").Unprotect(challenge.ProtectedAnswer);
        var request = new LoginRequest("customer", AuthenticationFactory.Password, new CaptchaProof(null, id, answer));
        Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/auth/login", request)).StatusCode);
        using var replay = factory.NewClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(replay, "/api/auth/login", request)).StatusCode);
    }

    [Fact]
    public async Task Challenge_ExpiredOrInvalidatedBySecurityStampCannotSignIn()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        using var client = factory.NewClient();
        var login = await Json(await Login(client, "customer"));
        var id = login.GetProperty("challengeId").GetGuid();
        var code = factory.Sms.Messages.Last().Code;
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/two-factor", new CompleteLoginRequest(id, code))).StatusCode);

        var next = await Json(await Login(client, "customer"));
        var nextCode = factory.Sms.Messages.Last().Code;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.UpdateSecurityStampAsync((await users.FindByNameAsync("customer"))!)).Succeeded);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/two-factor",
            new CompleteLoginRequest(next.GetProperty("challengeId").GetGuid(), nextCode))).StatusCode);
    }

    [Fact]
    public async Task RecoveryCodeStillWorksWhenSmsProviderIsDown()
    {
        using var factory = await CreateFactory();
        await EnableSmsDirectly(factory);
        string recoveryCode;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            recoveryCode = (await users.GenerateNewTwoFactorRecoveryCodesAsync((await users.FindByNameAsync("customer"))!, 1))!.Single();
        }
        factory.Sms.Fail = true;
        using var client = factory.NewClient();
        var login = await Json(await Post(client, "/api/auth/login",
            new LoginRequest("customer", AuthenticationFactory.Password, new CaptchaProof("valid", null, null), true)));
        Assert.Equal("RecoveryCode", login.GetProperty("method").GetString());
        Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/auth/two-factor",
            new CompleteLoginRequest(login.GetProperty("challengeId").GetGuid(), recoveryCode, true))).StatusCode);
        Assert.Empty(factory.Sms.Messages);
    }

    [Fact]
    public async Task IncorrectPasswordsLockTheAccountAfterConfiguredAttempts()
    {
        using var factory = await CreateFactory();
        using var client = factory.NewClient();
        for (var index = 0; index < 5; index++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/login",
                new LoginRequest("customer", "incorrect", new CaptchaProof("valid", null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(client, "customer")).StatusCode);
    }

    private static async Task<AuthenticationFactory> CreateFactory()
    {
        var factory = new AuthenticationFactory();
        await factory.InitializeAsync();
        return factory;
    }

    private static async Task EnableSmsDirectly(AuthenticationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByNameAsync("customer"))!;
        user.TwoFactorEnabled = true;
        user.TwoFactorMethod = ChallengeService.SmsMethod;
        user.PhoneNumberConfirmed = true;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
    }

    private static Task<HttpResponseMessage> Login(HttpClient client, string name) => Post(client, "/api/auth/login",
        new LoginRequest(name, AuthenticationFactory.Password, new CaptchaProof("valid", null, null)));

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object payload, HttpMethod? method = null)
    {
        var token = await Json(await client.GetAsync("/api/auth/antiforgery"));
        using var message = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
        message.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
        return await client.SendAsync(message);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string Totp(string key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        var buffer = 0; var bits = 0;
        foreach (var character in key.ToUpperInvariant())
        {
            buffer = (buffer << 5) | alphabet.IndexOf(character); bits += 5;
            if (bits >= 8) { bits -= 8; bytes.Add((byte)(buffer >> bits)); }
        }
        var counter = BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 15;
        var value = ((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1000000).ToString("D6");
    }
}

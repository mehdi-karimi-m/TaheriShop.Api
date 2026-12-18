using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Domain;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class CustomerAccountsTests
{
    [Theory]
    [InlineData("-120000", "Debtor")]
    [InlineData("50000", "Creditor")]
    [InlineData("0", "Settled")]
    [InlineData("99999999999999999999", "Creditor")]
    public async Task Create_AtomicallyCreatesLoginAndFinancialAccountWithExactOpeningBalance(string amount, string status)
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin");
        var response = await Send(admin, "/api/customers", NewCustomer(amount));
        var created = await Json(response); var id = created.GetProperty("id").GetString();
        var account = await Json(await admin.GetAsync($"/api/customers/{id}/account"));
        Assert.Equal(amount, account.GetProperty("openingBalance").GetString());
        Assert.Equal(amount, account.GetProperty("balance").GetString());
        Assert.Equal(status, account.GetProperty("status").GetString());
        Assert.Equal("IRR", account.GetProperty("currency").GetString());
        using var customer = await Login(factory, "new-customer");
        var own = await Json(await customer.GetAsync("/api/my/account"));
        Assert.Equal(id, own.GetProperty("customerId").GetString());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        Assert.True(await db.SecurityAudit.AnyAsync(entry => entry.Action == "CustomerCreated"));
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("1.0")]
    [InlineData("100000000000000000000")]
    [InlineData("-79228162514264337593543950335")]
    [InlineData("1e5")]
    public async Task Create_RejectsFractionalOrOutOfRangeRialsWithoutCreatingAnIdentity(string amount)
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin");
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/customers", NewCustomer(amount))).StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Users.AnyAsync(user => user.UserName == "new-customer"));
    }

    [Fact]
    public async Task Create_RequiresReasonAndUniqueMobile_AndRollsBackFailedIdentity()
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin");
        var missingReason = NewCustomer("-10") with { OpeningBalanceReason = null };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/customers", missingReason)).StatusCode);
        var duplicate = NewCustomer("0") with { Profile = new() { FirstName = "Example", LastName = "User", MobileNumber = "+989120000003" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(admin, "/api/customers", duplicate)).StatusCode);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Customers.CountAsync());
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("customer")]
    public async Task CustomerCreation_RemainsSuperAdminOnly(string name)
    {
        using var factory = await Factory(); using var client = await Login(factory, name);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "/api/customers", NewCustomer("0"))).StatusCode);
    }

    [Fact]
    public async Task Customer_CanOnlyReadOwnAccount_AndOperatorCanReadButNotEdit()
    {
        using var factory = await Factory(); using var customer = await Login(factory, "customer");
        using var staff = await Login(factory, "operator"); var id = await CustomerId(factory);
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync("/api/my/statement")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync($"/api/customers/{id}/statement")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/customers")).StatusCode);
        var detail = await Json(await staff.GetAsync($"/api/customers/{id}"));
        var edit = new { profile = detail.GetProperty("profile"), version = detail.GetProperty("version"), reason = "Synthetic edit" };
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(staff, $"/api/customers/{id}", edit, HttpMethod.Put)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/my/statement")).StatusCode);
        using var admin = await Login(factory, "admin");
        await Send(admin, "/api/customers", NewCustomer("250"));
        var own = await Json(await customer.GetAsync("/api/my/account?customerId=2"));
        Assert.Equal(id.ToString(), own.GetProperty("customerId").GetString());
        Assert.Equal("0", own.GetProperty("balance").GetString());
    }

    [Fact]
    public async Task ProfileChanges_AreAuditedAndStaleVersionsCannotOverwriteNewDetails()
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin"); var id = await CustomerId(factory);
        var detail = await Json(await admin.GetAsync($"/api/customers/{id}"));
        var profile = new { firstName = "Updated", lastName = "Customer", mobileNumber = "09120000003", landlineNumber = "02100000000", address = "Synthetic address", email = "test@example.test" };
        var body = new { profile, version = detail.GetProperty("version"), reason = "Synthetic profile correction" };
        Assert.Equal(HttpStatusCode.OK, (await Send(admin, $"/api/customers/{id}", body, HttpMethod.Put)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, $"/api/customers/{id}", body, HttpMethod.Put)).StatusCode);
        var updated = await Json(await admin.GetAsync($"/api/customers/{id}"));
        Assert.Equal("Updated", updated.GetProperty("profile").GetProperty("firstName").GetString());
        Assert.Equal("0", (await Json(await admin.GetAsync($"/api/customers/{id}/account"))).GetProperty("balance").GetString());
    }

    [Fact]
    public async Task Deactivation_InvalidatesExistingSessionAndReactivationPreservesAccount()
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin"); using var customer = await Login(factory, "customer"); var id = await CustomerId(factory);
        var detail = await Json(await admin.GetAsync($"/api/customers/{id}"));
        var disabled = await Json(await Send(admin, $"/api/customers/{id}/status", new { isActive = false, version = detail.GetProperty("version"), reason = "Synthetic deactivation" }, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.Unauthorized, (await customer.GetAsync("/api/my/account")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/customers/{id}/account")).StatusCode);
        var list = await Json(await admin.GetAsync("/api/customers?status=inactive")); Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Send(admin, $"/api/customers/{id}/status", new { isActive = true, version = disabled.GetProperty("version"), reason = "Synthetic reactivation" }, HttpMethod.Put)).StatusCode);
        using var newSession = await Login(factory, "customer"); Assert.Equal(HttpStatusCode.OK, (await newSession.GetAsync("/api/my/account")).StatusCode);
    }

    [Fact]
    public async Task SmsProtectedMobileChange_IsRejectedUntilSmsIsDisabled()
    {
        using var factory = await Factory(); using var scope = factory.Services.CreateScope(); var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(factory.CustomerId.ToString()))!; user.TwoFactorEnabled = true; user.TwoFactorMethod = "Sms"; user.PhoneNumberConfirmed = true; await users.UpdateAsync(user);
        using var admin = await Login(factory, "admin"); var id = await CustomerId(factory); var detail = await Json(await admin.GetAsync($"/api/customers/{id}"));
        var profile = new { firstName = "Example", lastName = "User", mobileNumber = "09120000009" };
        Assert.Equal(HttpStatusCode.Conflict, (await Send(admin, $"/api/customers/{id}", new { profile, version = detail.GetProperty("version"), reason = "Synthetic mobile update" }, HttpMethod.Put)).StatusCode);
    }

    [Fact]
    public async Task Statement_PreservesPostingOrderSnapshotsAndReversalsAcrossReloadsAndDateFilters()
    {
        using var factory = await Factory(); var id = await CustomerId(factory); var first = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var account = await db.Accounts.SingleAsync(entry => entry.CustomerId == id);
            account.Withdraw(1000, first, new DateTime(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc));
            account.Deposit(300, Guid.NewGuid(), new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc));
            account.ReverseTransaction(first, Guid.NewGuid(), new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc), "Synthetic reversal");
            await db.SaveChangesAsync();
        }
        using var customer = await Login(factory, "customer"); var all = await Json(await customer.GetAsync("/api/my/statement"));
        Assert.Equal("300", all.GetProperty("balance").GetString()); var rows = all.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(new[] { "1", "2", "3" }, rows.Select(row => row.GetProperty("sequence").GetString()));
        Assert.Equal(new[] { "-1000", "-700", "300" }, rows.Select(row => row.GetProperty("balanceAfter").GetString()));
        Assert.Equal(first.ToString(), rows[2].GetProperty("reversesTransactionId").GetString());
        var filtered = await Json(await customer.GetAsync("/api/my/statement?fromUtc=2026-12-17T00:00:00Z&untilUtc=2026-12-18T00:00:00Z"));
        Assert.Equal("300", filtered.GetProperty("balance").GetString()); Assert.Equal("300", filtered.GetProperty("totalCredits").GetString());
        Assert.Equal("2", filtered.GetProperty("entries")[0].GetProperty("sequence").GetString());
        using var reload = factory.Services.CreateScope(); var reloaded = await reload.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.Include(entry => entry.Transactions).SingleAsync(entry => entry.CustomerId == id);
        Assert.Equal(3, reloaded.Transactions.Count); Assert.Equal(300, reloaded.Balance);
    }

    [Fact]
    public async Task Statement_PaginatesWhileTotalsCoverEntireFilter_AndRejectsBadRange()
    {
        using var factory = await Factory(); var id = await CustomerId(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var account = await db.Accounts.SingleAsync(entry => entry.CustomerId == id);
            for (var index = 0; index < 55; index++) account.Deposit(10, Guid.NewGuid(), DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using var client = await Login(factory, "customer"); var page = await Json(await client.GetAsync("/api/my/statement?page=2"));
        Assert.Equal(55, page.GetProperty("totalCount").GetInt32()); Assert.Equal(5, page.GetProperty("entries").GetArrayLength()); Assert.Equal("550", page.GetProperty("totalCredits").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/my/statement?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/my/statement?fromUtc=2026-12-19T00:00:00Z&untilUtc=2026-12-18T00:00:00Z")).StatusCode);
    }

    [Fact]
    public async Task FinancialHistory_CannotBeDeletedOrOpeningBalanceOverwritten_AndUsesOptimisticConcurrency()
    {
        using var factory = await Factory(); var id = await CustomerId(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var account = await db.Accounts.SingleAsync(entry => entry.CustomerId == id);
            account.Deposit(10, Guid.NewGuid(), DateTime.UtcNow); await db.SaveChangesAsync();
            db.AccountTransactions.Remove(account.Transactions.Single()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear(); account = await db.Accounts.SingleAsync(entry => entry.CustomerId == id);
            db.Entry(account).Property(entry => entry.OpeningBalance).CurrentValue = 15; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        using var first = factory.Services.CreateScope(); using var second = factory.Services.CreateScope();
        var firstDb = first.ServiceProvider.GetRequiredService<IdentityDataContext>(); var secondDb = second.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var a = await firstDb.Accounts.Include(entry => entry.Transactions).SingleAsync(entry => entry.CustomerId == id);
        var b = await secondDb.Accounts.Include(entry => entry.Transactions).SingleAsync(entry => entry.CustomerId == id);
        a.Deposit(2, Guid.NewGuid(), DateTime.UtcNow); await firstDb.SaveChangesAsync();
        b.Deposit(3, Guid.NewGuid(), DateTime.UtcNow); await Assert.ThrowsAnyAsync<DbUpdateException>(() => secondDb.SaveChangesAsync());
        using var check = factory.Services.CreateScope();
        var saved = await check.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.Include(entry => entry.Transactions).SingleAsync(entry => entry.CustomerId == id);
        Assert.Equal(12, saved.Balance); Assert.Equal(2, saved.Transactions.Count);
    }

    [Fact]
    public async Task Directory_RespectsIndependentProfileAndFinancialPermissions()
    {
        using var factory = await Factory();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            db.PermissionOverrides.AddRange(new UserPermissionOverride { UserId = factory.OperatorId, Permission = "customers.manage", Granted = true },
                new UserPermissionOverride { UserId = factory.OperatorId, Permission = "customer-accounts.view", Granted = false });
            await db.SaveChangesAsync();
        }
        using var staff = await Login(factory, "operator"); var id = await CustomerId(factory);
        var directory = await Json(await staff.GetAsync("/api/customers"));
        Assert.False(directory.GetProperty("canViewAccounts").GetBoolean());
        Assert.Equal(JsonValueKind.Null, directory.GetProperty("items")[0].GetProperty("balance").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/customers/{id}/statement")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/customers?balanceStatus=debtor")).StatusCode);
        var detail = await Json(await staff.GetAsync($"/api/customers/{id}"));
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("openingBalanceReason").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await Send(staff, $"/api/customers/{id}", new { profile = detail.GetProperty("profile"), version = detail.GetProperty("version"), reason = "Synthetic authorized edit" }, HttpMethod.Put)).StatusCode);
    }

    [Fact]
    public async Task Directory_SearchAndBalanceFiltersAreServerSide_AndOldUserCreationAlsoProvisionsAccount()
    {
        using var factory = await Factory(); using var admin = await Login(factory, "admin");
        await Json(await Send(admin, "/api/customers", NewCustomer("-500")));
        var debtors = await Json(await admin.GetAsync("/api/customers?balanceStatus=debtor"));
        Assert.Equal(1, debtors.GetProperty("totalCount").GetInt32());
        Assert.Equal("-500", debtors.GetProperty("items")[0].GetProperty("balance").GetString());
        var search = await Json(await admin.GetAsync("/api/customers?search=09120000009")); Assert.Equal(1, search.GetProperty("totalCount").GetInt32());
        var request = new { userName = "another-customer", password = AuthenticationFactory.Password, role = "Customer", profile = new { firstName = "Another", lastName = "Customer", mobileNumber = "09120000008" } };
        await Json(await Send(admin, "/api/admin/users", request));
        using var newCustomer = await Login(factory, "another-customer");
        Assert.Equal("0", (await Json(await newCustomer.GetAsync("/api/my/account"))).GetProperty("balance").GetString());
    }

    [Fact]
    public async Task Provisioning_ResolvesGeneratedAccountIdentityInCreationEvent()
    {
        using var factory = await Factory(); using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "event-customer", FirstName = "Synthetic", LastName = "Event", PhoneNumber = "+989000000055" };
        db.Users.Add(user); await db.SaveChangesAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var provisioner = scope.ServiceProvider.GetRequiredService<TaheriShop.Infrastructure.Identity.Customers.CustomerProvisioner>();
        var customer = await provisioner.CreateAsync(user.Id, factory.AdminId);
        var account = db.Accounts.Local.Single(entry => entry.CustomerId == customer.Id);
        var created = Assert.IsType<TaheriShop.Domain.Contract.Events.AccountCreated>(Assert.Single(account.DomainEvents));
        Assert.Equal(account.Id, created.AccountId); Assert.NotEqual(0, created.AccountId);
    }

    [Fact]
    public async Task Storage_RejectsExcessPrecisionInsteadOfSilentlyRoundingFinancialValues()
    {
        using var factory = await Factory(); var id = await CustomerId(factory);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var account = await db.Accounts.SingleAsync(entry => entry.CustomerId == id);
        account.Deposit(0.000000001m, Guid.NewGuid(), DateTime.UtcNow);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        using var check = factory.Services.CreateScope(); var saved = await check.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.SingleAsync(entry => entry.CustomerId == id);
        Assert.Equal(0, saved.Balance);
    }

    [Fact]
    public async Task PersistedUtcDatesRetainUtcKindAndJsonZoneWithoutRewritingValues()
    {
        using var factory = await Factory();
        var instant = new DateTime(2026, 12, 18, 22, 0, 0, DateTimeKind.Utc);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            db.SecurityAudit.Add(new SecurityAuditEntry { ActorId = factory.AdminId, Action = "SyntheticTimestamp", Details = "{}", CreatedAtUtc = instant });
            var settings = await db.SecuritySettings.SingleAsync(); settings.TwoFactorSuspendedUntilUtc = instant;
            await db.SaveChangesAsync();
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            var audit = await db.SecurityAudit.SingleAsync(entry => entry.Action == "SyntheticTimestamp");
            Assert.Equal(DateTimeKind.Utc, audit.CreatedAtUtc.Kind); Assert.Equal(instant.Ticks, audit.CreatedAtUtc.Ticks);
        }
        using var admin = await Login(factory, "admin");
        var records = await Json(await admin.GetAsync("/api/admin/security/audit"));
        var record = records.EnumerateArray().Single(entry => entry.GetProperty("action").GetString() == "SyntheticTimestamp");
        Assert.Equal("2026-12-18T22:00:00Z", record.GetProperty("createdAtUtc").GetString());
        var state = await Json(await admin.GetAsync("/api/admin/security"));
        Assert.Equal("2026-12-18T22:00:00Z", state.GetProperty("twoFactorSuspendedUntilUtc").GetString());
    }

    private static TaheriShop.Application.Contract.Customers.CreateCustomerRequest NewCustomer(string opening) => new("new-customer", AuthenticationFactory.Password,
        new() { FirstName = "Synthetic", LastName = "Customer", MobileNumber = "09120000009" }, opening, "Synthetic opening balance");
    private static async Task<long> CustomerId(AuthenticationFactory factory)
    { using var scope = factory.Services.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Customers.Where(customer => customer.UserId == factory.CustomerId).Select(customer => customer.Id).SingleAsync(); }
    private static async Task<AuthenticationFactory> Factory() { var factory = new AuthenticationFactory(); await factory.InitializeAsync(); return factory; }
    private static async Task<HttpClient> Login(AuthenticationFactory factory, string name)
    { var client = factory.NewClient(); var response = await Send(client, "/api/auth/login", new { userName = name, password = AuthenticationFactory.Password, captcha = new { token = "synthetic-token" } }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); return client; }
    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, object body, HttpMethod? method = null)
    { var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery"); using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await client.SendAsync(request); }
    private static async Task<JsonElement> Json(HttpResponseMessage response)
    { Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}"); return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone(); }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class SuggestionsTests
{
    private static async Task<HttpClient> Login(AuthenticationFactory f, string user)
    {
        var c = f.NewClient(); var csrf = await c.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        using var r = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { userName = user, password = AuthenticationFactory.Password, captcha = new { token = "test" } }) };
        r.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); (await c.SendAsync(r)).EnsureSuccessStatusCode(); return c;
    }
    [Fact]
    public async Task Public_products_require_three_characters_limit_ten_and_never_expose_drafts()
    {
        using var f = new AuthenticationFactory(); await f.InitializeAsync();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            for (var i = 0; i < 13; i++) db.Products.Add(new Product("عطر تست " + i, "synthetic-" + i, "", "", 100, null, null, true, f.Clock.GetUtcNow().UtcDateTime));
            db.Products.Add(new Product("پیش‌نویس عطر", "draft", "", "", 100, null, null, false, f.Clock.GetUtcNow().UtcDateTime)); await db.SaveChangesAsync();
        }
        using var client = f.NewClient();
        var shortResult = await client.GetFromJsonAsync<JsonElement>("/api/suggestions/products?search=" + Uri.EscapeDataString("عط")); Assert.Equal(0, shortResult.GetArrayLength());
        var result = await client.GetFromJsonAsync<JsonElement>("/api/suggestions/products?search=" + Uri.EscapeDataString("عطر")); Assert.Equal(10, result.GetArrayLength());
        Assert.All(result.EnumerateArray(), row => Assert.StartsWith("عطر", row.GetProperty("label").GetString()));
        var contains = await client.GetFromJsonAsync<JsonElement>("/api/suggestions/products?search=" + Uri.EscapeDataString("تست")); Assert.Equal(10, contains.GetArrayLength());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/suggestions/users?search=adm")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/suggestions/customers?search=Exa")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/suggestions/products?search=" + new string('a', 201))).StatusCode);
    }
    [Fact]
    public async Task Customer_names_and_usernames_match_substrings_and_preserve_permission_boundaries()
    {
        using var f = new AuthenticationFactory(); await f.InitializeAsync();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var user = await db.Users.SingleAsync(u => u.Id == f.CustomerId);
            user.FirstName = "مهرداد"; user.LastName = "مهدوی"; await db.SaveChangesAsync();
        }
        using var admin = await Login(f, "admin"); using var customer = await Login(f, "customer"); using var op = await Login(f, "operator");
        var url = "/api/suggestions/customers?search=" + Uri.EscapeDataString("مهد");
        var result = await admin.GetFromJsonAsync<JsonElement>(url); Assert.Equal(1, result.GetArrayLength()); Assert.Equal("مهرداد مهدوی", result[0].GetProperty("label").GetString());
        Assert.False(result[0].TryGetProperty("balance", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await op.GetAsync("/api/suggestions/users?search=adm")).StatusCode);
        var byUsername = await admin.GetFromJsonAsync<JsonElement>("/api/suggestions/users?search=sto"); Assert.Contains(byUsername.EnumerateArray(), u => u.GetProperty("detail").GetString() == "customer");
        var filtered = await admin.GetFromJsonAsync<JsonElement>("/api/admin/users?search=sto"); Assert.Single(filtered.EnumerateArray()); Assert.Equal("customer", filtered[0].GetProperty("userName").GetString());
    }
}

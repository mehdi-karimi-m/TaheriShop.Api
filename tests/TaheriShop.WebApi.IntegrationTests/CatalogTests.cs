using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Catalog;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public class CatalogTests
{
    private static async Task<AuthenticationFactory> Factory() { var f = new AuthenticationFactory(); await f.InitializeAsync(); return f; }
    private static async Task<HttpClient> Login(AuthenticationFactory f, string name)
    {
        var c = f.NewClient(); await Json(await Send(c, "/api/auth/login", new { userName = name, password = AuthenticationFactory.Password, captcha = new { token = "test" } })); return c;
    }
    private static async Task<HttpResponseMessage> Send(HttpClient c, string path, object body, HttpMethod? method = null)
    {
        var token = await c.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await c.SendAsync(request);
    }
    private static async Task<JsonElement> Json(HttpResponseMessage r)
    { Assert.True(r.IsSuccessStatusCode, $"HTTP {(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}"); return (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone(); }
    private static async Task<(long productId, long customerId)> Seed(AuthenticationFactory f, bool published = true)
    {
        using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var p = new Product("Synthetic perfume", "synthetic-perfume", "A synthetic description", "synthetic", 100, 30, 40, published, DateTime.UtcNow);
        db.Products.Add(p); await db.SaveChangesAsync();
        return (p.Id, await db.Customers.Select(c => c.Id).SingleAsync());
    }
    private static object ProductRequest(string category, string slug = "synthetic-product", string cash = "100", Guid version = default)
        => new
        {
            name = "Synthetic",
            slug,
            description = "Synthetic description",
            keywords = "synthetic",
            cashPrice = cash,
            weeklyPercentage = "10",
            monthlyPercentage = "20",
            isPublished = true,
            categoryIds = new[] { category },
            images = Array.Empty<object>(),
            videoUrls = new[] { "https://example.test/video" },
            version
        };
    [Fact]
    public async Task Guest_sees_cash_only_and_cannot_access_quotes_or_customer_rates()
    {
        using var f = await Factory(); var (id, customer) = await Seed(f); using var guest = f.NewClient();
        var json = await Json(await guest.GetAsync($"/api/catalog/products/{id}"));
        Assert.Equal("100", json.GetProperty("cashPrice").GetString()); Assert.Equal(JsonValueKind.Null, json.GetProperty("administration").ValueKind);
        Assert.DoesNotContain("monthlyPercentage", json.ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/catalog/products/{id}/quote?period=2&count=3")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync($"/api/catalog/customer-pricing/{customer}")).StatusCode);
        var html = await guest.GetStringAsync($"/products/{id}/synthetic-perfume");
        Assert.Contains("application/ld+json", html); Assert.Contains("Synthetic perfume", html); Assert.DoesNotContain("monthlyPercentage", html);
        Assert.Contains("dir=\"rtl\"", html);
    }
    [Fact]
    public async Task Customer_quotes_use_own_rates_and_cannot_select_another_account()
    {
        using var f = await Factory(); var (id, customerId) = await Seed(f);
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            db.CustomerPriceOverrides.AddRange(new CustomerPriceOverride { CustomerId = customerId, WeeklyPercentage = 15, MonthlyPercentage = 20 },
                new CustomerPriceOverride { CustomerId = customerId, ProductId = id, WeeklyPercentage = 0 }); await db.SaveChangesAsync();
        }
        using var c = await Login(f, "customer");
        var monthly = await Json(await c.GetAsync($"/api/catalog/products/{id}/quote?period=2&count=3")); Assert.Equal("160", monthly.GetProperty("total").GetString());
        var weekly = await Json(await c.GetAsync($"/api/catalog/products/{id}/quote?period=1&count=4")); Assert.Equal("100", weekly.GetProperty("total").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/catalog/products/{id}/quote?period=2&count=1&customerId={customerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/catalog/customer-pricing/{customerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/catalog/products/{id}/quote?period=2&count=5")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/catalog/products/{id}/quote?period=1&count=0")).StatusCode);
    }
    [Fact]
    public async Task Missing_rate_is_unavailable_instead_of_assuming_zero()
    {
        using var f = await Factory(); var (id, _) = await Seed(f);
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); var p = await db.Products.SingleAsync();
            p.Update(p.Name, p.Slug, p.Description, p.Keywords, p.CashPrice, null, null, true, DateTime.UtcNow); await db.SaveChangesAsync();
        }
        using var c = await Login(f, "customer"); var result = await Json(await c.GetAsync($"/api/catalog/products/{id}/quote?period=2&count=1"));
        Assert.False(result.GetProperty("available").GetBoolean()); Assert.Equal(JsonValueKind.Null, result.GetProperty("total").ValueKind);
    }
    [Fact]
    public async Task Operator_creates_and_edits_products_and_multicategory_membership()
    {
        using var f = await Factory(); using var c = await Login(f, "operator");
        var category = await Json(await Send(c, "/api/catalog/categories", new { name = "Synthetic category", slug = "synthetic-category", parentId = (string?)null, version = Guid.Empty }));
        var id = category.GetProperty("id").GetString()!;
        var result = await Json(await Send(c, "/api/catalog/products", ProductRequest(id)));
        var productId = result.GetProperty("id").GetString(); var version = result.GetProperty("version").GetGuid();
        await Json(await Send(c, $"/api/catalog/products/{productId}", ProductRequest(id, cash: "200", version: version), HttpMethod.Put));
        var product = await Json(await c.GetAsync($"/api/catalog/products/{productId}?administration=true"));
        Assert.Equal("200", product.GetProperty("cashPrice").GetString()); Assert.Single(product.GetProperty("categories").EnumerateArray()); Assert.Single(product.GetProperty("videoUrls").EnumerateArray());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/api/catalog/products/{productId}", ProductRequest(id, version: version), HttpMethod.Put)).StatusCode);
        using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        Assert.Equal(2, await db.SecurityAudit.CountAsync(a => a.Action == "ProductCreated" || a.Action == "ProductUpdated"));
    }
    [Fact]
    public async Task Category_cycle_is_rejected_and_parent_filter_includes_descendants()
    {
        using var f = await Factory(); using var c = await Login(f, "admin");
        var parent = await Json(await Send(c, "/api/catalog/categories", new { name = "Parent", slug = "parent", parentId = (string?)null }));
        var child = await Json(await Send(c, "/api/catalog/categories", new { name = "Child", slug = "child", parentId = parent.GetProperty("id").GetString() }));
        await Json(await Send(c, "/api/catalog/products", ProductRequest(child.GetProperty("id").GetString()!)));
        Assert.Equal(1, (await Json(await c.GetAsync($"/api/catalog/products?categoryId={parent.GetProperty("id").GetString()}"))).GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"/api/catalog/categories/{parent.GetProperty("id").GetString()}", new { name = "Parent", slug = "parent", parentId = child.GetProperty("id").GetString(), version = parent.GetProperty("version").GetGuid() }, HttpMethod.Put)).StatusCode);
    }
    [Fact]
    public async Task Operator_changes_rates_but_only_superadmin_changes_period_limits()
    {
        using var f = await Factory(); using var op = await Login(f, "operator"); var s = await Json(await op.GetAsync("/api/catalog/pricing"));
        var version = s.GetProperty("version").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(op, "/api/catalog/pricing", new { weeklyPercentage = "10", monthlyPercentage = "60", maximumWeeks = 8, maximumMonths = 4, version }, HttpMethod.Put)).StatusCode);
        await Json(await Send(op, "/api/catalog/pricing", new { weeklyPercentage = "10", monthlyPercentage = "60", maximumWeeks = 4, maximumMonths = 4, version }, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(op, "/api/catalog/pricing", new { weeklyPercentage = "10", monthlyPercentage = "60", maximumWeeks = 4, maximumMonths = 4, version }, HttpMethod.Put)).StatusCode);
        using var admin = await Login(f, "admin"); s = await Json(await admin.GetAsync("/api/catalog/pricing"));
        await Json(await Send(admin, "/api/catalog/pricing", new { weeklyPercentage = "10", monthlyPercentage = "60", maximumWeeks = 8, maximumMonths = 6, version = s.GetProperty("version").GetGuid() }, HttpMethod.Put));
    }
    [Theory]
    [InlineData("-1")]
    [InlineData("0.000000001")]
    [InlineData("0.000000000000000000000000000001")]
    [InlineData("1e2")]
    public async Task Invalid_percentages_are_rejected_without_rounding(string percentage)
    {
        using var f = await Factory(); using var c = await Login(f, "admin"); var s = await Json(await c.GetAsync("/api/catalog/pricing"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, "/api/catalog/pricing", new { weeklyPercentage = percentage, monthlyPercentage = "0", maximumWeeks = 4, maximumMonths = 4, version = s.GetProperty("version").GetGuid() }, HttpMethod.Put)).StatusCode);
    }
    [Fact]
    public async Task Unpublished_products_stay_out_of_public_api_html_and_sitemap()
    {
        using var f = await Factory(); var (id, _) = await Seed(f, false); using var guest = f.NewClient();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/catalog/products/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/products/{id}/synthetic-perfume")).StatusCode);
        Assert.Equal(0, (await Json(await guest.GetAsync("/api/catalog/products"))).GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain("synthetic-perfume", await guest.GetStringAsync("/sitemap.xml"));
    }
    [Fact]
    public async Task Custom_permissions_are_enforced_for_customer_pricing_and_product_edits()
    {
        using var f = await Factory(); var (id, customer) = await Seed(f);
        using (var scope = f.Services.CreateScope()) { var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>(); db.PermissionOverrides.Add(new UserPermissionOverride { UserId = f.OperatorId, Permission = UserPermissions.ManagePricing, Granted = false }); await db.SaveChangesAsync(); }
        using var c = await Login(f, "operator");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/catalog/customer-pricing/{customer}")).StatusCode);
        using var user = await Login(f, "customer");
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(user, $"/api/catalog/customer-pricing/{customer}", new { productId = id, weeklyPercentage = "0", monthlyPercentage = "0", version = Guid.Empty }, HttpMethod.Put)).StatusCode);
    }
    [Fact]
    public async Task Override_creation_is_unique_versioned_and_audited()
    {
        using var f = await Factory(); var (id, customer) = await Seed(f); using var c = await Login(f, "operator");
        var created = await Json(await Send(c, $"/api/catalog/customer-pricing/{customer}", new { productId = id, weeklyPercentage = "0", monthlyPercentage = "20", version = Guid.Empty }, HttpMethod.Put));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"/api/catalog/customer-pricing/{customer}", new { productId = id, weeklyPercentage = "10", monthlyPercentage = "20", version = Guid.Empty }, HttpMethod.Put)).StatusCode);
        await Json(await Send(c, $"/api/catalog/customer-pricing/{customer}", new { productId = id, weeklyPercentage = (string?)null, monthlyPercentage = (string?)null, version = created.GetProperty("version").GetGuid() }, HttpMethod.Put));
        var rows = await Json(await c.GetAsync($"/api/catalog/customer-pricing/{customer}")); Assert.Single(rows.EnumerateArray()); Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("weeklyPercentage").ValueKind);
    }
    [Fact]
    public async Task Published_product_serves_its_uploaded_image_and_multiple_category_links()
    {
        using var f = await Factory(); using var c = await Login(f, "operator");
        var a = await Json(await Send(c, "/api/catalog/categories", new { name = "First", slug = "first" }));
        var b = await Json(await Send(c, "/api/catalog/categories", new { name = "Second", slug = "second" }));
        var token = await c.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        using var upload = new HttpRequestMessage(HttpMethod.Post, "/api/catalog/images");
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9ZbJkAAAAASUVORK5CYII=")), "file", "image.png");
        upload.Content = form; upload.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
        var image = await Json(await c.SendAsync(upload));
        var product = await Json(await Send(c, "/api/catalog/products", new
        {
            name = "Synthetic image product",
            slug = "image-product",
            description = "Synthetic",
            keywords = "test",
            cashPrice = "9007199254740993",
            weeklyPercentage = "0",
            monthlyPercentage = "0",
            isPublished = true,
            categoryIds = new[] { a.GetProperty("id").GetString(), b.GetProperty("id").GetString() },
            images = new[] { new { imageId = image.GetProperty("imageId").GetGuid(), alternativeText = "Synthetic photo" } },
            videoUrls = Array.Empty<string>(),
            version = Guid.Empty
        }));
        using var guest = f.NewClient();
        var detail = await Json(await guest.GetAsync($"/api/catalog/products/{product.GetProperty("id").GetString()}"));
        Assert.Equal(2, detail.GetProperty("categories").GetArrayLength());
        Assert.Equal("9007199254740993", detail.GetProperty("cashPrice").GetString());
        Assert.Equal("Synthetic photo", detail.GetProperty("images")[0].GetProperty("alternativeText").GetString());
        var response = await guest.GetAsync(image.GetProperty("url").GetString());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Image_upload_rejects_executable_content_and_does_not_publish_unassigned_images()
    {
        using var f = await Factory(); using var c = await Login(f, "operator");
        async Task<HttpResponseMessage> Upload(byte[] bytes)
        {
            var token = await c.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery"); using var r = new HttpRequestMessage(HttpMethod.Post, "/api/catalog/images");
            var content = new MultipartFormDataContent(); content.Add(new ByteArrayContent(bytes), "file", "../../evil.svg"); r.Content = content;
            r.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await c.SendAsync(r);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(Encoding.UTF8.GetBytes("<svg><script>alert(1)</script></svg>"))).StatusCode);
        var uploaded = await Json(await Upload(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9ZbJkAAAAASUVORK5CYII=")));
        using var guest = f.NewClient(); Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(uploaded.GetProperty("url").GetString())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(uploaded.GetProperty("url").GetString())).StatusCode);
    }
}

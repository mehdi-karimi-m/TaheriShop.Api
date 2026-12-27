using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Persistence.EF.Identity;
using TaheriShop.WebApi.Models;

namespace TaheriShop.WebApi.Controllers;

public sealed class PublicCatalogController(IdentityDataContext db, IConfiguration configuration) : Controller
{
    private string BaseUrl => (configuration["Catalog:PublicBaseUrl"] ?? "https://taherishop.com").TrimEnd('/');
    [HttpGet("/")]
    public IActionResult Home() => Redirect("/products");
    [HttpGet("products")]
    [HttpGet("categories/{slug}")]
    public async Task<IActionResult> Index(string? slug, string? search, int page = 1, CancellationToken ct = default)
    {
        if (page is < 1 or > 1000000 || search?.Length > 200) return BadRequest();
        var categories = await db.ProductCategories.AsNoTracking().OrderBy(c => c.Name).ToArrayAsync(ct);
        var category = slug is null ? null : categories.SingleOrDefault(c => c.Slug == slug);
        if (slug is not null && category is null) return NotFound();
        var query = db.Products.AsNoTracking().Where(p => p.IsPublished);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(p => p.Name.Contains(search.Trim()) || p.Keywords.Contains(search.Trim()));
        if (category is not null)
        {
            var ids = new HashSet<long> { category.Id };
            while (true)
            {
                var children = categories.Where(c => c.ParentId.HasValue && ids.Contains(c.ParentId.Value) && !ids.Contains(c.Id)).Select(c => c.Id).ToArray();
                if (children.Length == 0) break;
                ids.UnionWith(children);
            }
            query = query.Where(p => db.ProductCategoryLinks.Any(l => l.ProductId == p.Id && ids.Contains(l.CategoryId)));
        }
        var count = await query.CountAsync(ct);
        var products = await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * 24).Take(24).ToArrayAsync(ct);
        var productIds = products.Select(p => p.Id).ToArray();
        var images = await db.ProductImages.AsNoTracking().Where(i => productIds.Contains(i.ProductId)).OrderBy(i => i.Position).ToArrayAsync(ct);
        var links = await db.ProductCategoryLinks.AsNoTracking().Where(l => productIds.Contains(l.ProductId)).ToArrayAsync(ct);
        return View("~/Views/Catalog/Index.cshtml", new PublicCatalog(products, categories, links, images, [], BaseUrl, page, count, search, category));
    }
    [HttpGet("products/{id:long}/{slug}")]
    public async Task<IActionResult> Detail(long id, string slug, CancellationToken ct)
    {
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.IsPublished, ct);
        if (product is null) return NotFound();
        if (!string.Equals(product.Slug, slug, StringComparison.Ordinal)) return RedirectPermanent($"/products/{id}/{Uri.EscapeDataString(product.Slug)}");
        var categories = await db.ProductCategories.AsNoTracking().OrderBy(c => c.Name).ToArrayAsync(ct);
        var links = await db.ProductCategoryLinks.AsNoTracking().Where(l => l.ProductId == id).ToArrayAsync(ct);
        var images = await db.ProductImages.AsNoTracking().Where(i => i.ProductId == id).OrderBy(i => i.Position).ToArrayAsync(ct);
        var videos = await db.ProductVideos.AsNoTracking().Where(v => v.ProductId == id).OrderBy(v => v.Position).ToArrayAsync(ct);
        Response.Headers.CacheControl = "public, max-age=0, must-revalidate";
        return View("~/Views/Catalog/Detail.cshtml", new PublicCatalog([product], categories, links, images, videos, BaseUrl, 1, 1, null, null));
    }
    [HttpGet("sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var root = new XElement(ns + "urlset", new XElement(ns + "url", new XElement(ns + "loc", BaseUrl + "/products")));
        foreach (var path in new[] { "/about", "/contact", "/perfume-guide", "/terms" })
            root.Add(new XElement(ns + "url", new XElement(ns + "loc", BaseUrl + path)));
        foreach (var category in await db.ProductCategories.AsNoTracking().ToArrayAsync(ct))
            root.Add(new XElement(ns + "url", new XElement(ns + "loc", BaseUrl + "/categories/" + Uri.EscapeDataString(category.Slug))));
        foreach (var p in await db.Products.AsNoTracking().Where(p => p.IsPublished).ToArrayAsync(ct))
            root.Add(new XElement(ns + "url", new XElement(ns + "loc", BaseUrl + $"/products/{p.Id}/" + Uri.EscapeDataString(p.Slug)),
                new XElement(ns + "lastmod", DateTime.SpecifyKind(p.UpdatedAtUtc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ"))));
        return Content(new XDocument(root).ToString(), "application/xml", Encoding.UTF8);
    }
    [HttpGet("robots.txt")]
    public IActionResult Robots() => Content($"User-agent: *\nDisallow: /panel/\nDisallow: /api/\nSitemap: {BaseUrl}/sitemap.xml\n", "text/plain");
}

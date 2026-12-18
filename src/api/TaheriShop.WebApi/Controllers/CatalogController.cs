using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Catalog;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Domain.Catalog;
using TaheriShop.Infrastructure.Identity.Catalog;
using TaheriShop.Persistence.EF.Catalog;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Route("api/catalog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CatalogController(IdentityDataContext db, CatalogQueries queries, TimeProvider clock,
    IAuthorizationService authorization) : ControllerBase
{
    private Guid ActorId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Task<AuthorizationResult> Can(string permission) => authorization.AuthorizeAsync(User, permission);
    internal static bool ValidSlug(string? value) => value is { Length: > 0 and <= 200 } &&
        Regex.IsMatch(value, @"^[\p{L}\p{Nd}]+(?:-[\p{L}\p{Nd}]+)*$", RegexOptions.CultureInvariant);
    private static decimal? Percentage(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!Regex.IsMatch(value, @"^[0-9]{1,20}(?:\.[0-9]{1,8})?$") || !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) throw new ArgumentException();
        Product.ValidatePercentage(number);
        return number;
    }
    private void Audit(string action, object data) => db.SecurityAudit.Add(new SecurityAuditEntry
    {
        ActorId = ActorId,
        Action = action,
        Details = JsonSerializer.Serialize(data),
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime
    });
    [HttpGet("products")]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] long? categoryId, [FromQuery] int page = 1,
        [FromQuery] bool administration = false, CancellationToken ct = default)
    {
        if (page is < 1 or > 1000000 || search?.Length > 200) return BadRequest();
        if (administration && !(await Can(UserPermissions.ViewProducts)).Succeeded) return Forbid();
        var query = db.Products.AsNoTracking();
        if (!administration) query = query.Where(p => p.IsPublished);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(p => p.Name.Contains(search.Trim()) || p.Keywords.Contains(search.Trim()));
        if (categoryId.HasValue)
        {
            var all = await db.ProductCategories.AsNoTracking().Select(c => new { c.Id, c.ParentId }).ToArrayAsync(ct);
            var ids = new HashSet<long> { categoryId.Value };
            while (true)
            {
                var children = all.Where(c => c.ParentId.HasValue && ids.Contains(c.ParentId.Value) && !ids.Contains(c.Id)).Select(c => c.Id).ToArray();
                if (children.Length == 0) break;
                ids.UnionWith(children);
            }
            query = query.Where(p => db.ProductCategoryLinks.Any(l => l.ProductId == p.Id && ids.Contains(l.CategoryId)));
        }
        var totalCount = await query.CountAsync(ct);
        var products = await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * 24).Take(24).ToArrayAsync(ct);
        var items = new List<object>();
        foreach (var product in products) items.Add(await queries.DetailAsync(product, administration, ct));
        return Ok(new { page, pageSize = 24, totalCount, items });
    }
    [HttpGet("products/{id:long}")]
    public async Task<IActionResult> Get(long id, [FromQuery] bool administration = false, CancellationToken ct = default)
    {
        if (administration && !(await Can(UserPermissions.ViewProducts)).Succeeded) return Forbid();
        var p = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && (administration || p.IsPublished), ct);
        return p is null ? NotFound() : Ok(await queries.DetailAsync(p, administration, ct));
    }
    [HttpPost("products")]
    [Authorize(Policy = UserPermissions.CreateProducts)]
    public Task<IActionResult> Create(SaveProductRequest request, CancellationToken ct) => Save(null, request, ct);
    [HttpPut("products/{id:long}")]
    [Authorize(Policy = UserPermissions.EditProducts)]
    public Task<IActionResult> Update(long id, SaveProductRequest request, CancellationToken ct) => Save(id, request, ct);
    private async Task<IActionResult> Save(long? id, SaveProductRequest request, CancellationToken ct)
    {
        if (!ValidSlug(request.Slug) || request.Images.Any(i => i is null || i.AlternativeText is null) ||
            request.Images.Select(i => i.ImageId).Distinct().Count() != request.Images.Length ||
            request.VideoUrls.Any(v => v is null || v.Length > 2048 || !Uri.TryCreate(v, UriKind.Absolute, out var url) ||
                url.Scheme != "https" || !string.IsNullOrEmpty(url.UserInfo)) ||
            !Regex.IsMatch(request.CashPrice, @"^[0-9]{1,20}$") ||
            !decimal.TryParse(request.CashPrice, NumberStyles.None, CultureInfo.InvariantCulture, out var cash))
            return BadRequest(new { error = "InvalidProduct" });
        decimal? weekly; decimal? monthly;
        try { weekly = Percentage(request.WeeklyPercentage); monthly = Percentage(request.MonthlyPercentage); }
        catch (ArgumentException) { return BadRequest(new { error = "InvalidPercentage" }); }
        if (!id.HasValue && !(await Can(UserPermissions.ManagePricing)).Succeeded && (weekly.HasValue || monthly.HasValue)) return Forbid();
        var categoryIds = request.CategoryIds.Distinct().ToArray();
        if (await db.ProductCategories.CountAsync(c => categoryIds.Contains(c.Id), ct) != categoryIds.Length ||
            await db.CatalogImages.CountAsync(i => request.Images.Select(r => r.ImageId).Contains(i.Id), ct) != request.Images.Length)
            return BadRequest(new { error = "InvalidProduct" });
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var product = id.HasValue ? await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct) : null;
        if (id.HasValue && product is null) return NotFound();
        if (product is not null && (request.Version == Guid.Empty || request.Version != product.Version)) return Conflict(new { error = "CatalogChanged" });
        if (product is not null && !(await Can(UserPermissions.ManagePricing)).Succeeded &&
            (product.CashPrice != cash || product.WeeklyPercentage != weekly || product.MonthlyPercentage != monthly)) return Forbid();
        var before = product is null ? null : await queries.DetailAsync(product, true, ct);
        try
        {
            if (product is null)
            {
                product = new Product(request.Name, request.Slug, request.Description, request.Keywords, cash, weekly, monthly,
                    request.IsPublished, clock.GetUtcNow().UtcDateTime);
                db.Products.Add(product);
            }
            else product.Update(request.Name, request.Slug, request.Description, request.Keywords, cash, weekly, monthly, request.IsPublished, clock.GetUtcNow().UtcDateTime);
        }
        catch (ArgumentException) { return BadRequest(new { error = "InvalidProduct" }); }
        try
        {
            await db.SaveChangesAsync(ct);
            var links = await db.ProductCategoryLinks.Where(l => l.ProductId == product.Id).ToArrayAsync(ct);
            db.ProductCategoryLinks.RemoveRange(links.Where(l => !categoryIds.Contains(l.CategoryId)));
            db.ProductCategoryLinks.AddRange(categoryIds.Where(c => !links.Any(l => l.CategoryId == c)).Select(c => new ProductCategoryLink { ProductId = product.Id, CategoryId = c }));
            var images = await db.ProductImages.Where(i => i.ProductId == product.Id).ToArrayAsync(ct);
            db.ProductImages.RemoveRange(images.Where(i => !request.Images.Any(r => r.ImageId == i.ImageId)));
            for (var n = 0; n < request.Images.Length; n++)
            {
                var image = images.SingleOrDefault(i => i.ImageId == request.Images[n].ImageId);
                if (image is null) { image = new ProductImage { ProductId = product.Id, ImageId = request.Images[n].ImageId }; db.ProductImages.Add(image); }
                image.AlternativeText = request.Images[n].AlternativeText.Trim(); image.Position = n;
            }
            db.ProductVideos.RemoveRange(await db.ProductVideos.Where(v => v.ProductId == product.Id).ToArrayAsync(ct));
            await db.SaveChangesAsync(ct);
            db.ProductVideos.AddRange(request.VideoUrls.Select((url, n) => new ProductVideo { ProductId = product.Id, Position = n, Url = url }));
            Audit(id.HasValue ? "ProductUpdated" : "ProductCreated", new { productId = product.Id.ToString(), before, request });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return Ok(new { id = product.Id.ToString(CultureInfo.InvariantCulture), product.Version });
        }
        catch (DbUpdateException) { return Conflict(new { error = "CatalogChanged" }); }
    }
    [HttpGet("categories")]
    public async Task<IActionResult> Categories(CancellationToken ct) => Ok((await db.ProductCategories.AsNoTracking().OrderBy(c => c.Name).ToArrayAsync(ct))
        .Select(c => new { id = c.Id.ToString(), c.Name, c.Slug, parentId = c.ParentId?.ToString(), c.Version }));
    [HttpPost("categories")]
    [Authorize(Policy = UserPermissions.ManageCategories)]
    public Task<IActionResult> CreateCategory(SaveCategoryRequest r, CancellationToken ct) => SaveCategory(null, r, ct);
    [HttpPut("categories/{id:long}")]
    [Authorize(Policy = UserPermissions.ManageCategories)]
    public Task<IActionResult> UpdateCategory(long id, SaveCategoryRequest r, CancellationToken ct) => SaveCategory(id, r, ct);
    private async Task<IActionResult> SaveCategory(long? id, SaveCategoryRequest r, CancellationToken ct)
    {
        if (!ValidSlug(r.Slug)) return BadRequest(new { error = "InvalidCategory" });
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var all = await db.ProductCategories.ToArrayAsync(ct);
        var category = id.HasValue ? all.SingleOrDefault(c => c.Id == id) : null;
        if (id.HasValue && category is null) return NotFound();
        if (category is not null && (r.Version == Guid.Empty || category.Version != r.Version)) return Conflict(new { error = "CatalogChanged" });
        var parent = r.ParentId; var visited = new HashSet<long>();
        while (parent.HasValue)
        {
            if (parent == id || !visited.Add(parent.Value)) return BadRequest(new { error = "CategoryCycle" });
            var ancestor = all.SingleOrDefault(c => c.Id == parent);
            if (ancestor is null) return BadRequest(new { error = "InvalidCategory" });
            parent = ancestor.ParentId;
        }
        category ??= new ProductCategory();
        if (!id.HasValue) db.ProductCategories.Add(category);
        var before = new { category.Name, category.Slug, category.ParentId };
        category.Name = r.Name.Trim(); category.Slug = r.Slug; category.ParentId = r.ParentId; category.Version = Guid.NewGuid();
        Audit("CategorySaved", new { id, before, request = r });
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Ok(new { id = category.Id.ToString(), category.Version }); }
        catch (DbUpdateException) { return Conflict(new { error = "CatalogChanged" }); }
    }
    [HttpGet("pricing")]
    [Authorize]
    public async Task<IActionResult> Pricing(CancellationToken ct)
    {
        var s = await db.CatalogPricingSettings.AsNoTracking().SingleAsync(s => s.Id == 1, ct);
        var manage = (await Can(UserPermissions.ManagePricing)).Succeeded;
        return Ok(new
        {
            s.MaximumWeeks,
            s.MaximumMonths,
            s.Version,
            weeklyPercentage = manage && s.WeeklyPercentage.HasValue ? CatalogQueries.Money(s.WeeklyPercentage.Value) : null,
            monthlyPercentage = manage && s.MonthlyPercentage.HasValue ? CatalogQueries.Money(s.MonthlyPercentage.Value) : null
        });
    }
    [HttpPut("pricing")]
    [Authorize(Policy = UserPermissions.ManagePricing)]
    public async Task<IActionResult> SavePricing(SavePricingRequest r, CancellationToken ct)
    {
        var s = await db.CatalogPricingSettings.SingleAsync(s => s.Id == 1, ct);
        if (r.Version == Guid.Empty || s.Version != r.Version) return Conflict(new { error = "CatalogChanged" });
        if (!User.IsInRole(UserRoles.SuperAdmin) && (s.MaximumWeeks != r.MaximumWeeks || s.MaximumMonths != r.MaximumMonths)) return Forbid();
        decimal? weekly; decimal? monthly;
        try { weekly = Percentage(r.WeeklyPercentage); monthly = Percentage(r.MonthlyPercentage); }
        catch (ArgumentException) { return BadRequest(new { error = "InvalidPercentage" }); }
        var before = new { s.WeeklyPercentage, s.MonthlyPercentage, s.MaximumWeeks, s.MaximumMonths };
        s.WeeklyPercentage = weekly; s.MonthlyPercentage = monthly; s.MaximumWeeks = r.MaximumWeeks; s.MaximumMonths = r.MaximumMonths; s.Version = Guid.NewGuid();
        Audit("CatalogPricingSaved", new { before, request = r });
        try { await db.SaveChangesAsync(ct); return Ok(new { s.Version }); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "CatalogChanged" }); }
    }
    [HttpGet("pricing-customers")]
    [Authorize(Policy = UserPermissions.ManagePricing)]
    public async Task<IActionResult> PricingCustomers([FromQuery] string? search, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(search) || search.Length > 200) return BadRequest();
        var term = search.Trim();
        var phone = TaheriShop.Infrastructure.Identity.Authentication.MobileNumber.Normalize(term) ?? term;
        var rows = await (from customer in db.Customers.AsNoTracking()
                          join user in db.Users.AsNoTracking() on customer.UserId equals user.Id
                          where (user.FirstName + " " + user.LastName).Contains(term) || user.PhoneNumber!.Contains(phone)
                          orderby user.LastName, user.FirstName, customer.Id
                          select new { customer.Id, user.FirstName, user.LastName, user.PhoneNumber }).Take(50).ToArrayAsync(ct);
        return Ok(rows.Select(r => new { id = r.Id.ToString(), r.FirstName, r.LastName, mobileNumber = r.PhoneNumber }));
    }
    [HttpGet("customer-pricing/{customerId:long}")]
    [Authorize(Policy = UserPermissions.ManagePricing)]
    public async Task<IActionResult> CustomerPricing(long customerId, CancellationToken ct)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct)) return NotFound();
        return Ok((await db.CustomerPriceOverrides.AsNoTracking().Where(r => r.CustomerId == customerId).ToArrayAsync(ct)).Select(r => new
        {
            productId = r.ProductId?.ToString(),
            weeklyPercentage = r.WeeklyPercentage.HasValue ? CatalogQueries.Money(r.WeeklyPercentage.Value) : null,
            monthlyPercentage = r.MonthlyPercentage.HasValue ? CatalogQueries.Money(r.MonthlyPercentage.Value) : null,
            r.Version
        }));
    }
    [HttpPut("customer-pricing/{customerId:long}")]
    [Authorize(Policy = UserPermissions.ManagePricing)]
    public async Task<IActionResult> SaveCustomerPricing(long customerId, SaveCustomerPricingRequest r, CancellationToken ct)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct) || r.ProductId.HasValue && !await db.Products.AnyAsync(p => p.Id == r.ProductId, ct)) return NotFound();
        decimal? weekly; decimal? monthly;
        try { weekly = Percentage(r.WeeklyPercentage); monthly = Percentage(r.MonthlyPercentage); }
        catch (ArgumentException) { return BadRequest(new { error = "InvalidPercentage" }); }
        var row = await db.CustomerPriceOverrides.SingleOrDefaultAsync(o => o.CustomerId == customerId && o.ProductId == r.ProductId, ct);
        if (row is not null && (r.Version == Guid.Empty || row.Version != r.Version) || row is null && r.Version != Guid.Empty) return Conflict(new { error = "CatalogChanged" });
        row ??= new CustomerPriceOverride { CustomerId = customerId, ProductId = r.ProductId };
        if (db.Entry(row).State == EntityState.Detached) db.CustomerPriceOverrides.Add(row);
        var before = new { row.WeeklyPercentage, row.MonthlyPercentage };
        row.WeeklyPercentage = weekly; row.MonthlyPercentage = monthly; row.Version = Guid.NewGuid();
        Audit("CustomerPricingSaved", new { customerId = customerId.ToString(), before, request = r });
        try { await db.SaveChangesAsync(ct); return Ok(new { row.Version }); }
        catch (DbUpdateException) { return Conflict(new { error = "CatalogChanged" }); }
    }
    [HttpGet("products/{id:long}/quote")]
    [Authorize]
    public async Task<IActionResult> Quote(long id, [FromQuery] InstallmentPeriod period, [FromQuery] int count,
        [FromQuery] long? customerId, CancellationToken ct)
    {
        if (!Enum.IsDefined(period)) return BadRequest(new { error = "InvalidInstallmentCount" });
        if (customerId.HasValue && !(await Can(UserPermissions.ManagePricing)).Succeeded) return Forbid();
        if (customerId.HasValue && !await db.Customers.AnyAsync(c => c.Id == customerId, ct)) return NotFound();
        if (User.IsInRole(UserRoles.Customer))
        {
            var actor = ActorId;
            customerId = await db.Customers.Where(c => c.UserId == actor).Select(c => (long?)c.Id).SingleOrDefaultAsync(ct);
            if (!customerId.HasValue) return Conflict(new { error = "CustomerAccountNotProvisioned" });
        }
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.IsPublished, ct);
        if (product is null) return NotFound();
        try { return Ok(await queries.QuoteAsync(product, customerId, period, count, ct)); }
        catch (ArgumentOutOfRangeException) { return BadRequest(new { error = "InvalidInstallmentCount" }); }
        catch (OverflowException) { return BadRequest(new { error = "PriceOutOfRange" }); }
    }
}

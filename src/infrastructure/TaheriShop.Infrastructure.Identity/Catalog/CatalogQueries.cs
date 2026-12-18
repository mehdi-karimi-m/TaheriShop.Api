using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Catalog;

public sealed class CatalogQueries(IdentityDataContext db)
{
    public static string Money(decimal value) => value.ToString("0.########", CultureInfo.InvariantCulture);
    public async Task<object> DetailAsync(Product p, bool staff, CancellationToken ct)
    {
        var categories = await (from link in db.ProductCategoryLinks.AsNoTracking()
                                join category in db.ProductCategories.AsNoTracking() on link.CategoryId equals category.Id
                                where link.ProductId == p.Id
                                select new { id = category.Id.ToString(), category.Name, category.Slug }).ToArrayAsync(ct);
        var images = await db.ProductImages.AsNoTracking().Where(i => i.ProductId == p.Id).OrderBy(i => i.Position).ToArrayAsync(ct);
        var videos = await db.ProductVideos.AsNoTracking().Where(v => v.ProductId == p.Id).OrderBy(v => v.Position).Select(v => v.Url).ToArrayAsync(ct);
        return new
        {
            id = p.Id.ToString(CultureInfo.InvariantCulture),
            p.Name,
            p.Slug,
            p.Description,
            p.Keywords,
            cashPrice = Money(p.CashPrice),
            categories,
            images = images.Select(i => new { i.ImageId, i.AlternativeText, url = $"/media/products/{i.ImageId:N}" }),
            videoUrls = videos,
            administration = staff ? new
            {
                p.IsPublished,
                p.Version,
                weeklyPercentage = p.WeeklyPercentage.HasValue ? Money(p.WeeklyPercentage.Value) : null,
                monthlyPercentage = p.MonthlyPercentage.HasValue ? Money(p.MonthlyPercentage.Value) : null
            } : null
        };
    }
    public async Task<object> QuoteAsync(Product p, long? customerId, InstallmentPeriod period, int count, CancellationToken ct)
    {
        var settings = await db.CatalogPricingSettings.AsNoTracking().SingleAsync(s => s.Id == 1, ct);
        var maximum = period == InstallmentPeriod.Weekly ? settings.MaximumWeeks : settings.MaximumMonths;
        if (count < 1 || count > maximum) throw new ArgumentOutOfRangeException(nameof(count));
        var overrides = customerId.HasValue
            ? await db.CustomerPriceOverrides.AsNoTracking().Where(r => r.CustomerId == customerId && (r.ProductId == null || r.ProductId == p.Id)).ToArrayAsync(ct)
            : [];
        decimal? Rate(decimal? weekly, decimal? monthly) => period == InstallmentPeriod.Weekly ? weekly : monthly;
        var specific = overrides.SingleOrDefault(r => r.ProductId == p.Id);
        var customer = overrides.SingleOrDefault(r => r.ProductId == null);
        var percentage = EffectivePercentage.Resolve(Rate(specific?.WeeklyPercentage, specific?.MonthlyPercentage),
            Rate(customer?.WeeklyPercentage, customer?.MonthlyPercentage), Rate(p.WeeklyPercentage, p.MonthlyPercentage),
            Rate(settings.WeeklyPercentage, settings.MonthlyPercentage));
        var total = percentage.HasValue ? InstallmentPrice.Calculate(p.CashPrice, percentage.Value, period, count) : (decimal?)null;
        if (total > 99999999999999999999m) throw new OverflowException();
        return new
        {
            productId = p.Id.ToString(CultureInfo.InvariantCulture),
            cashPrice = Money(p.CashPrice),
            period = period.ToString(),
            count,
            maximum,
            available = percentage.HasValue,
            percentage = percentage.HasValue ? Money(percentage.Value) : null,
            total = total.HasValue ? Money(total.Value) : null,
            currency = "IRR"
        };
    }
}

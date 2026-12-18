using TaheriShop.Framework.Domain.Common;

namespace TaheriShop.Domain.Catalog;

public sealed class Product : AggregateRoot<long>
{
    public string Name { get; private set; } = "";
    public string Slug { get; private set; } = "";
    public string Description { get; private set; } = "";
    public string Keywords { get; private set; } = "";
    public decimal CashPrice { get; private set; }
    public decimal? WeeklyPercentage { get; private set; }
    public decimal? MonthlyPercentage { get; private set; }
    public bool IsPublished { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public Guid Version { get; private set; } = Guid.NewGuid();
    private Product() { }
    public Product(string name, string slug, string description, string keywords, decimal cashPrice,
        decimal? weeklyPercentage, decimal? monthlyPercentage, bool isPublished, DateTime now)
    {
        Update(name, slug, description, keywords, cashPrice, weeklyPercentage, monthlyPercentage, isPublished, now);
    }
    public void Update(string name, string slug, string description, string keywords, decimal cashPrice,
        decimal? weeklyPercentage, decimal? monthlyPercentage, bool isPublished, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200) throw new ArgumentException("Invalid product name.");
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 200) throw new ArgumentException("Invalid slug.");
        if (description.Length > 20000 || keywords.Length > 1000) throw new ArgumentException("Text is too long.");
        if (cashPrice < 0 || decimal.Truncate(cashPrice) != cashPrice || cashPrice > 99999999999999999999m)
            throw new ArgumentOutOfRangeException(nameof(cashPrice));
        ValidatePercentage(weeklyPercentage);
        ValidatePercentage(monthlyPercentage);
        Name = name.Trim(); Slug = slug; Description = description.Trim(); Keywords = keywords.Trim();
        CashPrice = cashPrice; WeeklyPercentage = weeklyPercentage; MonthlyPercentage = monthlyPercentage;
        IsPublished = isPublished; UpdatedAtUtc = now; Version = Guid.NewGuid();
    }
    public static void ValidatePercentage(decimal? value)
    {
        if (value is < 0 or > 99999999999999999999m || value.HasValue && decimal.Round(value.Value, 8) != value.Value)
            throw new ArgumentOutOfRangeException(nameof(value), "Percentage must be nonnegative and fit decimal(28,8) exactly.");
    }
}

namespace TaheriShop.Persistence.EF.Catalog;

public sealed class ProductCategory
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public long? ParentId { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}
public sealed class ProductCategoryLink
{
    public long ProductId { get; set; }
    public long CategoryId { get; set; }
}
public sealed class CatalogImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ContentType { get; set; } = "";
    public long Length { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class ProductImage
{
    public long ProductId { get; set; }
    public Guid ImageId { get; set; }
    public string AlternativeText { get; set; } = "";
    public int Position { get; set; }
}
public sealed class ProductVideo
{
    public long ProductId { get; set; }
    public int Position { get; set; }
    public string Url { get; set; } = "";
}
public sealed class CatalogPricingSettings
{
    public int Id { get; set; } = 1;
    public decimal? WeeklyPercentage { get; set; }
    public decimal? MonthlyPercentage { get; set; }
    public int MaximumWeeks { get; set; } = 4;
    public int MaximumMonths { get; set; } = 4;
    public Guid Version { get; set; } = Guid.NewGuid();
}
public sealed class CustomerPriceOverride
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long CustomerId { get; set; }
    public long? ProductId { get; set; }
    public decimal? WeeklyPercentage { get; set; }
    public decimal? MonthlyPercentage { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

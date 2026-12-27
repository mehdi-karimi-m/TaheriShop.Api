using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Catalog;

namespace TaheriShop.WebApi.Models;

public sealed record PublicCatalog(IReadOnlyList<Product> Products, IReadOnlyList<ProductCategory> Categories,
    IReadOnlyList<ProductCategoryLink> Links, IReadOnlyList<ProductImage> Images, IReadOnlyList<ProductVideo> Videos,
    string BaseUrl, int Page, int TotalCount, string? Search, ProductCategory? Category) : IPublicPage
{
    public string ProductUrl(Product product) => $"/products/{product.Id}/{Uri.EscapeDataString(product.Slug)}";
    public static string Money(decimal value) => string.Concat(value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("fa-IR"))
        .Select(c => c is >= '0' and <= '9' ? "۰۱۲۳۴۵۶۷۸۹"[c - '0'] : c));
}

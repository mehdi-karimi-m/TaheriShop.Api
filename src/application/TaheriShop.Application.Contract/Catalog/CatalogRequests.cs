using System.ComponentModel.DataAnnotations;

namespace TaheriShop.Application.Contract.Catalog;

public sealed record ProductImageRequest(Guid ImageId, [MaxLength(300)] string AlternativeText);
public sealed record SaveProductRequest(
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(200)] string Slug,
    [Required(AllowEmptyStrings = true), MaxLength(20000)] string Description,
    [Required(AllowEmptyStrings = true), MaxLength(1000)] string Keywords,
    [Required] string CashPrice,
    string? WeeklyPercentage, string? MonthlyPercentage, bool IsPublished,
    [Required, MinLength(1), MaxLength(100)] long[] CategoryIds,
    [Required, MaxLength(20)] ProductImageRequest[] Images,
    [Required, MaxLength(10)] string[] VideoUrls, Guid Version);
public sealed record SaveCategoryRequest(
    [Required, MaxLength(200)] string Name,
    [Required, MaxLength(200)] string Slug, long? ParentId, Guid Version);
public sealed record SavePricingRequest(string? WeeklyPercentage, string? MonthlyPercentage,
    [Range(1, int.MaxValue)] int MaximumWeeks,
    [Range(1, int.MaxValue)] int MaximumMonths, Guid Version);
public sealed record SaveCustomerPricingRequest(long? ProductId, string? WeeklyPercentage, string? MonthlyPercentage, Guid Version);

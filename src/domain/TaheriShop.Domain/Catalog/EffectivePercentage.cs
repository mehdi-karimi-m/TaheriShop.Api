namespace TaheriShop.Domain.Catalog;

public static class EffectivePercentage
{
    // Zero is an explicit interest-free override; only null inherits the next level.
    public static decimal? Resolve(decimal? customerProduct, decimal? customer, decimal? product, decimal? general)
        => customerProduct ?? customer ?? product ?? general;
}

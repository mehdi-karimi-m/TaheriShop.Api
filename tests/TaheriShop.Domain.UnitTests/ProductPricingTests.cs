using TaheriShop.Domain.Catalog;

namespace TaheriShop.Domain.UnitTests;

public class ProductPricingTests
{
    [Theory]
    [InlineData(10, 20, 40, 60, 10)]
    [InlineData(null, 20, 40, 60, 20)]
    [InlineData(null, null, 40, 60, 40)]
    [InlineData(null, null, null, 60, 60)]
    [InlineData(0, 20, 40, 60, 0)]
    [InlineData(null, 0, 40, 60, 0)]
    [InlineData(null, null, null, null, null)]
    public void Percentage_precedence_preserves_explicit_zero(int? specific, int? customer, int? product, int? general, int? expected)
        => Assert.Equal((decimal?)expected, EffectivePercentage.Resolve(specific, customer, product, general));

    [Theory]
    [InlineData(-1)]
    [InlineData(1.5)]
    public void Product_rejects_non_whole_or_negative_rial_prices(decimal cash)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Product("Example", "example", "", "", cash, null, null, false, DateTime.UtcNow));

    [Fact]
    public void Product_edit_rotates_concurrency_version()
    {
        var p = new Product("Example", "example", "", "", 100, null, null, false, DateTime.UtcNow);
        var previous = p.Version;
        p.Update("Changed", "example", "", "", 100, 0, 20, true, DateTime.UtcNow);
        Assert.NotEqual(previous, p.Version);
        Assert.Equal(0, p.WeeklyPercentage);
        Assert.Equal(20, p.MonthlyPercentage);
    }
}

using TaheriShop.Domain.Catalog;

namespace TaheriShop.Domain.UnitTests;

public class InstallmentPriceTests
{
    [Theory]
    [InlineData(1, 160)]
    [InlineData(3, 280)]
    [InlineData(4, 340)]
    public void Monthly_rate_is_simple_and_applied_for_each_month(int count, decimal expected)
        => Assert.Equal(expected, InstallmentPrice.Calculate(100, 60, InstallmentPeriod.Monthly, count));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void Weekly_rate_is_applied_once_regardless_of_week_count(int count)
        => Assert.Equal(160, InstallmentPrice.Calculate(100, 60, InstallmentPeriod.Weekly, count));

    [Theory]
    [InlineData("0.49", "100")]
    [InlineData("0.5", "101")]
    [InlineData("0.51", "101")]
    [InlineData("0", "100")]
    public void Final_total_is_rounded_to_the_nearest_rial_with_halves_upward(string rate, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            InstallmentPrice.Calculate(100, decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture), InstallmentPeriod.Weekly, 4));

    [Fact]
    public void Large_cash_price_preserves_fractional_precision_until_final_rounding()
        => Assert.Equal(99999999999999999999m,
            InstallmentPrice.Calculate(99999999999999999999m, 0.0000000000000000005m, InstallmentPeriod.Weekly, 1));

    [Theory]
    [InlineData(-1, 10, 1, 1)]
    [InlineData(1.5, 10, 1, 1)]
    [InlineData(100, -1, 1, 1)]
    [InlineData(100, 10, 1, 0)]
    [InlineData(100, 10, 0, 1)]
    public void Invalid_inputs_are_rejected(decimal cash, decimal rate, int period, int count)
        => Assert.Throws<ArgumentOutOfRangeException>(() => InstallmentPrice.Calculate(cash, rate, (InstallmentPeriod)period, count));
}

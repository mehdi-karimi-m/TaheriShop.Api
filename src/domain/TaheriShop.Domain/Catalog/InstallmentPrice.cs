using System.Numerics;

namespace TaheriShop.Domain.Catalog;

public static class InstallmentPrice
{
    // The caller supplies the effective rate after resolving customer/product/global settings.
    // Count limits belong to the configurable installment policy, not this arithmetic operation.
    public static decimal Calculate(decimal cashPrice, decimal percentage, InstallmentPeriod period, int count)
    {
        if (cashPrice < 0 || decimal.Truncate(cashPrice) != cashPrice)
            throw new ArgumentOutOfRangeException(nameof(cashPrice), "Cash price must be a nonnegative whole rial amount.");
        if (percentage < 0) throw new ArgumentOutOfRangeException(nameof(percentage));
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        if (!Enum.IsDefined(period)) throw new ArgumentOutOfRangeException(nameof(period));

        // Decimal multiplication can lose fractional precision at large rial amounts.
        // Use the exact decimal fraction and round only the final total, half upward.
        var bits = decimal.GetBits(percentage);
        var numerator = (BigInteger)(uint)bits[0] |
            ((BigInteger)(uint)bits[1] << 32) | ((BigInteger)(uint)bits[2] << 64);
        var denominator = BigInteger.Pow(10, (bits[3] >> 16) & 0xff) * 100;
        var multiplier = period == InstallmentPeriod.Monthly ? count : 1;
        var totalNumerator = new BigInteger(cashPrice) * (denominator + numerator * multiplier);
        var total = BigInteger.DivRem(totalNumerator, denominator, out var remainder);
        if (remainder * 2 >= denominator) total++;
        return checked((decimal)total);
    }
}

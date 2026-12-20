using System.Numerics;

namespace TaheriShop.Domain.Finance;

/// <summary>Allocates the accepted invoice discount once, then values cumulative returned quantities.</summary>
public static class ReturnValuation
{
    public static decimal[] NetLineTotals(IReadOnlyList<decimal> grossTotals, decimal discount)
    {
        FinancialDocument.RequireWholeRials(discount);
        if (discount < 0 || grossTotals.Count == 0) throw new ArgumentOutOfRangeException(nameof(discount));
        BigInteger subtotal = 0;
        foreach (var total in grossTotals)
        {
            FinancialDocument.RequireWholeRials(total);
            if (total < 0) throw new ArgumentOutOfRangeException(nameof(grossTotals));
            subtotal += new BigInteger(total);
        }
        if (new BigInteger(discount) > subtotal) throw new ArgumentOutOfRangeException(nameof(discount));
        var result = new decimal[grossTotals.Count];
        BigInteger cumulative = 0, priorDiscount = 0;
        for (var i = 0; i < result.Length; i++)
        {
            cumulative += new BigInteger(grossTotals[i]);
            var cumulativeDiscount = subtotal == 0 ? BigInteger.Zero : Round(cumulative * new BigInteger(discount), subtotal);
            result[i] = checked(grossTotals[i] - (decimal)(cumulativeDiscount - priorDiscount));
            priorDiscount = cumulativeDiscount;
        }
        return result;
    }

    public static decimal Increment(decimal netLineTotal, int soldQuantity, int previouslyReturned, int quantity)
    {
        FinancialDocument.RequireWholeRials(netLineTotal);
        if (netLineTotal < 0 || soldQuantity < 1 || previouslyReturned < 0 || quantity < 1 ||
            previouslyReturned > soldQuantity || quantity > soldQuantity - previouslyReturned)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        var total = new BigInteger(netLineTotal);
        return checked((decimal)(Round(total * (previouslyReturned + quantity), soldQuantity) - Round(total * previouslyReturned, soldQuantity)));
    }

    private static BigInteger Round(BigInteger numerator, BigInteger denominator)
    {
        var whole = BigInteger.DivRem(numerator, denominator, out var remainder);
        return remainder * 2 >= denominator ? whole + 1 : whole;
    }
}

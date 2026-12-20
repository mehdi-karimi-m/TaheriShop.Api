using System.Globalization;
using TaheriShop.Domain.Catalog;
using TaheriShop.Domain.Finance;
using TaheriShop.Domain.Installments;

namespace TaheriShop.Domain.UnitTests;

public sealed class ReturnsAndInstallmentsTests
{
    [Fact]
    public void Discount_and_partial_returns_preserve_the_exact_invoice_total()
    {
        var net = ReturnValuation.NetLineTotals(new decimal[] { 100, 100, 100 }, 100);
        Assert.Equal(200, net.Sum());
        foreach (var line in net)
        {
            var pieces = Enumerable.Range(0, 3).Select(prior => ReturnValuation.Increment(line, 3, prior, 1));
            Assert.Equal(line, pieces.Sum());
        }
        Assert.Equal(ReturnValuation.Increment(net[0], 3, 0, 2),
            ReturnValuation.Increment(net[0], 3, 0, 1) + ReturnValuation.Increment(net[0], 3, 1, 1));
    }

    [Fact]
    public void Large_rial_values_are_exact_and_over_return_is_rejected()
    {
        const decimal total = 99999999999999999999m;
        Assert.Equal(total - 1, ReturnValuation.NetLineTotals(new[] { total }, 1)[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => ReturnValuation.Increment(100, 3, 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ReturnValuation.NetLineTotals(new decimal[] { 100 }, 101));
    }

    [Fact]
    public void Monthly_schedule_clamps_short_month_then_restores_original_day()
    {
        var rows = InstallmentSchedule.Generate(100, InstallmentPeriod.Monthly, 3, 4, 1405, 6, 31);
        var calendar = new PersianCalendar(); var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        Assert.Equal(new[] { 31, 30, 30 }, rows.Select(r => calendar.GetDayOfMonth(TimeZoneInfo.ConvertTimeFromUtc(r.DueAtUtc, zone))));
        Assert.Equal(new decimal[] { 33, 33, 34 }, rows.Select(r => r.Amount));
        Assert.All(rows, r => Assert.Equal(DateTimeKind.Utc, r.DueAtUtc.Kind));
    }

    [Fact]
    public void Weekly_schedule_uses_seven_local_days_and_adds_no_charge()
    {
        var rows = InstallmentSchedule.Generate(100, InstallmentPeriod.Weekly, 4, 4, 1405, 12, 25);
        Assert.Equal(100, rows.Sum(r => r.Amount));
        Assert.Equal(TimeSpan.FromDays(7), rows[1].DueAtUtc - rows[0].DueAtUtc);
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallmentSchedule.Generate(100, InstallmentPeriod.Weekly, 5, 4, 1405, 1, 1));
    }

    [Fact]
    public void Monthly_schedule_restores_day_after_nonleap_Esfand_and_large_counts_fail_before_allocation()
    {
        var rows = InstallmentSchedule.Generate(100, InstallmentPeriod.Monthly, 3, 4, 1405, 11, 30);
        var calendar = new PersianCalendar(); var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        Assert.Equal(new[] { 30, 29, 30 }, rows.Select(r => calendar.GetDayOfMonth(TimeZoneInfo.ConvertTimeFromUtc(r.DueAtUtc, zone))));
        Assert.Throws<OverflowException>(() => InstallmentSchedule.Generate(100, InstallmentPeriod.Weekly, int.MaxValue, int.MaxValue, 1405, 1, 1));
    }
}

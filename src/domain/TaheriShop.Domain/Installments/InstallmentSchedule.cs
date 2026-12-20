using System.Globalization;
using TaheriShop.Domain.Catalog;
using TaheriShop.Domain.Finance;

namespace TaheriShop.Domain.Installments;

public sealed record ScheduledInstallment(int Number, DateTime DueAtUtc, decimal Amount);

public static class InstallmentSchedule
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

    // This schedules an existing principal; it never calculates another price increase or posts debt.
    public static ScheduledInstallment[] Generate(decimal principal, InstallmentPeriod period, int count,
        int maximumCount, int firstYear, int firstMonth, int firstDay)
    {
        FinancialDocument.RequireWholeRials(principal);
        if (principal <= 0 || count < 1 || count > maximumCount || !Enum.IsDefined(period))
            throw new ArgumentOutOfRangeException(nameof(count));
        var calendar = new PersianCalendar();
        var first = calendar.ToDateTime(firstYear, firstMonth, firstDay, 0, 0, 0, 0);
        // Validate the last date before allocating the array, including untrusted large counts.
        if (period == InstallmentPeriod.Weekly) _ = first.AddDays(checked((count - 1) * 7));
        else _ = calendar.AddMonths(first, count - 1);
        var ordinary = decimal.Floor(principal / count);
        var result = new ScheduledInstallment[count];
        for (var i = 0; i < count; i++)
        {
            DateTime local;
            if (period == InstallmentPeriod.Weekly) local = first.AddDays(checked(i * 7));
            else
            {
                // Always anchor to the original day, including after a shorter month.
                var monthStart = calendar.AddMonths(calendar.ToDateTime(firstYear, firstMonth, 1, 0, 0, 0, 0), i);
                var year = calendar.GetYear(monthStart); var month = calendar.GetMonth(monthStart);
                local = calendar.ToDateTime(year, month, Math.Min(firstDay, calendar.GetDaysInMonth(year, month)), 0, 0, 0, 0);
            }
            // Some historical Iranian dates skipped midnight when daylight saving started.
            while (Tehran.IsInvalidTime(local)) local = local.AddMinutes(1);
            var due = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Tehran);
            result[i] = new(i + 1, due, i == count - 1 ? principal - ordinary * (count - 1) : ordinary);
        }
        return result;
    }
}

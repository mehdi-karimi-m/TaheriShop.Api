using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TaheriShop.Persistence.EF.Identity;

// SQL datetime2 stores Gregorian UTC coordinates but does not retain DateTime.Kind.
// Restore the kind when materializing so JSON always includes Z, never device-local time.
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

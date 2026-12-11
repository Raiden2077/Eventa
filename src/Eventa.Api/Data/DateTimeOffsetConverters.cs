using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Eventa.Api.Data;

public sealed class DateTimeOffsetToDateTimeConverter : ValueConverter<DateTimeOffset, DateTime>
{
    public DateTimeOffsetToDateTimeConverter()
        : base(
            value => value.UtcDateTime,
            value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))
    {
    }
}

public sealed class NullableDateTimeOffsetToDateTimeConverter : ValueConverter<DateTimeOffset?, DateTime?>
{
    public NullableDateTimeOffsetToDateTimeConverter()
        : base(
            value => value.HasValue ? value.Value.UtcDateTime : null,
            value => value.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc))
                : null)
    {
    }
}

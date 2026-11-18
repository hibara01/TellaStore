namespace TellaStore.Helpers;

public static class CairoTime
{
    public static TimeZoneInfo Zone { get; } = ResolveZone();

    private static TimeZoneInfo ResolveZone()
    {
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Utc;
    }

    public static DateTime AsUtc(this DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    public static DateTime ToCairo(this DateTime value) =>
        TimeZoneInfo.ConvertTimeFromUtc(value.AsUtc(), Zone);

    public static DateTime? ToCairo(this DateTime? value) =>
        value.HasValue ? value.Value.ToCairo() : null;
}

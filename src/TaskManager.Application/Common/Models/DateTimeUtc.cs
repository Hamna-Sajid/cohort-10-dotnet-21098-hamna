namespace TaskManager.Application.Common.Models;

internal static class DateTimeUtc
{
    /// <summary>
    /// Normalizes incoming timestamps to UTC. Values without an offset (Kind = Unspecified)
    /// are taken to already be UTC rather than server-local time.
    /// </summary>
    public static DateTime? Normalize(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc),
    };
}

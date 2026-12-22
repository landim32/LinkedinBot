namespace LinkedinBot.Domain.Saas.Extensions;

public static class DateTimeExtensions
{
    private const long TICKS_PER_MICROSECOND = TimeSpan.TicksPerMillisecond / 1000;

    /// <summary>
    /// Drops the sub-microsecond ticks so the value matches what Postgres stores (<c>timestamp</c> has microsecond
    /// precision): a value returned straight from memory is then equal to the same value read back from the database.
    /// </summary>
    public static DateTime TruncateToMicroseconds(this DateTime value) =>
        new(value.Ticks - (value.Ticks % TICKS_PER_MICROSECOND), value.Kind);
}

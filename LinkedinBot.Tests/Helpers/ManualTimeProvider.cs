namespace LinkedinBot.Tests.Helpers;

/// <summary>A clock moved by hand (no extra package).</summary>
public class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}

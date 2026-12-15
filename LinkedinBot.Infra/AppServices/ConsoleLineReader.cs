namespace LinkedinBot.Infra.AppServices;

/// <summary>
/// Reads lines from stdin without blocking the caller. Console.ReadLine cannot be cancelled, so a read that
/// timed out stays pending and is reused by the next call instead of starting a second reader.
/// </summary>
internal static class ConsoleLineReader
{
    private static readonly object Gate = new();
    private static Task<string?>? _pending;

    /// <summary>True once stdin reported end of input (not attached / closed).</summary>
    public static bool InputClosed { get; private set; }

    /// <summary>Returns the next line, or null on timeout or when stdin is closed (see <see cref="InputClosed"/>).</summary>
    public static async Task<string?> ReadLineAsync(TimeSpan timeout)
    {
        if (InputClosed || timeout <= TimeSpan.Zero)
            return null;

        Task<string?> read;
        lock (Gate)
        {
            _pending ??= Task.Run(Console.ReadLine);
            read = _pending;
        }

        if (await Task.WhenAny(read, Task.Delay(timeout)) != read)
            return null;

        lock (Gate)
            _pending = null;

        var line = await read;
        if (line is null)
            InputClosed = true;
        return line;
    }
}

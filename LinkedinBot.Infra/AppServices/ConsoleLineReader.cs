namespace LinkedinBot.Infra.AppServices;

/// <summary>
/// Talks to the person at the terminal: reads lines from stdin without blocking the caller and writes the
/// questions and answers. Console.ReadLine cannot be cancelled, so a read that
/// timed out stays pending and is reused by the next call instead of starting a second reader.
/// The output is deliberately not logged through Serilog: these are prompts, not log events.
/// </summary>
internal static class ConsoleLineReader
{
    private static readonly object Gate = new();
    private static Task<string?>? _pending;

    /// <summary>True once stdin reported end of input (not attached / closed).</summary>
    public static bool InputClosed { get; private set; }

    /// <summary>Writes a question, leaving the cursor on the same line.</summary>
    public static void Prompt(string text) => Console.Write(text);

    /// <summary>Writes a message on its own line.</summary>
    public static void Tell(string text) => Console.WriteLine(text);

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

using System.Text;

namespace Wisko.Engine.Platform;

/// <summary>
/// Mirrors the console into a log file, for the editor's log and every exported game's log: everything written to
/// Console.Out and Console.Error also goes to the file, still reaching the console as before. One session writes at
/// most <see cref="MaxChars"/> characters into the file; past that it writes one notice and stops growing.
/// </summary>
public static class ConsoleLogFile
{
    public const long MaxChars = 8L * 1024 * 1024;

    /// <summary>
    /// Sends the console's output and errors to <paramref name="stream"/> as well (UTF-8, flushed after every write), then
    /// writes the session's first line, "[Log]" and the local time.
    /// </summary>
    public static void Mirror(Stream stream)
    {
        var file = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        var (output, error) = Writers(Console.Out, Console.Error, file, MaxChars);
        Console.SetOut(output);
        Console.SetError(error);
        Console.WriteLine($"[Log] {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    }

    /// <summary>
    /// The writers that replace the console's: each writes to its console writer and to <paramref name="file"/>. They
    /// share one lock, because they share the file: output and errors written at the same time from two threads (a game
    /// thread's log line and a crash report) must not interleave inside the file writer.
    /// </summary>
    internal static (TextWriter Output, TextWriter Error) Writers(TextWriter output, TextWriter error, TextWriter file, long maxChars)
    {
        var capped = new CappedWriter(file, maxChars);
        var gate = new object();
        return (new TeeWriter(output, capped, gate), new TeeWriter(error, capped, gate));
    }

    private sealed class TeeWriter(TextWriter console, TextWriter file, object gate) : TextWriter
    {
        public override Encoding Encoding => console.Encoding;

        public override void Write(char value)
        {
            lock (gate)
            {
                console.Write(value);
                file.Write(value);
            }
        }

        public override void Write(string? value)
        {
            lock (gate)
            {
                console.Write(value);
                file.Write(value);
            }
        }

        public override void WriteLine(string? value)
        {
            lock (gate)
            {
                console.WriteLine(value);
                file.WriteLine(value);
            }
        }

        public override void Flush()
        {
            lock (gate)
            {
                console.Flush();
                file.Flush();
            }
        }
    }

    private sealed class CappedWriter(TextWriter inner, long limit) : TextWriter
    {
        private long _written;
        private bool _stopped;

        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value) => Write(value.ToString());

        public override void Write(string? value)
        {
            if (_stopped || value is null)
            {
                return;
            }

            _written += value.Length;
            if (_written > limit)
            {
                _stopped = true;
                inner.WriteLine();
                inner.WriteLine("[Log] Size limit reached; nothing more is written to this log.");
                return;
            }

            inner.Write(value);
        }

        public override void WriteLine(string? value) => Write((value ?? string.Empty) + Environment.NewLine);

        public override void Flush() => inner.Flush();
    }
}

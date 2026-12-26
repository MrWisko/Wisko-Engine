using System.Text;
using System.Text.RegularExpressions;
using Wisko.Engine.Platform;

namespace Wisko.Tests.Checks;

/// <summary>
/// The console log mirror the editor's log and every exported game's log use (<see cref="ConsoleLogFile"/>): both
/// console streams reach the file, the file stops at its size limit, and lines written at the same time from several
/// threads (game threads to the output, a crash report to the errors) all arrive whole.
/// </summary>
internal static class ConsoleLogChecks
{
    public static void Run(TestReport report, string work)
    {
        var nl = Environment.NewLine;
        var consoleOut = new StringWriter();
        var consoleError = new StringWriter();
        var file = new StringWriter();
        var (output, error) = ConsoleLogFile.Writers(consoleOut, consoleError, file, 1000);
        output.WriteLine("to output");
        error.WriteLine("to error");
        report.Check("Log mirror: output and errors reach their own console writer and the one log file",
            consoleOut.ToString() == "to output" + nl && consoleError.ToString() == "to error" + nl
            && file.ToString() == "to output" + nl + "to error" + nl,
            file.ToString().Replace(nl, " | ", StringComparison.Ordinal));

        var cappedConsole = new StringWriter();
        var cappedFile = new StringWriter();
        var (cappedOutput, _) = ConsoleLogFile.Writers(cappedConsole, TextWriter.Null, cappedFile, 100);
        for (var i = 0; i < 10; i++)
        {
            cappedOutput.WriteLine($"line {i:D2} ..........");
        }

        var fileLines = cappedFile.ToString().Split(nl, StringSplitOptions.RemoveEmptyEntries);
        report.Check("Log mirror: at its size limit the file gets one notice and nothing more; the console still gets every line",
            fileLines.Length < 10 && fileLines[^1].StartsWith("[Log] Size limit reached", StringComparison.Ordinal)
            && fileLines.Count(l => l.StartsWith("[Log]", StringComparison.Ordinal)) == 1
            && cappedConsole.ToString().Split(nl, StringSplitOptions.RemoveEmptyEntries).Length == 10,
            $"{fileLines.Length} file lines, last: {fileLines.LastOrDefault()}");

        // The real wiring: one file stream, written through the output and the error writer by two threads at once.
        Directory.CreateDirectory(work);
        var path = Path.Combine(work, "concurrent.log");
        const int linesEach = 20_000;
        Exception? thrown = null;
        using (var stream = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true })
        {
            var (threadOutput, threadError) = ConsoleLogFile.Writers(TextWriter.Null, TextWriter.Null, stream, ConsoleLogFile.MaxChars);
            void Write(TextWriter writer, string stream)
            {
                try
                {
                    for (var i = 0; i < linesEach; i++)
                    {
                        writer.WriteLine($"{stream} line {i:D5} ................................");
                    }
                }
                catch (Exception ex)
                {
                    thrown ??= ex;
                }
            }

            var first = new Thread(() => Write(threadOutput, "out"));
            var second = new Thread(() => Write(threadError, "err"));
            first.Start();
            second.Start();
            first.Join();
            second.Join();
        }

        var lines = File.ReadAllLines(path);
        var whole = lines.Count(l => Regex.IsMatch(l, @"^(out|err) line \d{5} \.{32}$"));
        report.Check("Log mirror: output and errors written at the same time from two threads arrive as whole lines, none lost",
            thrown is null && lines.Length == 2 * linesEach && whole == 2 * linesEach,
            $"{lines.Length} lines, {whole} whole (expected {2 * linesEach}){(thrown is null ? string.Empty : "; " + thrown.GetType().Name + ": " + thrown.Message)}");
    }
}

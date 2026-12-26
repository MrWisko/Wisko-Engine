using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Wisko.Tests;

/// <summary>
/// The conditions a benchmark ran under, for the result file's header: machine, OS, GPU, display sizes, power source,
/// low-power mode and thermal state. Two runs of the same build on the same Mac differed by about 2.5x when these were
/// not recorded (2026-11-11 vs 2026-11-20), so every result states them. Anything that cannot be read says "unknown";
/// reading never throws.
/// </summary>
internal static class BenchmarkConditions
{
    public static string Describe(string gpu, int windowWidth, int windowHeight, int framebufferWidth, int framebufferHeight)
    {
        var inv = CultureInfo.InvariantCulture;
        var scale = windowWidth > 0 ? framebufferWidth / (double)windowWidth : 1.0;
        return string.Create(inv,
            $"# conditions: cpu {Cpu()} | os {RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture} | gpu {gpu} | "
            + $"window {windowWidth}x{windowHeight} pt, framebuffer {framebufferWidth}x{framebufferHeight} px (scale {scale:0.##}) | "
            + $"power {Power()} | low power mode {LowPowerMode()} | thermal {Thermal()}");
    }

    private static string Cpu()
    {
        if (OperatingSystem.IsMacOS())
        {
            return Run("/usr/sbin/sysctl", "-n machdep.cpu.brand_string") ?? "unknown";
        }

        return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? RuntimeInformation.ProcessArchitecture.ToString();
    }

    private static string Power()
    {
        if (OperatingSystem.IsMacOS())
        {
            // First line: "Now drawing from 'AC Power'" or "'Battery Power'".
            var text = Run("/usr/bin/pmset", "-g batt");
            var start = text?.IndexOf('\'') ?? -1;
            var end = start >= 0 ? text!.IndexOf('\'', start + 1) : -1;
            return end > start ? text![(start + 1)..end] : "unknown";
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (GetSystemPowerStatus(out var status))
                {
                    var line = status.ACLineStatus switch { 0 => "battery", 1 => "AC", _ => "unknown" };
                    return status.SystemStatusFlag == 1 ? line + ", battery saver on" : line;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
            }
        }

        return "unknown";
    }

    private static string LowPowerMode()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return "n/a";
        }

        // "lowpowermode 0|1" on older macOS; "powermode 0|1|2" (automatic, low power, high power) on newer laptops.
        foreach (var raw in Run("/usr/bin/pmset", "-g")?.Split('\n') ?? [])
        {
            var parts = raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0] == "lowpowermode")
            {
                return parts[1] == "1" ? "on" : "off";
            }

            if (parts.Length >= 2 && parts[0] == "powermode")
            {
                return parts[1] switch { "0" => "off (automatic)", "1" => "on", "2" => "off (high power)", _ => "powermode " + parts[1] };
            }
        }

        return "unknown";
    }

    private static string Thermal()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return "unknown";
        }

        // "No thermal warning level has been recorded" when unthrottled; otherwise the warning level and speed limits.
        var text = Run("/usr/bin/pmset", "-g therm");
        if (text is null)
        {
            return "unknown";
        }

        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count > 0 && lines.All(l => l.StartsWith("Note: No ", StringComparison.Ordinal)))
        {
            return "no thermal or performance warning recorded";
        }

        var levels = lines.Where(l => !l.StartsWith("Note:", StringComparison.Ordinal)).ToList();
        return levels.Count == 0 ? "unknown" : string.Join("; ", levels);
    }

    private static string? Run(string file, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            return process.WaitForExit(5000) && process.ExitCode == 0 ? output.Trim() : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}

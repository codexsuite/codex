using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Codex.TestSupport.Hosting;

// pg_dump and pg_restore for tests: the one on PATH when it is version 18 or newer, else the wrapper in pg-tools, which
// runs it from the postgres:18 image. The wrapper sees only /tmp, so the files it reads or writes must be under it.
public static class PgTools
{
    private const int NeededVersion = 18;

    public static string PgDump { get; } = Find("pg_dump");

    public static string PgRestore { get; } = Find("pg_restore");

    private static string Find(string tool) =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, tool))
            .Where(File.Exists)
            .Take(1)
            .FirstOrDefault(IsNewEnough)
        ?? Path.Combine(RepoPaths.Root, "src", "Codex.TestSupport", "pg-tools", tool);

    // "pg_dump (PostgreSQL) 18.1 (...)"
    private static bool IsNewEnough(string path)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path, "--version") { RedirectStandardOutput = true })!;
            var words = process.StandardOutput.ReadToEnd().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            process.WaitForExit();
            return words.Length > 2
                && int.TryParse(words[2].Split('.')[0], CultureInfo.InvariantCulture, out var major)
                && major >= NeededVersion;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}

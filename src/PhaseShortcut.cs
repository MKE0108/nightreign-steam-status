using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

internal static class PhaseShortcut
{
    internal static bool IsCurrent(string marker, string phaseName, DateTime now)
    {
        try
        {
            var age = now - File.GetLastWriteTimeUtc(marker);
            return age >= TimeSpan.FromSeconds(-1) && age < TimeSpan.FromSeconds(15) &&
                File.ReadAllText(marker).Trim().Equals(phaseName, StringComparison.Ordinal);
        }
        catch (IOException) { return false; }
    }
    private static void Main()
    {
        string executable = typeof(PhaseShortcut).Assembly.Location;
        string directory = Path.GetDirectoryName(executable);
        string marker = Path.Combine(directory, "active-phase.txt");
        string phaseName = Path.GetFileNameWithoutExtension(executable);
        int emptyChecks = 0;
        while (emptyChecks < 6)
        {
            Process[] games = Process.GetProcessesByName("nightreign");
            bool gameOpen = games.Length != 0;
            foreach (Process game in games) game.Dispose();
            if (!gameOpen) return;

            if (IsCurrent(marker, phaseName, DateTime.UtcNow)) emptyChecks = 0;
            else ++emptyChecks;

            Thread.Sleep(500);
        }
    }
}

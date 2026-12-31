using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

internal static class PhaseShortcut
{
    internal const string MutexName = @"Local\NightreignSteamStatusPhaseShortcut";

    internal static string ReadPhase(string marker, DateTime now)
    {
        try
        {
            var age = now - File.GetLastWriteTimeUtc(marker);
            if (age < TimeSpan.FromSeconds(-1) || age >= TimeSpan.FromSeconds(15)) return null;
            return File.ReadAllText(marker).Trim();
        }
        catch (IOException) { return null; }
    }
    private static void Main()
    {
        bool created;
        using (var gate = new Mutex(false, MutexName, out created))
        {
            if (created) TrackPhase();
        }
    }

    private static void TrackPhase()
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

            string phase = ReadPhase(marker, DateTime.UtcNow);
            if (phase != null && !phase.Equals(phaseName, StringComparison.Ordinal)) return;
            if (phase == null) ++emptyChecks;
            else emptyChecks = 0;

            Thread.Sleep(500);
        }
    }
}

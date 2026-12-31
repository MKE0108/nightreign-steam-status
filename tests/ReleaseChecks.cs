using System;
using System.Drawing;
using System.IO;
using System.Linq;

internal static class ReleaseChecks
{
    [STAThread]
    private static void Main(string[] args)
    {
        CheckShortcutLifecycle();
        CheckTracker();

        if (args.Length > 0 && File.Exists(args[0])) CheckActualShortcutFile(args[0]);
        if (args.Length > 1 && Directory.Exists(args[1])) CheckActualBanners(args[1]);
        Console.WriteLine("Release checks passed.");
    }

    private static void CheckShortcutLifecycle()
    {
        var tree = new ValveNode();
        var menu = new ValveNode();
        var other = new ValveNode();
        other.Add("appid", 0xfaaa0000U);
        other.Add("AppName", Product.Names[0]);
        other.Add("Exe", "\"D:\\Games\\a-different-app.exe\"");
        other.Add("tags", new ValveNode());
        tree.Add("shortcuts", menu);
        menu.Add("0", other);
        byte[] original = ShortcutStore.Serialize(tree);
        var temp = Path.Combine(Path.GetTempPath(), "NightreignReleaseCheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var folder = Path.Combine(temp, "status");
            var installed = ShortcutStore.UpdateTree(tree, folder, 1, false);
            Require(installed.IsValid() && installed.Shortcuts.Count == 5, "five valid shortcut IDs");
            Require(menu.Fields.Count == 6 && ReferenceEquals(menu.Fields[0].Value, other), "existing same-name shortcut preserved");
            var originalInstalled = ShortcutStore.Serialize(tree);
            var repeated = ShortcutStore.UpdateTree(tree, folder, 1, false);
            Require(installed.Shortcuts.All(pair => repeated.Shortcuts[pair.Key] == pair.Value), "reinstall uses the same IDs");
            Require(originalInstalled.SequenceEqual(ShortcutStore.Serialize(tree)), "reinstall leaves menu unchanged");

            var file = Path.Combine(temp, "shortcuts.vdf");
            var backup = Path.Combine(temp, "backup.vdf");
            Disk.Replace(file, original);
            Disk.Replace(file, originalInstalled, backupPath: backup);
            Require(File.ReadAllBytes(backup).SequenceEqual(original), "backup is identical to original");
            Require(File.ReadAllBytes(file).SequenceEqual(originalInstalled), "replacement committed");
            var roundtrip = ShortcutStore.Parse(File.ReadAllBytes(file));
            ShortcutStore.UpdateTree(roundtrip, folder, 1, true);
            Require(ShortcutStore.Serialize(roundtrip).SequenceEqual(original), "uninstall only removes product shortcuts");

            var marker = Path.Combine(temp, "marker");
            var now = DateTime.UtcNow;
            File.WriteAllText(marker, Product.Names[0]);
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.IsCurrent(marker, Product.Names[0], now), "fresh phase marker accepted");
            Require(!PhaseShortcut.IsCurrent(marker, Product.Names[0], now.AddSeconds(16)), "old phase marker expires");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(temp)) File.Delete(file);
            Directory.Delete(temp);
        }
        Console.WriteLine("Install, reinstall, backup, removal and phase expiry verified against isolated test files.");
    }

    private static void CheckTracker()
    {
        Require(BannerReader.ParseDay("DAY Ⅱ") == 2 && BannerReader.ParseDay("DAY Ⅰ Ⅰ Ⅰ") == 3 &&
            BannerReader.ParseDay("第一天") == 1 && BannerReader.ParseDay("Today 11") == 0, "day patterns");
        Require(Tracker.TimedPhase(1, 830) == "day1" && Tracker.TimedPhase(1, 841) == "night1" &&
            Tracker.TimedPhase(2, 843) == "night2" && Tracker.TimedPhase(3, 0) == "day3", "elapsed stage transitions");

        using (var asset = typeof(Program).Assembly.GetManifestResourceStream("PhaseShortcut.exe"))
            Require(asset != null && asset.ReadByte() == 'M' && asset.ReadByte() == 'Z', "helper embedded as executable");
        var reader = new BannerReader();
        using (var image = new Bitmap(530, 190))
        using (var graphics = Graphics.FromImage(image))
        using (var font = new Font("Arial", 55))
        {
            graphics.Clear(Color.FromArgb(47, 58, 70));
            graphics.DrawString("DAY II", font, Brushes.White, 120, 52);
            Require(NightreignScreen.LooksLikeBanner(image), "visual filter admits the synthetic banner");
            Require(reader.Day(image).GetAwaiter().GetResult() == 2, "real Windows OCR recognizes the synthetic banner");
        }
        Console.WriteLine("Embedded helper, Windows OCR, banner parsing and phase timing verified.");
    }

    private static void CheckActualShortcutFile(string fixture)
    {
        byte[] data = File.ReadAllBytes(fixture);
        Require(ShortcutStore.Serialize(ShortcutStore.Parse(data)).SequenceEqual(data),
            "real Steam shortcut file round-trips byte for byte");
        Console.WriteLine("Existing Steam shortcut file round-trips read-only.");
    }

    private static void CheckActualBanners(string folder)
    {
        var reader = new BannerReader();
        foreach (string language in new[] { "cht", "eng" })
        for (int day = 1; day <= 3; day++)
        {
            using (var source = new Bitmap(Path.Combine(folder, language + "_" + day + ".png")))
            using (var frame = new Bitmap(563, 202))
            using (var graphics = Graphics.FromImage(frame))
            {
                graphics.Clear(Color.FromArgb(43, 48, 54));
                graphics.DrawImageUnscaled(source, (int)Math.Round((563 - source.Width)/2.0), (int)Math.Round((202 - source.Height)/2.0));
                Require(NightreignScreen.LooksLikeBanner(frame), "real banner passes visual filter");
                int found = reader.Day(frame).GetAwaiter().GetResult();
                Console.WriteLine("{0} {1}: {2}", language, day, found);
                Require(found == day, language + " day " + day);
            }
        }
        Console.WriteLine("All six real Traditional Chinese and English day-banner fixtures verified.");
    }

    private static void Require(bool result, string description)
    {
        if (!result) throw new InvalidOperationException(description);
    }
}

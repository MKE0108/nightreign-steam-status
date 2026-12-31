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
        CheckLibraryVisibility();
        CheckTracker();
        CheckExpeditionTransitions();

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
        other.Add("AppName", ExpeditionClock.At(1, 0).Text);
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
            var legacy = new ValveNode();
            legacy.Add("appid", 0xfaaa0001U);
            legacy.Add("AppName", Product.LegacyNames[0]);
            legacy.Add("Exe", "\"" + Path.Combine(folder, Product.LegacyNames[0] + ".exe") + "\"");
            menu.Add("1", legacy);
            var installed = ShortcutStore.UpdateTree(tree, folder, 1, false);
            Require(installed.IsValid() && installed.Shortcuts.Count == 183, "183 valid shortcut IDs");
            Require(menu.Fields.Count == 184 && ReferenceEquals(menu.Fields[0].Value, other), "existing same-name shortcut preserved");
            Require(menu.Fields.All(field => !ReferenceEquals(field.Value, legacy)), "upgrade removes the previous shortcuts");
            var rows = menu.Fields.Skip(1).Select(field => (ValveNode)field.Value).ToArray();
            Require(rows.Select(row => (string)row.Get("AppName"))
                .SequenceEqual(ExpeditionClock.Statuses.Select(status => status.Text)), "shortcut display titles match elapsed times");
            Require(rows.All(row => (uint)row.Get("IsHidden") == 1U), "time shortcuts marked hidden in the library");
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
            var firstMinute = ExpeditionClock.At(1, 0);
            var nextMinute = ExpeditionClock.At(1, 60);
            File.WriteAllText(marker, firstMinute.Key);
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == firstMinute.Key, "fresh phase marker accepted");
            Require(PhaseShortcut.ReadPhase(marker, now.AddSeconds(16)) == null, "old phase marker expires");
            File.WriteAllText(marker, "");
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == "", "empty marker tells the previous shortcut to exit");
            File.WriteAllText(marker, nextMinute.Key);
            File.SetLastWriteTimeUtc(marker, now);
            Require(PhaseShortcut.ReadPhase(marker, now) == nextMinute.Key, "next minute takes over the phase marker");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(temp)) File.Delete(file);
            Directory.Delete(temp);
        }
        Console.WriteLine("Install, reinstall, backup, removal and phase expiry verified against isolated test files.");
    }

    private static void CheckLibraryVisibility()
    {
        string json = "{\"favorite\":{\"id\":\"favorite\",\"added\":[400],\"removed\":[]},"
            + "\"hidden\":{\"id\":\"hidden\",\"added\":[432,4026531839],\"removed\":[170,777]}}";
        string escaped = json.Replace("\"", "\\\"");
        string config = "\"UserLocalConfigStore\"\r\n{\r\n\t\"WebStorage\"\r\n\t{\r\n"
            + "\t\t\"user-collections\"\t\t\"" + escaped + "\"\r\n\t}\r\n\t\"Other\"\t\t\"unchanged\"\r\n}\r\n";
        var original = Disk.Utf8.GetBytes(config);
        var oldIds = new System.Collections.Generic.HashSet<uint> { 4026531839U, 777U };
        var newIds = new System.Collections.Generic.HashSet<uint> { 4026531840U, 4026531841U };
        var installed = LibraryVisibility.Update(original, oldIds, newIds);
        var result = Disk.Utf8.GetString(installed);
        Require(result.Contains(@"\""added\"":[432,4026531840,4026531841]") &&
            result.Contains(@"\""removed\"":[170]"), "only tool IDs updated in Steam's hidden collection");
        Require(result.Contains(@"\""favorite\"":{\""id\"":\""favorite\"",\""added\"":[400]") &&
            result.Contains("\"Other\"\t\t\"unchanged\""), "other collection and settings retained");
        Require(ReferenceEquals(installed, LibraryVisibility.Update(installed, newIds, newIds)), "repair is idempotent");

        var none = new System.Collections.Generic.HashSet<uint>();
        var removed = LibraryVisibility.Update(installed, newIds, none);
        Require(Disk.Utf8.GetString(removed).Contains(@"\""added\"":[432]"), "uninstall retains other hidden games");
        var fresh = LibraryVisibility.Update(null, none, newIds);
        Require(Disk.Utf8.GetString(fresh).Contains("\"WebStorage\"") &&
            Disk.Utf8.GetString(fresh).Contains(@"\""added\"":[4026531840,4026531841]"),
            "fresh setup creates the hidden collection");
        Console.WriteLine("Hidden shortcuts verified with existing, fresh and removed installations.");
    }

    private static void CheckTracker()
    {
        Require(BannerReader.ParseDay("DAY Ⅱ") == 2 && BannerReader.ParseDay("DAY Ⅰ Ⅰ Ⅰ") == 3 &&
            BannerReader.ParseDay("第一天") == 1 && BannerReader.ParseDay("Today 11") == 0, "day patterns");
        Require(ExpeditionClock.At(0, 60) == null && ExpeditionClock.At(1, 59.9).Key == "day1-m00" &&
            ExpeditionClock.At(1, 60).Text == "黑夜君臨・第一日・1 分鐘" &&
            ExpeditionClock.At(2, 0).Text == "黑夜君臨・第二日・0 分鐘" &&
            ExpeditionClock.At(3, 180).Text == "黑夜君臨・最終日・3 分鐘" &&
            ExpeditionClock.At(3, 3601).Text == "黑夜君臨・最終日・60+ 分鐘", "minute rounding, day reset and display limit");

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
        using (var image = new Bitmap(550, 110))
        using (var graphics = Graphics.FromImage(image))
        using (var font = new Font("Arial", 28))
        {
            graphics.Clear(Color.Black);
            graphics.DrawString("Expedition Results", font, Brushes.White, 10, 20);
            Require(reader.IsSummary(image).GetAwaiter().GetResult(), "result heading clears the timer");
        }
        Console.WriteLine("Embedded helper, Windows OCR, banner parsing and minute timing verified.");
    }

    private static void CheckExpeditionTransitions()
    {
        var expedition = new ExpeditionClock();
        expedition.ObserveBanner(1, 10);
        Require(expedition.Status(10) == null, "a single OCR reading leaves status blank");
        expedition.ObserveBanner(1, 11.4);
        Require(expedition.Status(69.9).Key == "day1-m00" &&
            expedition.Status(70).Key == "day1-m01", "first visible frame sets the minute boundary");

        expedition.ObserveBanner(2, 750);
        expedition.ObserveBanner(0, 751);
        expedition.ObserveBanner(2, 752);
        Require(expedition.Day == 1, "an interrupted day banner does not advance the timer");
        expedition.ObserveBanner(2, 753.2);
        Require(expedition.Status(753.2).Key == "day2-m00" &&
            expedition.Status(812).Key == "day2-m01", "second day resets the timer");

        expedition.ObserveBanner(3, 1480);
        expedition.ObserveBanner(3, 1481);
        expedition.ObserveBanner(2, 1520);
        expedition.ObserveBanner(2, 1521);
        Require(expedition.Status(1660).Text == "黑夜君臨・最終日・3 分鐘",
            "final day resets the timer and ignores older banners");

        expedition.Start(0, 0);
        Require(expedition.Status(1661) == null, "clearing the current expedition clears the status");
        Console.WriteLine("Production clock verified through day detection, all three minute counters and clearing.");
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

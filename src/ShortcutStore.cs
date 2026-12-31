using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

internal sealed class ValveField
{
    internal readonly string Name;
    internal readonly object Value;

    internal ValveField(string name, object value) { Name = name; Value = value; }
}

internal sealed class ValveNode
{
    internal readonly List<ValveField> Fields = new List<ValveField>();

    internal object Get(string name)
    {
        var found = Fields.Find(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return found == null ? null : found.Value;
    }

    internal void Add(string name, object value)
    {
        Fields.Add(new ValveField(name, value));
    }

    internal void Set(string name, object value)
    {
        int index = Fields.FindIndex(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) Add(name, value);
        else Fields[index] = new ValveField(Fields[index].Name, value);
    }
}

internal static class ShortcutStore
{
    private static readonly Regex PreviousMinute = new Regex(@"^day[123]-m(?:[0-5][0-9]|60)\.exe$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static ValveNode Parse(byte[] data)
    {
        if (data.Length > 16 * 1024 * 1024) throw new InvalidDataException(UiLanguage.Text("Steam 捷徑檔案太大。", "The Steam shortcuts file is too large."));
        using (var stream = new MemoryStream(data, false))
        using (var reader = new BinaryReader(stream, Disk.Utf8))
        {
            var root = ReadNode(reader, 0);
            if (stream.Position != stream.Length)
                throw new InvalidDataException(UiLanguage.Text("Steam 捷徑資料結尾格式不符。", "The Steam shortcuts file has an unexpected ending."));
            return root;
        }
    }

    private static ValveNode ReadNode(BinaryReader reader, int depth)
    {
        if (depth > 24) throw new InvalidDataException(UiLanguage.Text("Steam 捷徑資料結構過深。", "The Steam shortcuts file is nested too deeply."));
        var node = new ValveNode();
        while (true)
        {
            byte type = reader.ReadByte();
            if (type == 8) return node;
            var key = ReadString(reader);
            switch (type)
            {
                case 0: node.Add(key, ReadNode(reader, depth + 1)); break;
                case 1: node.Add(key, ReadString(reader)); break;
                case 2: node.Add(key, reader.ReadUInt32()); break;
                default: throw new InvalidDataException(UiLanguage.Text("此 Steam 版本的捷徑格式尚未支援。", "This Steam shortcut format is unsupported."));
            }
        }
    }

    private static string ReadString(BinaryReader reader)
    {
        using (var buffer = new MemoryStream())
        {
            for (byte b = reader.ReadByte(); b != 0; b = reader.ReadByte())
                buffer.WriteByte(b);
            return Disk.Utf8.GetString(buffer.ToArray());
        }
    }

    internal static byte[] Serialize(ValveNode root)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream, Disk.Utf8))
        {
            WriteNode(writer, root);
            return stream.ToArray();
        }
    }

    private static void WriteNode(BinaryWriter writer, ValveNode node)
    {
        foreach (ValveField field in node.Fields)
        {
            var nested = field.Value as ValveNode;
            var text = field.Value as string;
            writer.Write((byte)(nested != null ? 0 : text != null ? 1 : 2));
            WriteString(writer, field.Name);
            if (nested != null) WriteNode(writer, nested);
            else if (text != null) WriteString(writer, text);
            else writer.Write((uint)field.Value);
        }
        writer.Write((byte)8);
    }

    private static void WriteString(BinaryWriter writer, string text)
    {
        writer.Write(Disk.Utf8.GetBytes(text));
        writer.Write((byte)0);
    }

    private static bool IsOwned(ValveNode row, string name, string folder)
    {
        if (row == null) return false;
        var exe = row.Get("Exe") as string;
        return exe != null && String.Equals(exe.Trim('"'), Path.Combine(folder, name + ".exe"),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLegacy(ValveNode row, string folder)
    {
        if (row == null) return false;
        string exe = row.Get("Exe") as string;
        if (exe == null) return false;
        string path = exe.Trim('"');
        string prefix = folder + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        string name = path.Substring(prefix.Length);
        return PreviousMinute.IsMatch(name) ||
            Product.LegacyNames.Any(key => name.Equals(key + ".exe", StringComparison.OrdinalIgnoreCase));
    }

    internal static Installation UpdateTree(ValveNode tree, string folder, uint account, bool remove,
        string language = null)
    {
        var menu = tree.Get("shortcuts") as ValveNode;
        if (menu == null)
        {
            if (tree.Fields.Count != 0) throw new InvalidDataException(UiLanguage.Text("找不到 Steam 捷徑表。", "Could not find the Steam shortcuts list."));
            menu = new ValveNode();
            tree.Add("shortcuts", menu);
        }

        var result = new Installation {
            Account = account, Shortcuts = new Dictionary<string, ulong>(), Language = language ?? UiLanguage.Current
        };
        menu.Fields.RemoveAll(field => IsLegacy(field.Value as ValveNode, folder));
        var used = new HashSet<uint>(menu.Fields.Select(field => field.Value as ValveNode)
            .Where(node => node != null).Select(node => node.Get("appid")).OfType<uint>());
        int next = 0;
        using (var random = RandomNumberGenerator.Create())
        {
            foreach (StageStatus status in ExpeditionClock.Statuses)
            {
                string name = status.Key;
                var owned = menu.Fields.Where(field => IsOwned(field.Value as ValveNode, name, folder)).ToList();
                if (remove)
                {
                    foreach (ValveField field in owned) menu.Fields.Remove(field);
                    continue;
                }

                uint id;
                if (owned.Count == 1 && ((ValveNode)owned[0].Value).Get("appid") is uint)
                {
                    var row = (ValveNode)owned[0].Value;
                    id = (uint)row.Get("appid");
                    row.Set("AppName", status.Title(result.StatusLanguage));
                }
                else
                {
                    if (owned.Count > 0) throw new InvalidDataException(UiLanguage.Text("發現重複的狀態捷徑。請先移除再安裝。", "Duplicate tracker shortcuts found. Remove the setup and install again."));
                    var bytes = new byte[4];
                    do
                    {
                        random.GetBytes(bytes);
                        id = BitConverter.ToUInt32(bytes, 0) | 0x80000000U;
                    } while (!used.Add(id));

                    var row = new ValveNode();
                    row.Add("appid", id);
                    row.Add("AppName", status.Title(result.StatusLanguage));
                    row.Add("Exe", "\"" + Path.Combine(folder, name + ".exe") + "\"");
                    row.Add("StartDir", folder + Path.DirectorySeparatorChar);
                    row.Add("icon", "");
                    row.Add("ShortcutPath", "");
                    row.Add("LaunchOptions", "");
                    row.Add("IsHidden", 1U);
                    row.Add("AllowDesktopConfig", 1U);
                    row.Add("AllowOverlay", 0U);
                    row.Add("OpenVR", 0U);
                    row.Add("Devkit", 0U);
                    row.Add("DevkitGameID", "");
                    row.Add("DevkitOverrideAppID", 0U);
                    row.Add("LastPlayTime", 0U);
                    row.Add("FlatpakAppID", "");
                    row.Add("sortas", "");
                    row.Add("tags", new ValveNode());
                    while (menu.Get(next.ToString()) != null) next++;
                    menu.Add(next.ToString(), row);
                    next++;
                }
                result.Shortcuts.Add(status.Key, ((ulong)id << 32) | 0x02000000UL);
            }
        }
        return result;
    }

    private static HashSet<uint> OwnedIds(ValveNode tree, string folder)
    {
        var menu = tree.Get("shortcuts") as ValveNode;
        var names = ExpeditionClock.Statuses.Select(status => status.Key);
        var ids = new HashSet<uint>();
        if (menu == null) return ids;
        foreach (var field in menu.Fields)
        {
            var row = field.Value as ValveNode;
            if ((IsLegacy(row, folder) || names.Any(name => IsOwned(row, name, folder))) && row.Get("appid") is uint)
                ids.Add((uint)row.Get("appid"));
        }
        return ids;
    }

    internal static Installation Commit(string file, string folder, uint account, bool remove,
        Func<bool> steamRunning = null)
    {
        Func<bool> isRunning = steamRunning ?? (() => Product.ProcessRunning("steam"));
        if (isRunning())
            throw new InvalidOperationException(UiLanguage.Text("Steam 還在執行。請正常結束 Steam 後再試一次。", "Steam is running. Exit Steam normally and try again."));
        byte[] original = File.Exists(file) ? File.ReadAllBytes(file) : null;
        if (remove && original == null) return null;
        ValveNode tree = original == null ? new ValveNode() : Parse(original);
        var previousIds = OwnedIds(tree, folder);
        var installation = UpdateTree(tree, folder, account, remove);
        byte[] updated = Serialize(tree);
        string directory = Path.GetDirectoryName(file);
        string library = Path.Combine(directory, "localconfig.vdf");
        byte[] oldLibrary = File.Exists(library) ? File.ReadAllBytes(library) : null;
        var installedIds = new HashSet<uint>(installation.Shortcuts.Values.Select(id => (uint)(id >> 32)));
        byte[] newLibrary = LibraryVisibility.Update(oldLibrary, previousIds, installedIds);
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff");
        bool visibilityChanged = !ReferenceEquals(oldLibrary, newLibrary);
        if (visibilityChanged)
            Disk.Replace(library, newLibrary, () => CheckUnchanged(library, oldLibrary, isRunning),
                oldLibrary == null ? null : Path.Combine(directory, "localconfig.nightreign-backup-" + stamp + ".vdf"));

        try
        {
            if (original == null || !original.SequenceEqual(updated))
                Disk.Replace(file, updated, () => CheckUnchanged(file, original, isRunning),
                    original == null ? null : Path.Combine(directory, "shortcuts.nightreign-backup-" + stamp + ".vdf"));
        }
        catch
        {
            if (visibilityChanged && !isRunning() && File.Exists(library) &&
                File.ReadAllBytes(library).SequenceEqual(newLibrary))
            {
                if (oldLibrary == null) File.Delete(library);
                else Disk.Replace(library, oldLibrary);
            }
            throw;
        }
        return installation;
    }

    private static void CheckUnchanged(string file, byte[] original, Func<bool> steamRunning)
    {
        if (steamRunning() ||
            (original == null ? File.Exists(file) : !File.Exists(file) || !File.ReadAllBytes(file).SequenceEqual(original)))
            throw new IOException(UiLanguage.Text("Steam 狀態或設定檔已變動。請再試一次。", "Steam or its settings changed during setup. Try again."));
    }
}

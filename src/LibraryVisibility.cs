using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class LibraryVisibility
{
    private static readonly Regex CollectionsEntry = new Regex(
        "(?m)^[\\t ]*\"user-collections\"[\\t ]+\"(?<json>(?:[^\"\\\\]|\\\\.)*)\"");
    private static readonly Regex WebStorage = new Regex("(?m)^(?<indent>[\\t ]*)\"WebStorage\"\\s*\\{");
    private static readonly Regex Root = new Regex("^\\s*\"UserLocalConfigStore\"\\s*\\{");

    private static Dictionary<string, object> ReadCollections(Match entry)
    {
        if (!entry.Success) return new Dictionary<string, object>();
        string json = Regex.Replace(entry.Groups["json"].Value, "\\\\([\"\\\\])", "$1");
        var collections = Program.Json.Deserialize<Dictionary<string, object>>(json);
        if (collections == null) throw new InvalidDataException(UiLanguage.Text("Steam 收藏庫清單格式不符。", "The Steam library collections format is invalid."));
        return collections;
    }

    private static bool HasId(object value, HashSet<uint> ids)
    {
        long number;
        return Int64.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out number)
            && number >= Int32.MinValue && number <= UInt32.MaxValue
            && ids.Contains(unchecked((uint)number));
    }

    private static object[] ReadIds(Dictionary<string, object> hidden, string field)
    {
        object value;
        if (!hidden.TryGetValue(field, out value)) return new object[0];
        var items = value as System.Collections.IList;
        if (items == null) throw new InvalidDataException(UiLanguage.Text("Steam 隱藏遊戲清單格式不符。", "The Steam hidden games list has an invalid format."));
        return items.Cast<object>().ToArray();
    }

    internal static byte[] Update(byte[] original, HashSet<uint> previousIds, HashSet<uint> installedIds)
    {
        if (previousIds.Count == 0 && installedIds.Count == 0) return original;
        var preamble = new byte[] { 0xef, 0xbb, 0xbf };
        bool hasBom = original != null && original.Take(preamble.Length).SequenceEqual(preamble);
        string source = original == null ? "\"UserLocalConfigStore\"\r\n{\r\n}\r\n"
            : Disk.Utf8.GetString(original, hasBom ? preamble.Length : 0, original.Length - (hasBom ? preamble.Length : 0));
        var entries = CollectionsEntry.Matches(source);
        if (entries.Count > 1) throw new InvalidDataException(UiLanguage.Text("Steam 收藏庫清單重複，請先確認設定。", "Multiple Steam library collections were found. Check your settings."));
        Match entry = entries.Count == 1 ? entries[0] : Match.Empty;
        var collections = ReadCollections(entry);
        object existing;
        if (!collections.TryGetValue("hidden", out existing))
        {
            if (installedIds.Count == 0) return original;
            existing = new Dictionary<string, object> { { "id", "hidden" } };
            collections.Add("hidden", existing);
        }

        var hidden = existing as Dictionary<string, object>;
        if (hidden == null) throw new InvalidDataException(UiLanguage.Text("Steam 隱藏遊戲清單格式不符。", "The Steam hidden games list has an invalid format."));
        var previousAdded = ReadIds(hidden, "added");
        var previousRemoved = ReadIds(hidden, "removed");
        var managed = new HashSet<uint>(previousIds);
        managed.UnionWith(installedIds);
        var added = previousAdded.Where(item => !HasId(item, managed)).Concat(installedIds.OrderBy(id => id).Cast<object>()).ToArray();
        var removed = previousRemoved.Where(item => !HasId(item, managed)).ToArray();
        if (added.Select(ToText).SequenceEqual(previousAdded.Select(ToText)) && removed.SequenceEqual(previousRemoved))
            return original;
        hidden["added"] = added;
        hidden["removed"] = removed;

        string escaped = Program.Json.Serialize(collections).Replace("\\", "\\\\").Replace("\"", "\\\"");
        if (entry.Success)
        {
            Group value = entry.Groups["json"];
            source = source.Remove(value.Index, value.Length).Insert(value.Index, escaped);
        }
        else
        {
            string newline = source.Contains("\r\n") ? "\r\n" : "\n";
            string line = "\"user-collections\"\t\t\"" + escaped + "\"";
            var storage = WebStorage.Matches(source);
            if (storage.Count > 1) throw new InvalidDataException(UiLanguage.Text("Steam 的 WebStorage 設定重複。", "Multiple Steam WebStorage sections were found."));
            if (storage.Count == 1)
            {
                Match node = storage[0];
                source = source.Insert(node.Index + node.Length, newline + node.Groups["indent"].Value + "\t" + line);
            }
            else
            {
                var root = Root.Match(source);
                if (!root.Success) throw new InvalidDataException(UiLanguage.Text("找不到 Steam 的設定根節點。", "Could not find the root section of the Steam settings file."));
                source = source.Insert(root.Index + root.Length,
                    newline + "\t\"WebStorage\"" + newline + "\t{" + newline + "\t\t" + line + newline + "\t}");
            }
        }
        byte[] data = Disk.Utf8.GetBytes(source);
        return hasBom ? preamble.Concat(data).ToArray() : data;
    }

    private static string ToText(object value)
    {
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }
}

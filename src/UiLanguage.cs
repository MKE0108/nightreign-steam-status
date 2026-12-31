using System;
using System.Globalization;
using System.IO;

internal static class UiLanguage
{
    internal const string Traditional = "zh-TW";
    internal const string English = "en";
    private static readonly string Preference = Path.Combine(Product.Home, "language.txt");
    internal static string Current { get; private set; }

    static UiLanguage() { Current = ReadPreference(); }

    private static string ReadPreference()
    {
        try
        {
            if (File.Exists(Preference))
            {
                string value = File.ReadAllText(Preference, Disk.Utf8).Trim();
                if (value == Traditional || value == English) return value;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Text.DecoderFallbackException) { }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? Traditional : English;
    }

    internal static void Set(string value)
    {
        Disk.Replace(Preference, Disk.Utf8.GetBytes(value));
        Current = value;
    }

    internal static string Text(string traditional, string english)
    {
        return Current == English ? english : traditional;
    }
}

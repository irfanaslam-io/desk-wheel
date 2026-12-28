using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wheel.Core;

/// <summary>
/// The language of the interface. The English text is the key: <c>Tr("Saved")</c>, <c>Trf($"{n} files")</c> (looked up
/// as "{0} files"). A text without a translation stays English. To add a language: a Languages/xx.json and a line in <see cref="All"/>.
/// </summary>
public static class Lang
{
    /// <summary>Code and the language's own name.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> All = [("en", "English"), ("ar", "العربية"), ("ur", "اردو")];

    private static Dictionary<string, string> _texts = [];

    /// <summary>The language in use, as a two-letter code.</summary>
    public static string Current { get; private set; } = "en";

    public static bool RightToLeft => Current is "ar" or "ur";

    /// <summary>For month and day names; everything else keeps the computer's own formats.</summary>
    public static CultureInfo DateCulture { get; private set; } = CultureInfo.CurrentCulture;

    /// <summary>"system" follows the computer's language, or English when Desk Wheel doesn't have it.</summary>
    public static void Use(string setting)
    {
        var code = setting == "system" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
        Current = All.Any(l => l.Code == code) ? code : "en";
        _texts = Load(Current);
        DateCulture = Current == "en" ? CultureInfo.CurrentCulture : Gregorian(new CultureInfo(Current));
    }

    public static Dictionary<string, string> Load(string code)
    {
        using var file = typeof(Lang).Assembly.GetManifestResourceStream($"Wheel.Core.Languages.{code}.json");
        return file is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(file) ?? [];
    }

    public static string Tr(string english) => _texts.GetValueOrDefault(english, english);

    public static string Trf(FormattableString english) => string.Format(CultureInfo.CurrentCulture, Tr(english.Format), english.GetArguments());

    /// <summary>The English (with its blanks, like "Saved {0}") behind a text shown on screen, or the text itself.</summary>
    public static string English(string shown) =>
        _texts.FirstOrDefault(t => t.Value == shown).Key
        ?? _texts.Where(t => t.Value.Contains('{'))
            .OrderByDescending(t => Blank.Replace(t.Value, "").Length) // the most specific phrase first
            .FirstOrDefault(t => Regex.IsMatch(shown, "^" + string.Join(".*", Blank.Split(t.Value).Select(Regex.Escape)) + "$", RegexOptions.Singleline)).Key
        ?? shown;

    private static readonly Regex Blank = new(@"\{\d+[^}]*\}");

    /// <summary>
    /// Some regions (Saudi Arabia) default to the Hijri calendar, which put 1448 in dates and stopped PDFs from saving
    /// (PDFsharp starts from year 1). Call once at startup, before any other thread.
    /// </summary>
    public static void UseGregorianDates() =>
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Gregorian(CultureInfo.CurrentCulture);

    private static CultureInfo Gregorian(CultureInfo culture)
    {
        if (culture.DateTimeFormat.Calendar is GregorianCalendar) return culture;
        var copy = (CultureInfo)culture.Clone();
        if (copy.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is { } calendar) copy.DateTimeFormat.Calendar = calendar;
        else copy.DateTimeFormat = (DateTimeFormatInfo)CultureInfo.InvariantCulture.DateTimeFormat.Clone();
        return copy;
    }
}

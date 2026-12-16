using System.Globalization;

namespace Nexify.App.Localization;

/// <summary>
/// The few texts of the error window, built into the executable in English and Dutch. Used when the language files
/// are not loaded (yet), e.g. when startup fails because an assembly is missing, so the user never sees raw keys.
/// </summary>
/// <remarks>Depends only on the BCL: it has to work when the Nexify assemblies themselves cannot be loaded.
/// Keep the texts in line with Languages/en.json and nl.json.</remarks>
internal static class BuiltInTexts
{
    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        ["app.title"] = "Nexify Player",
        ["error.unexpectedTitle"] = "Something went wrong",
        ["error.unexpected"] = "Something went wrong unexpectedly. The error has been written to the log file.",
        ["error.reinstallHint"] = "Download the latest version of Nexify Player and install it again. Your settings and recent files are kept.",
        ["settings.openLogFolder"] = "Open log folder",
        ["common.close"] = "Close",
    };

    private static readonly Dictionary<string, string> Dutch = new(StringComparer.Ordinal)
    {
        ["app.title"] = "Nexify Player",
        ["error.unexpectedTitle"] = "Er is iets misgegaan",
        ["error.unexpected"] = "Er is onverwacht iets misgegaan. De fout is vastgelegd in het logbestand.",
        ["error.reinstallHint"] = "Download de nieuwste versie van Nexify Player en installeer die opnieuw. Je instellingen en recente bestanden blijven bewaard.",
        ["settings.openLogFolder"] = "Logmap openen",
        ["common.close"] = "Sluiten",
    };

    /// <summary>The built-in text for <paramref name="key"/> in the Windows display language (Dutch or else English);
    /// the key itself when there is none.</summary>
    public static string Get(string key) => Get(key, CultureInfo.CurrentUICulture);

    public static string Get(string key, CultureInfo culture)
    {
        var texts = string.Equals(culture.TwoLetterISOLanguageName, "nl", StringComparison.OrdinalIgnoreCase) ? Dutch : English;
        return texts.TryGetValue(key, out var text) ? text : key;
    }
}

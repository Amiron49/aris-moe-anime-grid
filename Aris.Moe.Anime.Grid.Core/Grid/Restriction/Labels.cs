using System.Globalization;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Turns the lowercase names from the anime-offline-database into readable labels.
/// </summary>
public static class Labels
{
    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mappa"] = "MAPPA",
        ["ufotable"] = "ufotable",
        ["j.c.staff"] = "J.C.Staff",
        ["cloverworks"] = "CloverWorks",
        ["shaft"] = "SHAFT",
        ["p.a. works"] = "P.A. Works",
        ["p.a.works"] = "P.A. Works",
        ["olm"] = "OLM",
        ["tms entertainment"] = "TMS Entertainment",
        ["silver link."] = "SILVER LINK.",
        ["feel."] = "feel.",
        ["doga kobo"] = "Doga Kobo",
        ["toei animation"] = "Toei Animation",
        ["kyoto animation"] = "Kyoto Animation",
        ["a-1 pictures"] = "A-1 Pictures",
        ["8bit"] = "8bit",
        ["cgi"] = "CGI",
        ["ova"] = "OVA",
        ["ona"] = "ONA",
        ["sci-fi"] = "Sci-Fi"
    };

    /// <summary>
    /// "boys love" becomes "Boys Love", "mappa" becomes "MAPPA".
    /// </summary>
    public static string TitleCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        if (KnownNames.TryGetValue(value.Trim(), out var known))
            return known;

        var words = value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => KnownNames.TryGetValue(w, out var k) ? k : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(w));
        return string.Join(' ', words);
    }
}

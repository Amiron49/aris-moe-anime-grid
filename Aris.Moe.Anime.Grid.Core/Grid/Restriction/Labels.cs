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
        ["sci-fi"] = "Sci-Fi",
        // Producers
        ["tv"] = "TV",
        ["nhk"] = "NHK",
        ["kbs"] = "KBS",
        ["avex"] = "avex",
        ["bandai namco"] = "Bandai Namco",
        ["vap"] = "VAP",
        ["dax production"] = "DAX Production",
        ["sme"] = "SME",
        ["bs11"] = "BS11",
        ["at-x"] = "AT-X",
        ["nbcuniversal"] = "NBCUniversal",
        ["mbs"] = "MBS",
        ["abc"] = "ABC"
    };

    /// <summary>
    /// "boys love" becomes "Boys Love", "mappa" becomes "MAPPA".
    /// </summary>
    public static string TitleCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var trimmed = StripCompanySuffix(value.Trim());
        if (KnownNames.TryGetValue(trimmed, out var known))
            return known;

        // Names that already have capitals are kept as they are.
        if (trimmed.Any(char.IsUpper))
            return trimmed;

        var words = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => KnownNames.TryGetValue(w, out var k) ? k : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(w));
        return string.Join(' ', words);
    }

    private static readonly string[] CompanySuffixes = [" co., ltd.", " co.,ltd.", " co. ltd.", ", inc.", " inc.", " ltd.", " corporation"];

    private static string StripCompanySuffix(string value)
    {
        foreach (var suffix in CompanySuffixes)
        {
            if (value.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && value.Length > suffix.Length)
                return value[..^suffix.Length].TrimEnd(',', ' ');
        }

        return value;
    }
}

using System.Text;
using System.Text.RegularExpressions;

namespace Aris.Moe.Anime.Grid.Core.Anime;

/// <summary>
/// Facts about an anime's main title (the one shown in search), for title restrictions. Stored by name in saved grids,
/// so a member's meaning never changes.
/// </summary>
[Flags]
public enum TitleTraits
{
    None = 0,

    /// <summary>Contains a digit, or a roman numeral from II to XIII as its own word ("Overlord II").</summary>
    HasNumber = 1,

    /// <summary>A single word: no spaces ("Naruto", "Toradora!", "Steins;Gate").</summary>
    OneWord = 2,

    /// <summary>
    /// Has a Japanese honorific: -san, -kun, -chan, -sama, -senpai, -sensei or -dono after a hyphen ("Komi-san"), or
    /// Senpai or Sensei as a word of its own ("Chiisai Senpai no Hanashi"). The short ones don't count on their own,
    /// because "san", "kun" and "chan" are also ordinary words in romanized Japanese and Chinese ("San no Shou").
    /// </summary>
    Honorific = 4
}

public static partial class TitleTraitsOf
{
    [GeneratedRegex(@"(?<![A-Za-z])(?:II|III|IV|VI|VII|VIII|IX|XI|XII|XIII)(?![A-Za-z])")]
    private static partial Regex RomanNumeral();

    [GeneratedRegex(@"-(?:san|kun|chan|sama|senpai|sempai|sensei|dono)(?![A-Za-z])|(?<![A-Za-z])(?:senpai|sempai|sensei)(?![A-Za-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Honorific();

    public static TitleTraits Compute(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return TitleTraits.None;

        var traits = TitleTraits.None;
        var trimmed = title.Trim();

        if (trimmed.Any(char.IsDigit) || RomanNumeral().IsMatch(trimmed))
            traits |= TitleTraits.HasNumber;
        if (!trimmed.Any(char.IsWhiteSpace))
            traits |= TitleTraits.OneWord;
        if (Honorific().IsMatch(trimmed))
            traits |= TitleTraits.Honorific;

        return traits;
    }

    /// <summary>
    /// The first character of the title as an uppercase letter A to Z, with accents removed ("Ōkami" gives "O"), or null
    /// when the title starts with anything else (a digit, a bracket, a Japanese character).
    /// </summary>
    public static char? FirstLetter(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        var start = title.TrimStart()[0];
        if (char.IsSurrogate(start))
            return null;

        var first = start.ToString().Normalize(NormalizationForm.FormKD)[0];
        var upper = char.ToUpperInvariant(first);
        return upper is >= 'A' and <= 'Z' ? upper : null;
    }
}

using System.Globalization;
using System.Text;

namespace Aris.Moe.Anime.Grid.Core.Search;

/// <summary>
/// Normalizes titles and queries so that different spellings of the same name compare equal.
/// </summary>
public static class TitleNormalizer
{
    /// <summary>
    /// Lowercase, compatibility-decomposed (full-width becomes half-width), diacritics removed, punctuation turned into
    /// spaces, whitespace collapsed, and long vowels folded ("ō", "ou", "oo" all become "o"; "ū", "uu" become "u").
    /// </summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var decomposed = input.Normalize(NormalizationForm.FormKD);
        var builder = new StringBuilder(decomposed.Length);
        var lastWasSpace = true;

        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
                continue;

            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
                lastWasSpace = false;
            }
            else if (c == '\'' || c == '’' || c == '`')
            {
                // "Frieren's" should match "frierens"
            }
            else if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        var result = builder.ToString().TrimEnd();
        return FoldLongVowels(result);
    }

    private static string FoldLongVowels(string value)
    {
        if (value.Length < 2)
            return value;

        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            builder.Append(c);

            if (i + 1 >= value.Length)
                continue;

            var next = value[i + 1];
            if ((c == 'o' && (next == 'u' || next == 'o')) || (c == 'u' && next == 'u'))
                i++;
        }

        return builder.ToString();
    }
}

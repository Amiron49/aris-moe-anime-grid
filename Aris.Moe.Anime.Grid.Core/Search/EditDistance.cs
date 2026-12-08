namespace Aris.Moe.Anime.Grid.Core.Search;

/// <summary>
/// Optimal string alignment distance (Damerau-Levenshtein with adjacent transpositions).
/// </summary>
public static class EditDistance
{
    public static int Compute(string a, string b) => Compute(a.AsSpan(), b.AsSpan());

    /// <summary>
    /// Keeps only the last three rows of the matrix, on the stack for words of normal length, so the search's many
    /// comparisons allocate nothing.
    /// </summary>
    public static int Compute(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        var width = b.Length + 1;
        var buffer = width <= 128 ? stackalloc int[3 * width] : new int[3 * width];
        var before = buffer[..width];
        var previous = buffer.Slice(width, width);
        var current = buffer.Slice(2 * width, width);
        for (var j = 0; j < width; j++) previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    value = Math.Min(value, before[j - 2] + 1);
                current[j] = value;
            }

            var spare = before;
            before = previous;
            previous = current;
            current = spare;
        }

        return previous[b.Length];
    }

    /// <summary>
    /// Whether the distance is at most <paramref name="max"/>. Cheap rejection for very different lengths.
    /// </summary>
    public static bool Within(string a, string b, int max) => Within(a.AsSpan(), b.AsSpan(), max);

    /// <inheritdoc cref="Within(string, string, int)"/>
    public static bool Within(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max)
            return false;
        if (a.Length == 0 || b.Length == 0)
            return Math.Max(a.Length, b.Length) <= max;
        // Words that don't share their first or last character are rarely typos of each other; skip the matrix.
        if (a[0] != b[0] && a[^1] != b[^1] && max < 2)
            return false;
        return Compute(a, b) <= max;
    }
}

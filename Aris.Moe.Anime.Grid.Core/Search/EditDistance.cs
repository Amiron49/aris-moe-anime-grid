namespace Aris.Moe.Anime.Grid.Core.Search;

/// <summary>
/// Optimal string alignment distance (Damerau-Levenshtein with adjacent transpositions).
/// </summary>
public static class EditDistance
{
    public static int Compute(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;

        for (var i = 1; i <= a.Length; i++)
        for (var j = 1; j <= b.Length; j++)
        {
            var cost = a[i - 1] == b[j - 1] ? 0 : 1;
            d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
        }

        return d[a.Length, b.Length];
    }

    /// <summary>
    /// Whether the distance is at most <paramref name="max"/>. Cheap rejection for very different lengths.
    /// </summary>
    public static bool Within(string a, string b, int max)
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

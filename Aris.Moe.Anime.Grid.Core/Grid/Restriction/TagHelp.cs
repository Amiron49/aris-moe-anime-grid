using System.Text;
using System.Text.Json;

namespace Aris.Moe.Anime.Grid.Core.Grid.Restriction;

/// <summary>
/// Short explanations of anime-offline-database tags ("youkai", "iyashikei"), shown in a <see cref="Tag"/> clue's
/// "?" tooltip. They live in tag-help.json, embedded in this assembly. Keys match case-insensitively, and hyphens,
/// underscores and spaces count as the same ("shoujo-ai" finds "shoujo ai").
/// </summary>
public static class TagHelp
{
    private const string ResourceName = "Aris.Moe.Anime.Grid.Core.Grid.Restriction.tag-help.json";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Entries = new(LoadEmbedded);

    /// <summary>
    /// All explanations, keyed by normalized tag name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> All => Entries.Value;

    /// <summary>
    /// Loads the dictionary now, so a broken file fails at startup instead of on the first tooltip.
    /// </summary>
    public static int EnsureLoaded() => Entries.Value.Count;

    /// <summary>
    /// The explanation for a tag, or null if there is none.
    /// </summary>
    public static string? Find(string tag) =>
        Entries.Value.TryGetValue(Normalize(tag), out var explanation) ? explanation : null;

    /// <summary>
    /// Lowercase, with runs of hyphens, underscores and whitespace turned into one space.
    /// </summary>
    public static string Normalize(string tag)
    {
        var builder = new StringBuilder(tag.Length);
        var pendingSpace = false;
        foreach (var c in tag.Trim())
        {
            if (c is '-' or '_' || char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
                builder.Append(' ');
            pendingSpace = false;
            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Parses a JSON object of tag → explanation. Throws on empty values and on keys that normalize to the same tag.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Parse(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            var key = Normalize(property.Name);
            var value = property.Value.GetString()?.Trim();
            if (key.Length == 0 || string.IsNullOrEmpty(value))
                throw new InvalidDataException($"Tag help entry '{property.Name}' has an empty key or explanation.");
            if (!result.TryAdd(key, value))
                throw new InvalidDataException($"Tag help has two entries for '{key}'.");
        }

        return result;
    }

    private static IReadOnlyDictionary<string, string> LoadEmbedded()
    {
        using var stream = typeof(TagHelp).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return Parse(stream);
    }
}

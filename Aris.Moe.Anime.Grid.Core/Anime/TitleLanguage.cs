namespace Aris.Moe.Anime.Grid.Core.Anime;

/// <summary>
/// Which title a player wants to see. Only changes what is shown: search matches every title, and title clues are always
/// judged on the main title (<see cref="AnimeInfo.Title"/>, usually romaji).
/// </summary>
public enum TitleLanguage
{
    /// <summary>The main title, usually romaji, like "Shingeki no Kyojin".</summary>
    Romaji = 0,

    /// <summary>The official English title, like "Attack on Titan". Falls back to the main title.</summary>
    English = 1,

    /// <summary>The Japanese title, like "進撃の巨人". Falls back to the main title.</summary>
    Japanese = 2
}

namespace Aris.Moe.Anime.Grid.Dtos;

/// <summary>
/// One hit of the admin anime search.
/// </summary>
/// <param name="Playable">Whether it can be part of a grid today.</param>
public record AdminAnimeSearchResultDto(int Id, string Title, int? Year, string Format, string? ImageUrl, bool Playable);

/// <summary>
/// Everything the server knows about one anime: the data from the anime database, and what the game works out from it.
/// </summary>
/// <param name="Id">The app's ID: the MyAnimeList ID, or 1,000,000,000 + the AniList ID when there is no MyAnimeList ID.</param>
/// <param name="Title">The title shown in search; title clues are judged on it.</param>
/// <param name="Episodes">0 when unknown.</param>
/// <param name="Score">Average score on anime databases, 1 to 10.</param>
/// <param name="SourceCount">How many anime databases list it.</param>
/// <param name="Playable">Whether it can be part of a grid today: in the generator's pool, the match counts, search and as an answer.</param>
/// <param name="NotPlayableReason">Why it is left out, when it is.</param>
/// <param name="RatingRank">Rank by score among playable anime ("Top N rated" clues).</param>
/// <param name="TitleTraits">Facts about the title ("HasNumber", "OneWord", "Honorific").</param>
/// <param name="TitleFirstLetter">A to Z, or null when the title starts with anything else.</param>
/// <param name="Clues">Clues the generator can use today that this anime satisfies.</param>
public record AdminAnimeDto(
    int Id,
    int? MalId,
    int? AniListId,
    string Title,
    string[] Synonyms,
    string Format,
    int Episodes,
    int Year,
    string Season,
    string Status,
    double? Score,
    int SourceCount,
    string? ImageUrl,
    AdminAnimeValueDto[] Tags,
    AdminAnimeValueDto[] Studios,
    AdminAnimeValueDto[] Producers,
    AdminAnimeRelationDto[] Relations,
    bool Playable,
    string? NotPlayableReason,
    int? RatingRank,
    string[] TitleTraits,
    string? TitleFirstLetter,
    AdminAnimePopularityDto Popularity,
    AdminAnimeRarityDto Rarity,
    AdminAnimeClueDto[] Clues);

/// <summary>
/// A tag, studio or producer, and whether the generator can make a clue of it.
/// </summary>
/// <param name="Note">Why it isn't a clue, when it isn't.</param>
public record AdminAnimeValueDto(string Name, bool IsClue, string? Note);

public record AdminAnimeRelationDto(int Id, string Title, int Year, string Format, bool Playable);

/// <param name="Loaded">Whether an AniList popularity list is loaded. Without one, popularity clues aren't generated.</param>
/// <param name="Rank">Rank in the AniList popularity list (1 = most popular), null when outside it.</param>
/// <param name="ListSize">How many anime the list has.</param>
/// <param name="Users">AniList users with the anime on their list: from the list, or from a single lookup.</param>
/// <param name="FetchedAt">When the list was fetched.</param>
public record AdminAnimePopularityDto(bool Loaded, int? Rank, int ListSize, int? Users, DateTimeOffset? FetchedAt);

/// <summary>
/// How the rarity score of a correct answer with this anime is worked out.
/// </summary>
/// <param name="Obscurity">0 (everyone knows it) to 1 (almost nobody does).</param>
/// <param name="CellScore">Points for a cell answered with it: round(min + (max − min) × obscurity), see ScoringOptions.</param>
/// <param name="Tier">Common, Uncommon, Rare or VeryRare.</param>
/// <param name="Source">Where the obscurity comes from: "AniList top list", "AniList lookup" or "Local estimate".</param>
/// <param name="LocalEstimate">The fallback estimate from score rank and source count, used when AniList can't help.</param>
public record AdminAnimeRarityDto(double Obscurity, int CellScore, string Tier, string Source, double LocalEstimate);

/// <summary>
/// A clue the anime satisfies.
/// </summary>
/// <param name="TypeWeight">How likely the generator picks this type; 0 means never.</param>
/// <param name="PlayableMatches">How many playable anime satisfy it.</param>
public record AdminAnimeClueDto(string Type, string Identity, string Label, string Description, double TypeWeight,
    int PlayableMatches);

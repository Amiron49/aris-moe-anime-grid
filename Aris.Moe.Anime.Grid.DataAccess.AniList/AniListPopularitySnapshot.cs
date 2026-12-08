using System.Text.Json.Serialization;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// One ranked entry of the AniList popularity list.
/// </summary>
public record AniListPopularityRank(
    [property: JsonPropertyName("rank")] int Rank,
    [property: JsonPropertyName("aniListId")] int AniListId,
    [property: JsonPropertyName("malId")] int? MalId,
    [property: JsonPropertyName("popularity")] int Popularity);

/// <summary>
/// The full popularity list as fetched at one point in time.
/// </summary>
public record AniListPopularitySnapshot(
    [property: JsonPropertyName("fetchedAt")] DateTimeOffset FetchedAt,
    [property: JsonPropertyName("entries")] IReadOnlyList<AniListPopularityRank> Entries);

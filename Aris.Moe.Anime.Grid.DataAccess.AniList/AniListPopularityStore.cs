using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Popularity;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// In-memory holder of the current AniList popularity list. Matches offline database anime by MyAnimeList ID first
/// and AniList ID second. The list is replaced atomically, so readers never see a half-updated state.
/// </summary>
public class AniListPopularityStore : IAnimePopularity
{
    private volatile PopularityIndex? _current;

    public bool IsLoaded => _current != null;
    public DateTimeOffset? FetchedAt => _current?.Snapshot.FetchedAt;
    public int Count => _current?.Snapshot.Entries.Count ?? 0;
    public int? LowestPopularity => _current?.LowestPopularity;
    public AniListPopularitySnapshot? Snapshot => _current?.Snapshot;

    public event Action? Changed;

    public PopularityEntry? Get(AnimeInfo anime)
    {
        var current = _current;
        if (current == null)
            return null;

        if (anime.MalId is { } malId && current.ByMalId.TryGetValue(malId, out var byMal))
            return byMal;

        if (anime.AniListId is { } aniListId && current.ByAniListId.TryGetValue(aniListId, out var byAniList))
            return byAniList;

        return null;
    }

    public void Replace(AniListPopularitySnapshot snapshot)
    {
        var byMal = new Dictionary<int, PopularityEntry>();
        var byAniList = new Dictionary<int, PopularityEntry>();

        foreach (var entry in snapshot.Entries.OrderBy(e => e.Rank))
        {
            var value = new PopularityEntry(entry.Rank, entry.Popularity);

            // Keep the best rank if AniList ever lists two entries with the same MAL ID.
            if (entry.MalId is { } malId)
                byMal.TryAdd(malId, value);

            byAniList.TryAdd(entry.AniListId, value);
        }

        int? lowest = snapshot.Entries.Count > 0 ? snapshot.Entries.Min(e => e.Popularity) : null;
        _current = new PopularityIndex(snapshot, byMal, byAniList, lowest);
        Changed?.Invoke();
    }

    private sealed record PopularityIndex(
        AniListPopularitySnapshot Snapshot,
        Dictionary<int, PopularityEntry> ByMalId,
        Dictionary<int, PopularityEntry> ByAniListId,
        int? LowestPopularity);
}

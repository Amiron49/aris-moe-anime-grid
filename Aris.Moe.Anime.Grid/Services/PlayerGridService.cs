using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Dtos;
using Microsoft.Extensions.Caching.Memory;

namespace Aris.Moe.Anime.Grid.Services;

/// <summary>
/// Loads (or creates) the current player's grid for a puzzle date and turns it into DTOs.
/// </summary>
/// <summary>
/// Which grid a request is about: a day's grid, or a custom grid reached through its link.
/// </summary>
/// <param name="Date">The day; null for a custom grid.</param>
/// <param name="Link">The custom grid's link id (see <see cref="ShareIds"/>); null for a day's grid.</param>
/// <param name="Name">The custom grid's name, if it has one.</param>
public record GridTarget(DateOnly? Date, string? Link = null, string? Name = null)
{
    public bool IsCustom => Link != null;
}

public class PlayerGridService(
    IDailyPuzzleService dailyPuzzle,
    IGridRepository grids,
    IAnimeGridRepository playerGrids,
    IPuzzleClock clock,
    IAnimeRarity rarity,
    PlayerIdentity player,
    ILaunchCutoff cutoff,
    IMemoryCache cache)
{
    public enum DateError
    {
        None,
        Future,
        NoGrid,
        NoCustomGrid
    }

    /// <summary>
    /// A custom grid when <paramref name="link"/> is given, otherwise the day's grid as in
    /// <see cref="ResolveGrid(DateOnly?)"/>.
    /// </summary>
    public async Task<(GridTarget Target, GridDefinition? Grid, DateError Error)> Resolve(DateOnly? date, string? link)
    {
        if (link == null)
        {
            var (day, definition, error) = await ResolveGrid(date);
            return (new GridTarget(day), definition, error);
        }

        var custom = ShareIds.Decode(link) is { } id ? await grids.GetCustom(id) : null;
        return custom == null
            ? (new GridTarget(null, link), null, DateError.NoCustomGrid)
            : (new GridTarget(null, ShareIds.Encode(custom.Grid.Id), custom.Name), custom.Grid, DateError.None);
    }

    /// <summary>
    /// Resolves the puzzle date: today when none is given. Future dates are only open to admins; dates before the
    /// launch cutoff to nobody.
    /// </summary>
    public async Task<(DateOnly Date, GridDefinition? Grid, DateError Error)> ResolveGrid(DateOnly? date)
    {
        var target = date ?? clock.Today;
        if (target > clock.Today && !player.IsAdmin)
            return (target, null, DateError.Future);
        if (await cutoff.IsHidden(target))
            return (target, null, DateError.NoGrid);

        var grid = await dailyPuzzle.GetForDate(target);
        return grid == null ? (target, null, DateError.NoGrid) : (target, grid, DateError.None);
    }

    public async Task<AnimeGrid> LoadOrCreate(GridDefinition definition)
    {
        var (playerId, isNew) = await player.GetOrCreatePlayerId();

        if (!isNew)
        {
            var existing = (await playerGrids.Get(playerId, definition.Id)).FirstOrDefault();
            if (existing != null)
                return existing;
        }

        var grid = new AnimeGrid(Guid.NewGuid(), definition, []);
        await playerGrids.Insert(playerId, grid);
        return grid;
    }

    /// <summary>
    /// The player's grid if they've opened it before, without creating one.
    /// </summary>
    public async Task<AnimeGrid?> LoadExisting(GridDefinition definition)
    {
        if (player.CurrentPlayerId is not { } playerId)
            return null;
        return (await playerGrids.Get(playerId, definition.Id)).FirstOrDefault();
    }

    public Task<GridStateDto> ToDto(DateOnly date, AnimeGrid grid) => ToDto(new GridTarget(date), grid);

    public async Task<GridStateDto> ToDto(GridTarget target, AnimeGrid grid)
    {
        var definition = grid.GridDefinition;
        var score = grid.Grade();
        var possible = await PossibleMatches(definition);

        var cells = grid.Entries.Select((anime, index) =>
        {
            if (anime == null)
                return new CellDto(index, null, null, null, false, possible[index]);

            var isPlaceholder = anime.Id == AnimeInfo.UnresolveAbleAnime.Id;
            var cellScore = score.Cells[index] ?? 0;
            return new CellDto(index, ToAnimeDto(anime), cellScore, rarity.Tier(cellScore), isPlaceholder, possible[index]);
        }).ToArray();

        return new GridStateDto(
            target.Date,
            definition.Columns.Length,
            definition.Columns.Select(ToRestrictionDto).ToArray(),
            definition.Rows.Select(ToRestrictionDto).ToArray(),
            cells,
            grid.GuessCount,
            Math.Max(0, grid.GuessCount - grid.Entries.Count(e => e != null)),
            grid.IsFinished,
            grid.GaveUp,
            score.Total,
            definition.Slots * rarity.MaxCellScore,
            definition.IsDateRelated,
            clock.Today,
            clock.NextRollover,
            // Result share links (/r/) are for daily grids; a custom grid is shared by its own link.
            grid.IsFinished && !target.IsCustom ? ShareIds.Encode(grid.Id) : null,
            target.Link,
            target.Name);
    }

    /// <summary>
    /// How many anime fit each cell. The same for every player of a grid, so it is counted once an hour per grid
    /// (the anime data changes at most daily).
    /// </summary>
    private async Task<int[]> PossibleMatches(GridDefinition definition) =>
        (await cache.GetOrCreateAsync(("possible-matches", definition.Id), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            entry.Size = 1;
            return await dailyPuzzle.PossibleMatches(definition);
        }))!;

    public static RestrictionDto ToRestrictionDto(IAnimeRestriction restriction) =>
        new(restriction.Explain(), restriction.Describe());

    public static AnimeDto ToAnimeDto(AnimeInfo anime) =>
        new(anime.Id, anime.Title, string.IsNullOrEmpty(anime.ImageUrl) ? null : anime.ImageUrl);
}

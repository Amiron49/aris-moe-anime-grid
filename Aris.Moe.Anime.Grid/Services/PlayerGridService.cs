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
        NoUnlistedGrid
    }

    /// <summary>
    /// The grid a request is about: a day's grid (<paramref name="Date"/> set) or an unlisted grid
    /// (<paramref name="UnlistedId"/> set, the ID from its link, with its optional <paramref name="UnlistedName"/>).
    /// A practice grid is an unlisted grid with <paramref name="ExpiresAt"/>.
    /// </summary>
    public record PlayTarget(DateOnly? Date, string? UnlistedId, GridDefinition Grid, string? UnlistedName = null,
        DateTimeOffset? ExpiresAt = null)
    {
        public bool IsUnlisted => UnlistedId != null;

        /// <summary>
        /// A practice grid: its picks can be changed or removed until the player gives up.
        /// </summary>
        public bool IsPractice => ExpiresAt != null;
    }

    /// <summary>
    /// The unlisted grid named by <paramref name="unlisted"/> (the ID from its link: a special grid or a practice grid)
    /// if one is given, otherwise the grid of <paramref name="date"/> as in <see cref="ResolveGrid"/>.
    /// </summary>
    public async Task<(PlayTarget? Target, DateError Error)> Resolve(DateOnly? date, string? unlisted)
    {
        if (unlisted != null)
        {
            if (ShareIds.Decode(unlisted) is not { } token)
                return (null, DateError.NoUnlistedGrid);
            if (await grids.GetUnlisted(token) is { } special)
                return (new PlayTarget(null, ShareIds.Encode(special.Token), special.Grid, special.Name), DateError.None);
            if (await grids.GetTemporaryByToken(token, TemporaryGridKind.Practice) is { } practice)
                return (new PlayTarget(null, ShareIds.Encode(practice.Token), practice.Grid, null, practice.ExpiresAt),
                    DateError.None);
            return (null, DateError.NoUnlistedGrid);
        }

        var (target, grid, error) = await ResolveGrid(date);
        return grid == null ? (null, error) : (new PlayTarget(target, null, grid), DateError.None);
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

    public Task<GridStateDto> ToDto(PlayTarget target, AnimeGrid grid) =>
        ToDto(target.Date, grid, target.UnlistedId, target.UnlistedName, target.ExpiresAt);

    /// <param name="unlistedId">The ID from the link of an unlisted grid; null for a day's grid.</param>
    /// <param name="unlistedName">The unlisted grid's name, if it has one.</param>
    /// <param name="practiceExpiresAt">When a practice grid is deleted; null for any other grid.</param>
    public async Task<GridStateDto> ToDto(DateOnly? date, AnimeGrid grid, string? unlistedId = null,
        string? unlistedName = null, DateTimeOffset? practiceExpiresAt = null)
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
            date,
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
            // Result links (/r/...) only exist for a day's grid.
            grid.IsFinished && unlistedId == null ? ShareIds.Encode(grid.Id) : null,
            unlistedId,
            unlistedName,
            practiceExpiresAt);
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

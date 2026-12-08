namespace Aris.Moe.Anime.Grid.Core.Grid;

public interface IAnimeGridRepository
{
    Task Insert(Guid ownerId, AnimeGrid grid);

    /// <summary>
    /// Saves the grid's entries, scores, guess count and finished state.
    /// </summary>
    Task Update(AnimeGrid grid);

    /// <summary>
    /// Stores one counted guess.
    /// </summary>
    Task AddGuess(Guid animeGridId, GuessOutcome guess, DateTimeOffset at);

    Task<AnimeGrid?> Get(Guid id);
    Task<IEnumerable<AnimeGrid>> Get(Guid ownerId, Guid gridDefinitionId);

    /// <summary>
    /// A finished grid for its share link: the grid, the day it belongs to, and who played it. Null when the grid
    /// doesn't exist, isn't finished, or isn't a daily grid.
    /// </summary>
    Task<SharedGrid?> GetShared(Guid id);
}

/// <param name="OwnerName">The player's display name if they have an account, otherwise null.</param>
public record SharedGrid(AnimeGrid Grid, DateOnly Date, Guid OwnerId, string? OwnerName);

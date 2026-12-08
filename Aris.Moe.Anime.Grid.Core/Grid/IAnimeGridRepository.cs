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
}

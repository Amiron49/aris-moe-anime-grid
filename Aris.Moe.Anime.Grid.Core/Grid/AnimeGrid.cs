using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Errors;
using Aris.Moe.Anime.Grid.Core.Scoring;
using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Grid;

/// <summary>
/// The outcome of one guess.
/// </summary>
/// <param name="Counted">Whether the guess counts toward <see cref="AnimeGrid.GuessCount"/>. Client errors such as an
/// out-of-bounds index don't count.</param>
/// <param name="Correct">Whether the anime was accepted into the cell.</param>
public record GuessOutcome(Result Result, bool Counted, bool Correct, int Index, AnimeInfo Anime);

/// <summary>
/// A guess that doesn't count: the request itself was invalid (index, finished grid, locked cell).
/// </summary>
public class NotCountedError(string message) : Error(message);

/// <summary>
/// One player's attempt at a grid.
/// </summary>
public class AnimeGrid
{
    public Guid Id { get; }
    public GridDefinition GridDefinition { get; }
    public AnimeInfo?[] Entries { get; }

    /// <summary>
    /// The score of each filled cell, fixed when the guess was accepted. Null for empty cells.
    /// </summary>
    public int?[] CellScores { get; }

    /// <summary>
    /// Every counted guess, right or wrong.
    /// </summary>
    public int GuessCount { get; private set; }

    public bool GaveUp { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public bool IsFinished => GaveUp || Entries.All(e => e != null);

    public AnimeGrid(Guid id, GridDefinition gridDefinition, AnimeInfo?[] existingEntries)
        : this(id, gridDefinition, existingEntries, [], 0, false, null)
    {
    }

    public AnimeGrid(Guid id, GridDefinition gridDefinition, AnimeInfo?[] existingEntries, int?[] cellScores,
        int guessCount, bool gaveUp, DateTimeOffset? finishedAt)
    {
        Id = id;
        GridDefinition = gridDefinition;
        Entries = new AnimeInfo?[gridDefinition.Slots];
        // ReSharper disable once CSharp14OverloadResolutionWithSpanBreakingChange
        existingEntries.CopyTo(Entries);
        CellScores = new int?[gridDefinition.Slots];
        // ReSharper disable once CSharp14OverloadResolutionWithSpanBreakingChange
        cellScores.CopyTo(CellScores);
        GuessCount = guessCount;
        GaveUp = gaveUp;
        FinishedAt = finishedAt;
    }

    /// <summary>
    /// Checks a guess without changing anything.
    /// </summary>
    /// <param name="allowChanges">Whether picks can be changed (practice grids): a filled cell can be picked again, also
    /// once every cell is filled, until the player gives up.</param>
    public GuessOutcome Check(int index, AnimeInfo animeInfo, bool allowChanges = false)
    {
        if (allowChanges ? GaveUp : IsFinished)
            return NotCounted(index, animeInfo, "Grid is finished.", "This grid is already finished.");

        if (index < 0 || index >= Entries.Length)
            return NotCounted(index, animeInfo, $"Index {index} is out of bounds.", "The selected slot is out of bounds.");

        if (Entries[index] != null && !allowChanges)
            return NotCounted(index, animeInfo, $"Cell {index} is already filled.", "This cell is already filled.");

        if (Entries[index]?.Id == animeInfo.Id)
            return NotCounted(index, animeInfo, $"Cell {index} already holds this anime.", "This cell already has that anime.");

        var restrictions = GridDefinition.GetByIndex((uint)index);
        if (restrictions == null)
            return NotCounted(index, animeInfo, $"Could not find restrictions for index {index}.", "Could not find the requirements for this slot.");

        if (Entries.Where((_, i) => i != index).Any(e => e?.Id == animeInfo.Id))
            return Wrong(index, animeInfo, $"Anime '{animeInfo.Title}' (Id: {animeInfo.Id}) is already in the grid.",
                $"'{animeInfo.Title}' is already in the grid.");

        if (!restrictions.Value.Column.Matches(animeInfo))
            return Wrong(index, animeInfo, $"Anime '{animeInfo.Title}' does not fulfill the column restriction: {restrictions.Value.Column.Explain()}",
                $"'{animeInfo.Title}' does not match the column requirement {restrictions.Value.Column.Explain()}.");

        if (!restrictions.Value.Row.Matches(animeInfo))
            return Wrong(index, animeInfo, $"Anime '{animeInfo.Title}' does not fulfill the row restriction: {restrictions.Value.Row.Explain()}",
                $"'{animeInfo.Title}' does not match the row requirement {restrictions.Value.Row.Explain()}.");

        return new GuessOutcome(Result.Ok(), true, true, index, animeInfo);
    }

    /// <summary>
    /// Makes a guess. A correct guess fills and locks the cell with the given <paramref name="cellScore"/>. Every counted
    /// guess, right or wrong, increases <see cref="GuessCount"/>. The grid finishes when every cell is filled.
    /// With <paramref name="allowChanges"/> (practice grids), a correct guess on a filled cell replaces its pick.
    /// </summary>
    public GuessOutcome Guess(int index, AnimeInfo animeInfo, int cellScore, DateTimeOffset now, bool allowChanges = false)
    {
        var outcome = Check(index, animeInfo, allowChanges);
        if (outcome.Counted)
            GuessCount++;

        if (!outcome.Correct)
            return outcome;

        Entries[index] = animeInfo;
        CellScores[index] = Math.Clamp(cellScore, 0, 100);

        if (IsFinished)
            FinishedAt ??= now;

        return outcome;
    }

    /// <summary>
    /// Like <see cref="Guess"/> with a score of 0. Kept for callers that don't score.
    /// </summary>
    public Result TrySet(int index, AnimeInfo animeInfo) => Guess(index, animeInfo, 0, DateTimeOffset.UtcNow).Result;

    /// <summary>
    /// Empties a filled cell, for grids whose picks can be changed (practice grids). A grid that was finished by filling
    /// every cell is open again. Not after giving up.
    /// </summary>
    public Result Clear(int index)
    {
        if (GaveUp)
            return Result.Fail(new Error("Grid is finished.")).WithError(new UserFacingError("This grid is already finished."));
        if (index < 0 || index >= Entries.Length || Entries[index] == null)
            return Result.Fail(new Error($"Cell {index} is empty.")).WithError(new UserFacingError("This cell is already empty."));

        Entries[index] = null;
        CellScores[index] = null;
        FinishedAt = null;
        return Result.Ok();
    }

    /// <summary>
    /// Ends the round. Empty cells stay empty and score 0.
    /// </summary>
    public Result GiveUp(DateTimeOffset now)
    {
        if (IsFinished)
            return Result.Fail(new Error("Grid is finished.")).WithError(new UserFacingError("This grid is already finished."));

        GaveUp = true;
        FinishedAt = now;
        return Result.Ok();
    }

    /// <summary>
    /// Sums the stored cell scores.
    /// </summary>
    public GridScore Grade()
    {
        var cells = CellScores.Select((score, i) => Entries[i] == null ? (int?)null : score ?? 0).ToArray();
        return new GridScore(cells, cells.Sum(c => c ?? 0));
    }

    private static GuessOutcome NotCounted(int index, AnimeInfo anime, string message, string userMessage) =>
        new(Result.Fail(new NotCountedError(message)).WithError(new UserFacingError(userMessage)), false, false, index, anime);

    private static GuessOutcome Wrong(int index, AnimeInfo anime, string message, string userMessage) =>
        new(Result.Fail(new Error(message)).WithError(new UserFacingError(userMessage)), true, false, index, anime);
}

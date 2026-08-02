using Aris.Moe.Anime.Grid.Core.Anime;
using Aris.Moe.Anime.Grid.Core.Errors;
using FluentResults;

namespace Aris.Moe.Anime.Grid.Core.Grid;

public class AnimeGrid
{
    public Guid Id { get; }
    public GridDefinition GridDefinition { get; }
    public AnimeInfo?[] Entries { get; }

    public AnimeGrid(Guid id, GridDefinition gridDefinition, AnimeInfo?[] existingEntries)
    {
        Id = id;
        GridDefinition = gridDefinition;
        Entries = new AnimeInfo?[gridDefinition.Slots];
        // ReSharper disable once CSharp14OverloadResolutionWithSpanBreakingChange
        existingEntries.CopyTo(Entries);
    }

    /// <summary>
    /// Attempts to set the anime at the given index. Will fail if the anime is already in the grid or if the anime does not fulfill the grid's restrictions.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="animeInfo"></param>
    /// <returns></returns>
    public Result TrySet(int index, AnimeInfo animeInfo)
    {
        if (index < 0 || index >= Entries.Length)
            return Result.Fail(new Error($"Index {index} is out of bounds.")).WithError(new UserFacingError("The selected slot is out of bounds."));

        if (Entries.Any(e => e?.Id == animeInfo.Id))
            return Result.Fail(new Error($"Anime '{animeInfo.Title}' (Id: {animeInfo.Id}) is already in the grid.")).WithError(new UserFacingError($"'{animeInfo.Title}' is already in the grid."));

        var restrictions = GridDefinition.GetByIndex((uint)index);
        if (restrictions == null)
            return Result.Fail(new Error($"Could not find restrictions for index {index}.")).WithError(new UserFacingError("Could not find the requirements for this slot."));

        if (!restrictions.Value.Column.Matches(animeInfo))
            return Result.Fail(new Error($"Anime '{animeInfo.Title}' does not fulfill the column restriction: {restrictions.Value.Column.Explain()}"))
                .WithError(new UserFacingError($"'{animeInfo.Title}' does not match the column requirement {restrictions.Value.Column.Explain()}."));

        if (!restrictions.Value.Row.Matches(animeInfo))
            return Result.Fail(new Error($"Anime '{animeInfo.Title}' does not fulfill the row restriction: {restrictions.Value.Row.Explain()}"))
                .WithError(new UserFacingError($"'{animeInfo.Title}' does not match the row requirement {restrictions.Value.Row.Explain()}."));

        Entries[index] = animeInfo;
        return Result.Ok();
    }

    public int Grade()
    {
        throw new NotImplementedException();
    }
}
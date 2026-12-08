using Aris.Moe.Anime.Grid.Auth;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
[Route("[controller]")]
[Produces("application/json")]
public class GridDefinitionController(IGridRepository gridRepository, PlayerGridService playerGrids) : ControllerBase
{
    /// <summary>
    /// The requirements of a day's grid (today if no date is given).
    /// </summary>
    [HttpGet("DefinitionOfTheDay")]
    [ProducesResponseType<GridDefinitionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GridDefinitionDto>> GetDefinitionOfTheDay(DateOnly? date)
    {
        var (target, grid, _) = await playerGrids.ResolveGrid(date);
        if (grid == null)
            return NotFound();

        return Ok(ToDto(target, grid));
    }

    /// <summary>
    /// Any grid by ID. Admin only.
    /// </summary>
    [Authorize(Policy = AdminKey.Policy)]
    [HttpGet("{id:guid}")]
    [ProducesResponseType<GridDefinitionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GridDefinitionDto>> GetById(Guid id)
    {
        var grid = await gridRepository.Get(id);
        return grid == null ? NotFound() : Ok(ToDto(null, grid));
    }

    private static GridDefinitionDto ToDto(DateOnly? date, GridDefinition grid) =>
        new(date, grid.Columns.Length,
            grid.Columns.Select(PlayerGridService.ToRestrictionDto).ToArray(),
            grid.Rows.Select(PlayerGridService.ToRestrictionDto).ToArray(),
            grid.IsDateRelated);
}

public record GridDefinitionDto(DateOnly? Date, int Size, RestrictionDto[] Columns, RestrictionDto[] Rows, bool IsDateRelated);

using Aris.Moe.Anime.Grid.Core;
using Aris.Moe.Anime.Grid.Core.Errors;
using Aris.Moe.Anime.Grid.Core.Grid;
using FluentResults;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
[Route("[controller]")]
public class GridDefinitionController(IAnimeRepository animeRepository, IGridRepository gridRepository) : Controller
{
    [Authorize(Roles = "create")]
    [HttpPost]
    [ProducesResponseType(201)]
    public async Task<ActionResult<string>> Generate(uint size)
    {
        var allAnime = await animeRepository.GetAll();
        var grid = GridDefinition.Generate(allAnime, size);
        await gridRepository.Save(grid);
        
        return Created($"/gridDefinition/{grid.Id}", grid.Id.ToString());
    }

    [HttpGet("DefinitionOfTheDay")]
    public async Task<ActionResult<GridDefinition>> GetDefinitionOfTheDay(DateOnly? date)
    {
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var grid = await gridRepository.GetByDate(targetDate);

        if (grid == null)
            return NotFound();

        return Ok(grid);
    }

    [Authorize(Roles = "create")]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<GridDefinition>> GetById(Guid id)
    {
        var grid = await gridRepository.Get(id);

        if (grid == null)
            return NotFound();

        return Ok(grid);
    }
}

public class ResultResponse
{
    public bool Success { get; }
    public string? ErrorMessage { get; }

    public ResultResponse(IResultBase result)
    {
        Success = result.IsSuccess;
        ErrorMessage = result.Errors.OfType<UserFacingError>().FirstOrDefault()?.Message ?? "Something went wrong internally but I forgor to add an error message. Sorry.";
    }
}

public class ResultResponse<T> : ResultResponse
{
    public ResultResponse(IResult<T> result) : base(result)
    {
        if (result.IsSuccess) Data = result.Value;
    }

    public required T Data { get; init; }
}
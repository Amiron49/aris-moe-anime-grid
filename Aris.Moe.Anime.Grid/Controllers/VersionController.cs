using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;

namespace Aris.Moe.Anime.Grid.Controllers;

[ApiController]
[Route("meta/version")]
[Produces("application/json")]
public class VersionController : ControllerBase
{
    /// <summary>
    /// The running release, like 2026.12.08.1 ("dev" for local builds).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<VersionDto>(StatusCodes.Status200OK)]
    public ActionResult<VersionDto> Get() => Ok(new VersionDto(AppVersion.Current));
}

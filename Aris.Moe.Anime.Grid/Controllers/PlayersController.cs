using System.Text.Json;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Players;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Controllers;

/// <summary>
/// The current player's own data: stats, export and deletion.
/// </summary>
[ApiController]
[Route("players/me")]
[Produces("application/json")]
public class PlayersController(
    PlayerIdentity identity,
    IPlayerRepository players,
    IPuzzleClock clock,
    IAnimeRarity rarity,
    ILaunchCutoff cutoff,
    IOptions<JsonOptions> jsonOptions) : ControllerBase
{
    /// <summary>
    /// Stats and streaks. A player without a cookie gets all zeros. Grids before the launch cutoff don't count.
    /// </summary>
    [HttpGet("stats")]
    [ProducesResponseType<PlayerStatsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlayerStatsDto>> Stats()
    {
        var grids = identity.CurrentPlayerId is { } id ? await players.GetGrids(id) : [];
        if (await cutoff.Get() is { } first)
            grids = grids.Where(g => g.Date >= first).ToList();
        var stats = PlayerStats.Calculate(grids, clock.Today, rarity.Tier);
        return Ok(new PlayerStatsDto(stats.Played, stats.Finished, stats.CompletionRate, stats.AverageScore,
            stats.BestScore, stats.AverageGuesses, stats.CurrentStreak, stats.BestStreak,
            new TierCountsDto(stats.TierCounts[RarityTier.Common], stats.TierCounts[RarityTier.Uncommon],
                stats.TierCounts[RarityTier.Rare], stats.TierCounts[RarityTier.VeryRare])));
    }

    /// <summary>
    /// Everything stored about the current player, as a JSON download.
    /// </summary>
    [HttpGet("export")]
    [Produces("application/json")]
    [ProducesResponseType<PlayerExport>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Export()
    {
        if (identity.CurrentPlayerId is not { } id)
            return NotFound();

        var export = await players.Export(id);
        if (export == null)
            return NotFound();

        var options = new JsonSerializerOptions(jsonOptions.Value.JsonSerializerOptions) { WriteIndented = true };
        var json = JsonSerializer.SerializeToUtf8Bytes(export, options);
        return File(json, "application/json", $"anime-grid-data-{clock.Today:yyyy-MM-dd}.json");
    }

    /// <summary>
    /// Deletes the current player with all their grids and guesses, and removes the cookie.
    /// </summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete()
    {
        if (identity.CurrentPlayerId is { } id)
        {
            await players.Delete(id);
            identity.ForgetTouch(id);
        }

        await identity.SignOut();
        return NoContent();
    }
}

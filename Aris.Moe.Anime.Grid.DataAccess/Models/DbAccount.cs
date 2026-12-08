using Microsoft.AspNetCore.Identity;

namespace Aris.Moe.Anime.Grid.DataAccess.Models;

/// <summary>
/// A player who signed in with a passkey, AniList or MyAnimeList. The ID is the same as the player's ID, so an account
/// is a player that can be recovered on another device. Display name and admin flag stay on the player.
/// </summary>
public class DbAccount : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; set; }
}

namespace Aris.Moe.Anime.Grid.Dtos;

/// <summary>
/// The current player's account. <see cref="SignedIn"/> is false for an anonymous player.
/// </summary>
/// <param name="Providers">External logins this server offers (AniList, MyAnimeList), whether linked or not.</param>
public record AccountDto(
    bool SignedIn,
    string? DisplayName,
    bool IsAdmin,
    PasskeyDto[] Passkeys,
    string[] Logins,
    string[] Providers);

/// <param name="Id">The credential ID, base64url encoded.</param>
public record PasskeyDto(string Id, string? Name, DateTimeOffset CreatedAt);

/// <param name="Credential">The <c>PublicKeyCredential</c> as JSON.</param>
/// <param name="DisplayName">Needed when this passkey creates the account.</param>
public record PasskeyRegisterRequest(string Credential, string? DisplayName);

public record PasskeyCreationRequest(string? DisplayName);

/// <param name="Credential">The <c>PublicKeyCredential</c> as JSON.</param>
public record PasskeyLoginRequest(string Credential);

/// <param name="MergedGrids">Grids of this device that moved into the account.</param>
public record SignInResultDto(AccountDto Account, int MergedGrids);

public record DisplayNameRequest(string DisplayName);

public enum LeaderboardPeriod
{
    Day,
    Week,
    Month
}

/// <summary>
/// A leaderboard over the daily puzzles from <see cref="From"/> to <see cref="To"/>. Only signed-in players with a
/// display name appear.
/// </summary>
/// <param name="Me">The current player's line, also when it is not in the top entries. Null if they're not ranked.</param>
public record LeaderboardDto(
    LeaderboardPeriod Period,
    DateOnly From,
    DateOnly To,
    int TotalPlayers,
    LeaderboardLineDto[] Lines,
    LeaderboardLineDto? Me);

public record LeaderboardLineDto(int Rank, string DisplayName, int Score, int GuessCount, int Played, bool IsMe);

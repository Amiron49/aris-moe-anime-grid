using Aris.Moe.Anime.Grid.Core.Nerfs;

namespace Aris.Moe.Anime.Grid.Dtos;

/// <param name="Level">A choice of the vote.</param>
/// <param name="PercentLess">How much less often the clue would show up: 0 for change nothing, 100 for a ban.</param>
/// <param name="Votes">Votes for it.</param>
public record NerfVoteCountDto(NerfLevel Level, int PercentLess, int Votes);

/// <summary>
/// A vote on nerfing one clue.
/// </summary>
/// <param name="Identity">The clue's identity, for example "Tag:action drama".</param>
/// <param name="Label">The clue as players see it on the grid.</param>
/// <param name="Description">One sentence about the clue.</param>
/// <param name="EndsAt">When it closes by itself; null when only an admin closes it.</param>
/// <param name="TotalVotes">Votes cast so far.</param>
/// <param name="Counts">Votes per choice. Only for closed votes, or when an admin reveals a running tally.</param>
/// <param name="Result">The median vote, once closed.</param>
/// <param name="ResultPercentLess">The result as a percentage, once closed.</param>
/// <param name="MyVote">The current player's vote, if any.</param>
/// <param name="Announce">Whether Discord servers that opted in are told about it.</param>
/// <param name="Turnout">For admins: turnout among accounts active in the last 7 days.</param>
/// <param name="MatchCounts">How many playable anime match the clue now; null if it can't be read.</param>
public record NerfVoteDto(
    Guid Id,
    string Identity,
    string Label,
    string Description,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? ClosedAt,
    bool IsOpen,
    int TotalVotes,
    NerfVoteCountDto[]? Counts,
    NerfLevel? Result,
    int? ResultPercentLess,
    NerfLevel? MyVote,
    bool Announce,
    ClueMatchCountsDto? MatchCounts,
    NerfVoteTurnoutDto? Turnout);

/// <summary>
/// For admins: how many of the accounts active in the last 7 days voted.
/// </summary>
/// <param name="ActiveAccounts">Accounts (not guests) seen in the last 7 days.</param>
/// <param name="Voted">Of those, how many voted.</param>
/// <param name="Percent">Voted out of active accounts, 0 to 100.</param>
public record NerfVoteTurnoutDto(int ActiveAccounts, int Voted, double Percent);

/// <param name="Open">Votes players can vote in now, newest first.</param>
/// <param name="Closed">Recently closed votes, newest first.</param>
/// <param name="CanVote">Whether the current player may vote (signed in with an account).</param>
public record NerfVotesDto(NerfVoteDto[] Open, NerfVoteDto[] Closed, bool CanVote);

public record CastNerfBallotRequest(NerfLevel Level);

/// <summary>
/// An active nerf.
/// </summary>
/// <param name="PercentLess">How much less often the clue shows up in new grids: 1 to 99, or 100 for a ban.</param>
/// <param name="VoteId">The vote that set it last, if any.</param>
/// <param name="IsCandidate">Whether the clue can still be generated at all with the current data and settings.</param>
public record AdminNerfDto(Guid Id, string Identity, string Label, int PercentLess, Guid? VoteId, DateTimeOffset UpdatedAt,
    bool IsCandidate);

/// <param name="Identity">The clue's identity (from the clue search).</param>
/// <param name="PercentLess">1 to 100 (100 bans it). 0 removes the nerf.</param>
public record AdminSetNerfRequest(string Identity, int PercentLess);

/// <param name="Identity">The clue's identity (from the clue search).</param>
/// <param name="EndsAt">When it closes by itself; null to close it by hand.</param>
/// <param name="Announce">Tell Discord servers that opted in to vote announcements.</param>
public record AdminCreateNerfVoteRequest(string Identity, DateTimeOffset? EndsAt, bool Announce);

/// <summary>
/// A clue the generator can pick, for choosing what to nerf or vote on.
/// </summary>
/// <param name="PercentLess">The clue's active nerf, if any.</param>
/// <param name="HasOpenVote">Whether a vote on it is open.</param>
public record AdminNerfClueDto(string Identity, string Label, string Description, int? PercentLess, bool HasOpenVote,
    ClueMatchCountsDto MatchCounts);

/// <param name="Top">The rating rank limit, for example 100 for the top 100 rated.</param>
/// <param name="Matches">Anime within it that match the clue.</param>
public record ClueTopMatchesDto(int Top, int Matches);

/// <summary>
/// How many playable anime match a clue.
/// </summary>
/// <param name="Total">All playable anime that match.</param>
/// <param name="Tops">Matches among the top rated anime, largest limit first.</param>
public record ClueMatchCountsDto(int Total, ClueTopMatchesDto[] Tops);

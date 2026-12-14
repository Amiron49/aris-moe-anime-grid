using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aris.Moe.Anime.Grid.Core.Daily;
using Aris.Moe.Anime.Grid.Core.Grid;
using Aris.Moe.Anime.Grid.Core.Nerfs;
using Aris.Moe.Anime.Grid.Core.Scoring;
using Aris.Moe.Anime.Grid.DataAccess.Models;
using Aris.Moe.Anime.Grid.Dtos;
using Aris.Moe.Anime.Grid.Rendering;
using Aris.Moe.Anime.Grid.Services;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.Discord;

/// <summary>
/// Turns outbox rows into Discord messages: the text, and for results the spoiler-marked picture of the grid.
/// </summary>
public class DiscordPosts(
    IDailyPuzzleService dailyPuzzle,
    IAnimeGridRepository grids,
    PlayerGridService gridDtos,
    IGridImageRenderer renderer,
    NerfVoteService votes,
    IOptionsMonitor<DiscordOptions> options)
{
    /// <summary>
    /// The message for an outbox row, or null when there is nothing to post any more (for example the player deleted
    /// their data).
    /// </summary>
    public async Task<DiscordMessage?> Build(DbDiscordOutbox row, CancellationToken ct)
    {
        return row.Kind switch
        {
            DiscordPostKind.Announcement => await Announcement(
                JsonSerializer.Deserialize<AnnouncementPayload>(row.PayloadJson, DiscordOutboxQueue.Json)!),
            DiscordPostKind.Result => await Result(
                JsonSerializer.Deserialize<ResultPayload>(row.PayloadJson, DiscordOutboxQueue.Json)!, ct),
            DiscordPostKind.VoteOpened or DiscordPostKind.VoteClosed => await Vote(
                JsonSerializer.Deserialize<VotePayload>(row.PayloadJson, DiscordOutboxQueue.Json)!,
                row.Kind == DiscordPostKind.VoteClosed, ct),
            _ => null
        };
    }

    public async Task<DiscordMessage?> Announcement(AnnouncementPayload payload)
    {
        var definition = await dailyPuzzle.GetForDate(payload.Date);
        if (definition == null)
            return null;

        var text = new StringBuilder();
        if (payload.RoleId is { } role)
            text.Append($"<@&{role}> ");
        text.AppendLine($"Anime Grid {payload.Date:yyyy-MM-dd} is out!");
        if (payload.Labels)
        {
            text.AppendLine("Columns: " + string.Join(" · ", definition.Columns.Select(c => c.Explain())));
            text.AppendLine("Rows: " + string.Join(" · ", definition.Rows.Select(r => r.Explain())));
        }

        text.Append(options.CurrentValue.SiteUrl);

        var mentions = new JsonObject { ["parse"] = new JsonArray() };
        if (payload.RoleId is { } roleId)
            mentions["roles"] = new JsonArray(roleId.ToString());

        return new DiscordMessage(text.ToString(), mentions);
    }

    public async Task<DiscordMessage?> Vote(VotePayload payload, bool closed, CancellationToken ct)
    {
        var vote = await votes.Get(payload.VoteId, ct);
        if (vote == null || (closed && vote.Result == null))
            return null;

        return new DiscordMessage(VoteText(vote, closed, options.CurrentValue.SiteUrl), new JsonObject { ["parse"] = new JsonArray() });
    }

    /// <summary>
    /// The text of a nerf vote announcement: the clue, how many anime match it, and where to vote; or the result.
    /// </summary>
    public static string VoteText(NerfVoteDto vote, bool closed, string siteUrl)
    {
        var link = $"{siteUrl.TrimEnd('/')}/votes";
        if (closed)
        {
            var result = vote.Result switch
            {
                NerfLevel.ChangeNothing or null => "no change",
                NerfLevel.Ban => "banned from new grids",
                _ => $"{vote.ResultPercentLess}% less likely in new grids"
            };
            return $"🗳️ Community vote closed: **{vote.Label}** → {result} ({Plural(vote.TotalVotes, "vote")}).\n{link}";
        }

        var lines = new List<string>
        {
            $"🗳️ New community vote: should **{vote.Label}** show up less often in Anime Grid?",
            vote.Description
        };
        if (vote.MatchCounts is { } counts)
            lines.Add($"Matches {counts.Total} anime: " +
                      string.Join(", ", counts.Tops.Select(t => $"{t.Matches} in the top {t.Top}")) + " rated.");
        lines.Add(vote.EndsAt is { } endsAt
            ? $"Players with an account can vote until <t:{endsAt.ToUnixTimeSeconds()}:f>: {link}"
            : $"Players with an account can vote here: {link}");
        return string.Join('\n', lines);
    }

    public async Task<DiscordMessage?> Result(ResultPayload payload, CancellationToken ct)
    {
        var definition = await dailyPuzzle.GetForDate(payload.Date);
        if (definition == null)
            return null;

        var grid = (await grids.Get(payload.PlayerId, definition.Id)).FirstOrDefault();
        if (grid == null || !grid.IsFinished)
            return null;

        var state = await gridDtos.ToDto(payload.Date, grid);
        var image = await renderer.RenderPng(ToImage(state), ct);
        return new DiscordMessage(
            ResultText(state, payload.DiscordUserId),
            new JsonObject { ["parse"] = new JsonArray() },
            new DiscordFile($"SPOILER_grid-{payload.Date:yyyy-MM-dd}.png", image));
    }

    /// <summary>
    /// The text above the picture: who finished, score, mistakes and the same emoji rows as the share text.
    /// </summary>
    public static string ResultText(GridStateDto grid, ulong discordUserId)
    {
        var lines = new List<string> { $"<@{discordUserId}> finished Anime Grid {grid.Date:yyyy-MM-dd}", Summary(grid) };
        lines.AddRange(EmojiRows(grid));
        return string.Join('\n', lines);
    }

    public static string Summary(GridStateDto grid)
    {
        var summary = $"Score {grid.TotalScore} · {Plural(grid.MistakeCount, "mistake")} · {Plural(grid.GuessCount, "guess", "guesses")}";
        return grid.GaveUp ? summary + " (gave up)" : summary;
    }

    public static IEnumerable<string> EmojiRows(GridStateDto grid)
    {
        var cells = grid.Cells.OrderBy(c => c.Index).ToArray();
        for (var row = 0; row < grid.Rows.Length; row++)
        {
            var line = new StringBuilder();
            for (var column = 0; column < grid.Columns.Length; column++)
            {
                var cell = cells.ElementAtOrDefault(row * grid.Columns.Length + column);
                line.Append(cell?.Anime == null ? "⬜" : TierEmoji(cell.Tier));
            }

            yield return line.ToString();
        }
    }

    /// <summary>
    /// The same emoji as the share text on the site.
    /// </summary>
    public static string TierEmoji(RarityTier? tier) => tier switch
    {
        RarityTier.Common => "🟩",
        RarityTier.Uncommon => "🟨",
        RarityTier.Rare => "🟥",
        RarityTier.VeryRare => "💎",
        _ => "⬜"
    };

    public GridImage ToImage(GridStateDto grid)
    {
        var host = Uri.TryCreate(options.CurrentValue.SiteUrl, UriKind.Absolute, out var site) ? site.Host : "";
        var cells = grid.Cells.OrderBy(c => c.Index).Select(c => c.Anime == null
            ? new GridImageCell(null, null, null, null)
            : new GridImageCell(c.Anime.Title, c.Anime.CoverUrl, c.Score, c.Tier switch
            {
                RarityTier.Common => GridImageTier.Common,
                RarityTier.Uncommon => GridImageTier.Uncommon,
                RarityTier.Rare => GridImageTier.Rare,
                RarityTier.VeryRare => GridImageTier.VeryRare,
                _ => null
            })).ToArray();

        return new GridImage(
            $"Anime Grid {grid.Date:yyyy-MM-dd}",
            grid.Columns.Select(c => c.Label).ToArray(),
            grid.Rows.Select(r => r.Label).ToArray(),
            cells,
            $"{Summary(grid)} · {host}");
    }

    private static string Plural(int count, string one, string? many = null) =>
        $"{count} {(count == 1 ? one : many ?? one + "s")}";
}

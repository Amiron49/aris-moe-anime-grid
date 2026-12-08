using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using FluentResults;
using Microsoft.Extensions.Options;

namespace Aris.Moe.Anime.Grid.DataAccess.AniList;

/// <summary>
/// One anime from AniList's popularity ranking. Only the fields we're allowed and need to keep.
/// </summary>
public record AniListMediaPopularity(int AniListId, int? MalId, int Popularity);

/// <summary>
/// Returned when AniList answers with HTTP 429.
/// </summary>
public class AniListRateLimitedError(TimeSpan retryAfter) : Error($"AniList rate limit hit. Retry after {retryAfter}.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>
/// Returned when AniList doesn't know the requested anime.
/// </summary>
public class AniListNotFoundError() : Error("AniList does not know this anime.");

/// <summary>
/// Minimal AniList GraphQL client.
/// </summary>
public class AniListClient
{
    internal const string MostPopularQuery =
        """
        query ($page: Int, $perPage: Int) {
          Page(page: $page, perPage: $perPage) {
            media(type: ANIME, sort: POPULARITY_DESC) {
              id
              idMal
              popularity
            }
          }
        }
        """;

    internal const string MediaByMalIdQuery =
        """
        query ($id: Int) {
          Media(idMal: $id, type: ANIME) {
            id
            popularity
          }
        }
        """;

    internal const string MediaByIdQuery =
        """
        query ($id: Int) {
          Media(id: $id, type: ANIME) {
            id
            popularity
          }
        }
        """;

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<AniListOptions> _options;
    private readonly AniListRateLimiter? _rateLimiter;

    public AniListClient(HttpClient httpClient, IOptionsMonitor<AniListOptions> options, AniListRateLimiter? rateLimiter = null)
    {
        _httpClient = httpClient;
        _options = options;
        _rateLimiter = rateLimiter;

        if (_httpClient.DefaultRequestHeaders.UserAgent.Count == 0)
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Aris.Moe.Anime.Grid");
    }

    /// <summary>
    /// Fetches one page of anime sorted by popularity, most popular first.
    /// </summary>
    public async Task<Result<IReadOnlyList<AniListMediaPopularity>>> GetMostPopular(int page, int perPage, CancellationToken ct = default)
    {
        var result = await Send(MostPopularQuery, new Dictionary<string, object> { ["page"] = page, ["perPage"] = perPage }, null, ct);
        if (result.IsFailed)
            return result.ToResult<IReadOnlyList<AniListMediaPopularity>>();

        var media = result.Value.Page?.Media;
        if (media == null)
            return Result.Fail("AniList response did not contain Page.media.");

        return Result.Ok<IReadOnlyList<AniListMediaPopularity>>(media
            .Select(m => new AniListMediaPopularity(m.Id, m.IdMal, m.Popularity ?? 0))
            .ToList());
    }

    /// <summary>
    /// Looks up the popularity (number of users with the anime on their list) of a single anime, by MyAnimeList ID if
    /// given, else by AniList ID. Returns null when AniList doesn't know the anime.
    /// </summary>
    /// <param name="maxWait">Give up instead of waiting longer than this for the rate limiter.</param>
    public async Task<Result<int?>> GetPopularity(int? malId, int? aniListId, TimeSpan? maxWait = null, CancellationToken ct = default)
    {
        if (malId == null && aniListId == null)
            return Result.Ok<int?>(null);

        var (query, id) = malId != null ? (MediaByMalIdQuery, malId.Value) : (MediaByIdQuery, aniListId!.Value);
        var result = await Send(query, new Dictionary<string, object> { ["id"] = id }, maxWait, ct);

        if (result.IsFailed)
        {
            // AniList answers an unknown ID with 404 and a "Not Found." error.
            if (result.Errors.OfType<AniListNotFoundError>().Any())
                return Result.Ok<int?>(null);
            return result.ToResult<int?>();
        }

        return Result.Ok(result.Value.Media?.Popularity);
    }

    private async Task<Result<GraphQlData>> Send(string query, Dictionary<string, object> variables, TimeSpan? maxWait, CancellationToken ct)
    {
        try
        {
            if (_rateLimiter != null && !await _rateLimiter.WaitTurn(maxWait, ct))
                return Result.Fail(new AniListRateLimitedError(_rateLimiter.RetryAfter));

            var body = new GraphQlRequest(query, variables);

            using var request = new HttpRequestMessage(HttpMethod.Post, _options.CurrentValue.Endpoint);
            request.Content = JsonContent.Create(body);
            request.Headers.Accept.ParseAdd("application/json");

            using var response = await _httpClient.SendAsync(request, ct);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                TimeSpan retryAfter;
                if (response.Headers.RetryAfter?.Delta is { } delta)
                    retryAfter = delta;
                else if (response.Headers.RetryAfter?.Date is { } date)
                    retryAfter = date - DateTimeOffset.UtcNow;
                else
                    retryAfter = TimeSpan.FromMinutes(1);
                if (retryAfter < TimeSpan.Zero)
                    retryAfter = TimeSpan.Zero;

                _rateLimiter?.BlockFor(retryAfter);
                return Result.Fail(new AniListRateLimitedError(retryAfter));
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
                return Result.Fail(new AniListNotFoundError());

            if (!response.IsSuccessStatusCode)
                return Result.Fail($"AniList returned status code {(int)response.StatusCode} ({response.StatusCode}).");

            var payload = await response.Content.ReadFromJsonAsync<GraphQlResponse>(ct);

            if (payload?.Errors is { Count: > 0 } errors)
            {
                if (errors.Any(e => e.Status == 404))
                    return Result.Fail(new AniListNotFoundError());
                return Result.Fail($"AniList returned errors: {string.Join("; ", errors.Select(e => e.Message))}");
            }

            if (payload?.Data == null)
                return Result.Fail("AniList response did not contain data.");

            return Result.Ok(payload.Data);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result.Fail(new Error("An error occurred while querying AniList.").CausedBy(ex));
        }
    }

    private record GraphQlRequest(
        [property: JsonPropertyName("query")] string Query,
        [property: JsonPropertyName("variables")] Dictionary<string, object> Variables);

    private class GraphQlResponse
    {
        [JsonPropertyName("data")] public GraphQlData? Data { get; set; }
        [JsonPropertyName("errors")] public List<GraphQlError>? Errors { get; set; }
    }

    private class GraphQlData
    {
        [JsonPropertyName("Page")] public GraphQlPage? Page { get; set; }
        [JsonPropertyName("Media")] public GraphQlMedia? Media { get; set; }
    }

    private class GraphQlPage
    {
        [JsonPropertyName("media")] public List<GraphQlMedia>? Media { get; set; }
    }

    private class GraphQlMedia
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("idMal")] public int? IdMal { get; set; }
        [JsonPropertyName("popularity")] public int? Popularity { get; set; }
    }

    private class GraphQlError
    {
        [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
        [JsonPropertyName("status")] public int? Status { get; set; }
    }
}

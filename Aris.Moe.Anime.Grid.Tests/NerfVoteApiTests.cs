using System.Net;
using System.Net.Http.Json;
using Aris.Moe.Anime.Grid.Core.Nerfs;
using Aris.Moe.Anime.Grid.Dtos;
using static Aris.Moe.Anime.Grid.Tests.AccountApiTests;

namespace Aris.Moe.Anime.Grid.Tests;

public class NerfVoteApiTests
{
    private static HttpClient WithKey(TestApp app)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Admin-Key", TestApp.AdminKey);
        return client;
    }

    private static async Task<AdminNerfClueDto> AnyClue(HttpClient admin)
    {
        var clues = (await admin.GetFromJsonAsync<AdminNerfClueDto[]>("/admin/clue-nerfs/clues?q=tag", Json))!;
        await Assert.That(clues).IsNotEmpty();
        return clues[0];
    }

    private static async Task<NerfVoteDto> Open(HttpClient admin, string identity)
    {
        var created = await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(identity, null, true), Json);
        await Assert.That(created.StatusCode).IsEqualTo(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<NerfVoteDto[]>(Json))!.Single(v => v.Identity == identity && v.IsOpen);
    }

    private static Task<HttpResponseMessage> Vote(HttpClient client, Guid voteId, NerfLevel level) =>
        client.PutAsJsonAsync($"/nerf-votes/{voteId}/ballot", new CastNerfBallotRequest(level), Json);

    [Test]
    public async Task Vote_HidesRunningTally_ThenAppliesTheMedian()
    {
        await using var app = new TestApp();
        var admin = WithKey(app);
        var clue = await AnyClue(admin);
        await Assert.That(clue.MatchCounts.Total).IsGreaterThan(0);
        await Assert.That(clue.MatchCounts.Tops.Select(t => t.Top)).IsEquivalentTo(new[] { 1000, 500, 250, 100 });

        var vote = await Open(admin, clue.Identity);
        await Assert.That(vote.MatchCounts).IsNotNull();

        // A second vote on the same clue can't be opened while one is running.
        var again = await admin.PostAsJsonAsync("/admin/clue-votes", new AdminCreateNerfVoteRequest(clue.Identity, null, false), Json);
        await Assert.That(again.StatusCode).IsEqualTo(HttpStatusCode.Conflict);

        var guest = Browser(app);
        await guest.GetAsync("/DailyAnimeGrid");
        await Assert.That((await Vote(guest, vote.Id, NerfLevel.Ban)).StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That((await guest.GetFromJsonAsync<NerfVotesDto>("/nerf-votes", Json))!.CanVote).IsFalse();

        var levels = new[] { NerfLevel.ChangeNothing, NerfLevel.Less75, NerfLevel.Ban };
        var voters = new List<HttpClient>();
        for (var i = 0; i < levels.Length; i++)
        {
            var player = Browser(app);
            await Register(player, new FakeAuthenticator(), $"Voter{i}");
            await Assert.That((await Vote(player, vote.Id, NerfLevel.Less10)).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
            // Changing the vote replaces it.
            await Assert.That((await Vote(player, vote.Id, levels[i])).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
            voters.Add(player);
        }

        var seen = (await voters[1].GetFromJsonAsync<NerfVotesDto>("/nerf-votes", Json))!;
        await Assert.That(seen.CanVote).IsTrue();
        var open = seen.Open.Single(v => v.Id == vote.Id);
        await Assert.That(open.Counts).IsNull();
        await Assert.That(open.TotalVotes).IsEqualTo(3);
        await Assert.That(open.MyVote).IsEqualTo(NerfLevel.Less75);

        // Admins see the turnout, not the tally, unless they reveal it.
        var adminView = (await admin.GetFromJsonAsync<NerfVoteDto[]>("/admin/clue-votes", Json))!.Single(v => v.Id == vote.Id);
        await Assert.That(adminView.Counts).IsNull();
        await Assert.That(adminView.Turnout!.ActiveAccounts).IsEqualTo(3);
        await Assert.That(adminView.Turnout.Voted).IsEqualTo(3);
        await Assert.That(adminView.Turnout.Percent).IsEqualTo(100);
        var revealed = (await admin.GetFromJsonAsync<NerfVoteDto[]>("/admin/clue-votes?revealRunning=true", Json))!.Single(v => v.Id == vote.Id);
        await Assert.That(revealed.Counts!.Single(c => c.Level == NerfLevel.Ban).Votes).IsEqualTo(1);

        await Assert.That((await admin.PostAsync($"/admin/clue-votes/{vote.Id}/close", null)).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await Vote(voters[0], vote.Id, NerfLevel.Ban)).StatusCode).IsEqualTo(HttpStatusCode.Conflict);

        var closed = (await guest.GetFromJsonAsync<NerfVotesDto>("/nerf-votes", Json))!.Closed.Single(v => v.Id == vote.Id);
        await Assert.That(closed.Result).IsEqualTo(NerfLevel.Less75);
        await Assert.That(closed.Counts).IsNotNull();

        var nerf = (await admin.GetFromJsonAsync<AdminNerfDto[]>("/admin/clue-nerfs", Json))!.Single(n => n.Identity == clue.Identity);
        await Assert.That(nerf.PercentLess).IsEqualTo(75);
        await Assert.That(nerf.VoteId).IsEqualTo(vote.Id);
    }

    [Test]
    public async Task Admin_CanSetEditAndRemoveNerfs()
    {
        await using var app = new TestApp();
        var admin = WithKey(app);
        var clue = await AnyClue(admin);

        var set = await admin.PutAsJsonAsync("/admin/clue-nerfs", new AdminSetNerfRequest(clue.Identity, 40), Json);
        await Assert.That(set.StatusCode).IsEqualTo(HttpStatusCode.OK);
        var edited = await admin.PutAsJsonAsync("/admin/clue-nerfs", new AdminSetNerfRequest(clue.Identity, 100), Json);
        var nerf = (await edited.Content.ReadFromJsonAsync<AdminNerfDto[]>(Json))!.Single();
        await Assert.That(nerf.PercentLess).IsEqualTo(100);
        await Assert.That(nerf.IsCandidate).IsTrue();

        var unknown = await admin.PutAsJsonAsync("/admin/clue-nerfs", new AdminSetNerfRequest("Tag:does not exist", 50), Json);
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var invalid = await admin.PutAsJsonAsync("/admin/clue-nerfs", new AdminSetNerfRequest(clue.Identity, 101), Json);
        await Assert.That(invalid.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);

        await Assert.That((await admin.DeleteAsync($"/admin/clue-nerfs/{nerf.Id}")).StatusCode).IsEqualTo(HttpStatusCode.NoContent);
        await Assert.That(await admin.GetFromJsonAsync<AdminNerfDto[]>("/admin/clue-nerfs", Json)).IsEmpty();
    }

    [Test]
    public async Task NerfEndpoints_NeedAnAdmin()
    {
        await using var app = new TestApp();
        var player = Browser(app);
        await Assert.That((await player.GetAsync("/admin/clue-nerfs")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
        await Assert.That((await player.GetAsync("/admin/clue-votes")).StatusCode).IsNotEqualTo(HttpStatusCode.OK);
    }
}

using System.Net;

namespace Aris.Moe.Anime.Grid.Tests;

public class AdminApiTests
{
    private static HttpRequestMessage ListRequest(string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/admin/daily");
        if (key != null)
            request.Headers.Add("X-Admin-Key", key);
        return request;
    }

    [Test]
    public async Task MissingKey_IsRejected()
    {
        await using var app = new TestApp();
        var response = await app.CreateClient().SendAsync(ListRequest(null));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task WrongKey_IsRejected()
    {
        await using var app = new TestApp();
        var response = await app.CreateClient().SendAsync(ListRequest("nope"));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task RightKey_IsAccepted()
    {
        await using var app = new TestApp();
        var response = await app.CreateClient().SendAsync(ListRequest(TestApp.AdminKey));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task EmptyConfiguredKey_DisablesAdmin()
    {
        await using var app = new TestApp(adminKey: null);
        var response = await app.CreateClient().SendAsync(ListRequest(""));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ReplacePlayedGrid_Returns409()
    {
        await using var app = new TestApp();
        var client = app.CreateClient();
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

        // Opening the grid counts as playing it.
        (await client.GetAsync("/DailyAnimeGrid")).EnsureSuccessStatusCode();

        var replace = new HttpRequestMessage(HttpMethod.Put, $"/admin/daily/{today}/replace");
        replace.Headers.Add("X-Admin-Key", TestApp.AdminKey);
        var response = await client.SendAsync(replace);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Conflict);
    }
}

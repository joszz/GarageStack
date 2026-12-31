using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GarageStack.Tests;

/// <summary>The webhooks in the settings: adding, testing and deleting one, and who may.</summary>
public sealed class WebhookEndpointTests : ApiHostTests
{
    [Fact]
    public async Task Webhook_IsAdded_Tested_Changed_AndDeleted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        var added = await session.PostAsJsonAsync("/api/webhooks",
            new { name = " Node-RED ", url = "http://192.168.1.5:1880/car", categories = new[] { "low-tyre", "low-tyre" } }, ct);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var body = await added.Content.ReadFromJsonAsync<JsonElement>(ct);
        var secret = body.GetProperty("secret").GetString()!;
        var webhook = body.GetProperty("webhook");
        var id = webhook.GetProperty("id").GetInt32();
        Assert.StartsWith("whsec_", secret);
        Assert.Equal("Node-RED", webhook.GetProperty("name").GetString());
        Assert.Equal(1, webhook.GetProperty("categories").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, webhook.GetProperty("lastDelivery").ValueKind);

        // Demo mode's own sender takes every test, so nothing leaves the machine.
        var tested = await (await session.PostAsync($"/api/webhooks/{id}/test", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(tested.GetProperty("lastDelivery").GetProperty("delivered").GetBoolean());

        var changed = await session.PutAsJsonAsync($"/api/webhooks/{id}", new { name = "Node-RED", url = "https://nodered.example/car" }, ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        // The secret is shown once.
        var listed = await session.GetStringAsync("/api/webhooks", ct);
        Assert.Contains("https://nodered.example/car", listed);
        Assert.DoesNotContain(secret, listed);

        Assert.Equal(HttpStatusCode.NoContent, (await session.DeleteAsync($"/api/webhooks/{id}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await session.PostAsync($"/api/webhooks/{id}/test", null, ct)).StatusCode);
    }

    [Fact]
    public async Task Webhooks_HaveALimit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);

        HttpResponseMessage last;
        var added = 0;
        while ((last = await session.PostAsJsonAsync("/api/webhooks", new { name = "x", url = "http://x.example" }, ct)).IsSuccessStatusCode)
            Assert.True(++added <= 10);

        Assert.Equal("webhook.tooMany", await ProblemCodeAsync(last, ct));
    }

    // An address holds the key of the service behind it, so a script's token does not see them.
    [Fact]
    public async Task Webhooks_NeedASession()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var session = CreateClient(factory);
        await PasswordLoginAsync(session, ct);
        var created = await session.PostAsJsonAsync("/api/tokens", new { name = "Script" }, ct);
        var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString();

        using var bearer = CreateClient(factory, handleCookies: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.GetAsync("/api/webhooks", ct)).StatusCode);

        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var refused = await bearer.GetAsync("/api/webhooks", ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("token.sessionOnly", await ProblemCodeAsync(refused, ct));
    }
}

using System.Net;
using System.Text.Json;
using GarageStack.Api.Endpoints;

namespace GarageStack.Tests;

/// <summary>The demo car's reminders over the API.</summary>
public sealed class ReminderEndpointTests : ApiHostTests
{
    private const string Reminders = $"/api/vehicles/{DemoVin}/reminders";

    [Fact]
    public async Task AReminder_IsMade_Changed_TickedOff_AndDeleted()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var before = (await client.GetFromJsonAsync<JsonElement>(Reminders, ct)).GetArrayLength();
        Assert.True(before > 0);

        var made = await client.PostAsJsonAsync(Reminders, new { name = " Tyres ", notes = "Shed", dueOn = "2050-01-31", repeatMonths = 6 }, ct);
        var reminder = await made.Content.ReadFromJsonAsync<ReminderDto>(ct);
        Assert.Equal(new ReminderDto(reminder!.Id, "Tyres", "Shed", new DateOnly(2050, 1, 31), 6), reminder);

        var done = await client.PostAsync($"{Reminders}/{reminder.Id}/done", null, ct);
        Assert.Equal(new DateOnly(2050, 7, 31), (await done.Content.ReadFromJsonAsync<ReminderDoneDto>(ct))!.Next!.DueOn);

        var changed = await client.PutAsJsonAsync($"{Reminders}/{reminder.Id}", new { name = "Tyres", dueOn = "2050-08-01" }, ct);
        Assert.Null((await changed.Content.ReadFromJsonAsync<ReminderDto>(ct))!.RepeatMonths);

        var gone = await client.PostAsync($"{Reminders}/{reminder.Id}/done", null, ct);
        Assert.Null((await gone.Content.ReadFromJsonAsync<ReminderDoneDto>(ct))!.Next);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{Reminders}/{reminder.Id}", ct)).StatusCode);
        Assert.Equal(before, (await client.GetFromJsonAsync<JsonElement>(Reminders, ct)).GetArrayLength());
    }

    [Theory]
    [InlineData(" ", null, "2027-01-01", null, "reminder.nameRequired")]
    [InlineData("Tyres", null, "0026-01-01", null, "reminder.dateOutOfRange")]
    [InlineData("Tyres", null, "2027-01-01", 0, "reminder.repeatOutOfRange")]
    [InlineData("Tyres", null, "2027-01-01", 121, "reminder.repeatOutOfRange")]
    [InlineData("Tyres", "Shed", "2027-01-01", 12, null)]
    public void ARequest_IsChecked(string name, string? notes, string dueOn, int? repeatMonths, string? code) =>
        Assert.Equal(code, ReminderEndpoints.Validate(new ReminderRequest(
            name, notes, DateOnly.Parse(dueOn, System.Globalization.CultureInfo.InvariantCulture), repeatMonths))?.Code);

    [Fact]
    public void TextsLongerThanTheirColumns_AreRefused()
    {
        var day = new DateOnly(2027, 1, 1);

        Assert.Equal("reminder.nameTooLong", ReminderEndpoints.Validate(new ReminderRequest(new string('x', 201), null, day, null))?.Code);
        Assert.Equal("reminder.notesTooLong", ReminderEndpoints.Validate(new ReminderRequest("x", new string('x', 1001), day, null))?.Code);
    }
}

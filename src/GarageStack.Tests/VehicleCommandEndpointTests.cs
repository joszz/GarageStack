using System.Net;
using System.Text.Json;
using GarageStack.Api.Endpoints;
using GarageStack.Core.Configuration;
using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

/// <summary>
/// Commands to the car end to end: what is refused and why, the gateway topic they go out
/// on, climate runs and schedules, and the per-car settings that switch commands on.
/// </summary>
public sealed class VehicleCommandEndpointTests : ApiHostTests
{
    [Theory]
    [InlineData("lock", """{"value":"maybe"}""", "command.invalidValue")]
    [InlineData("fly", """{"value":"now"}""", "command.unknown")]
    [InlineData("lock", "{}", "command.valueMissing")]
    [InlineData("lock", """{"value":1}""", "command.valueNotText")]
    [InlineData("lock", """{"value":" "}""", "command.valueEmpty")]
    [InlineData("lock", "[]", "command.valueMissing")]
    [InlineData("lock", "\"on\"", "command.valueMissing")]
    [InlineData("lock", "5", "command.valueMissing")]
    public async Task Command_IsRefusedWithTheReason(string command, string body, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsync(
            $"/api/vehicles/{DemoVin}/commands/{command}",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
            ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await ProblemCodeAsync(response, ct));
    }

    [Fact]
    public async Task Command_IsSentOnTheGatewaysTopic()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var response = await client.PostAsJsonAsync($"/api/vehicles/{DemoVin}/commands/lock", new { value = "True" }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sent = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.EndsWith($"/vehicles/{DemoVin}/doors/locked/set", sent.GetProperty("topic").GetString());
    }

    // Off until the user says the car has one: the command is refused, and goes out on the
    // gateway's tailgate topic once switched on. A read-only token cannot switch it. The demo car
    // is switched back off at the end, since every host in this run shares it.
    [Fact]
    public async Task PowerTailgate_IsSentOnlyOnceSwitchedOn_AndTokensCannotSwitchIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingUrl = $"/api/vehicles/{DemoVin}/power-tailgate";
        var commandUrl = $"/api/vehicles/{DemoVin}/commands/power-tailgate";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var refused = await client.PostAsJsonAsync(commandUrl, new { value = "open" }, ct);

            Assert.False(before[0].GetProperty("hasPowerTailgate").GetBoolean());
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("command.unsupported", await ProblemCodeAsync(refused, ct));

            var switched = await client.PutAsJsonAsync(settingUrl, new { enabled = true }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var sent = await client.PostAsJsonAsync(commandUrl, new { value = "open" }, ct);

            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
            Assert.True((await switched.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("enabled").GetBoolean());
            Assert.True(after[0].GetProperty("hasPowerTailgate").GetBoolean());
            Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
            Assert.EndsWith($"/vehicles/{DemoVin}/doors/boot/powerTailgate/set",
                (await sent.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("topic").GetString());

            var created = await client.PostAsJsonAsync("/api/tokens", new { name = "Tailgate" }, ct);
            var token = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString()!;
            using var bearer = CreateClient(factory, handleCookies: false);
            bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

            var write = await bearer.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);

            Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
            Assert.Equal("token.readOnly", await ProblemCodeAsync(write, ct));
        }
        finally
        {
            await client.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);
        }
    }

    // The demo ZS EV reports SWH 1. Switched off, as the owner of a Marvel R (no code, no heated
    // wheel) would: the list says so, the status leaves the reading out and the command is refused.
    // Switched back on at the end, since every host in this run shares the demo car.
    [Fact]
    public async Task SteeringWheelHeating_SwitchedOff_HidesTheReadingAndRefusesTheCommand()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingUrl = $"/api/vehicles/{DemoVin}/steering-wheel-heating";
        var commandUrl = $"/api/vehicles/{DemoVin}/commands/steering-wheel-heating";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var statusBefore = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);

            Assert.True(before[0].GetProperty("hasSteeringWheelHeating").GetBoolean());
            Assert.Equal(JsonValueKind.False, statusBefore.GetProperty("steeringWheelHeating").ValueKind);

            var switched = await client.PutAsJsonAsync(settingUrl, new { enabled = false }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var statusAfter = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);
            var refused = await client.PostAsJsonAsync(commandUrl, new { value = "true" }, ct);

            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
            Assert.False((await switched.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("enabled").GetBoolean());
            Assert.False(after[0].GetProperty("hasSteeringWheelHeating").GetBoolean());
            Assert.Equal(JsonValueKind.Null, statusAfter.GetProperty("steeringWheelHeating").ValueKind);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("command.unsupported", await ProblemCodeAsync(refused, ct));
        }
        finally
        {
            await client.PutAsJsonAsync(settingUrl, new { enabled = true }, ct);
        }
    }

    // The demo ZS EV reports S35 0, and a value for the sunroof all the same, as real cars do. An
    // owner who says it has one gets both: the car drawn with it, and whether it is open.
    [Fact]
    public async Task Sunroof_SwitchedOn_IsOnTheCarAndInItsStatus()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);

        var before = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
        var statusBefore = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);
        var switched = await client.PutAsJsonAsync($"/api/vehicles/{DemoVin}/sunroof", new { enabled = true }, ct);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
        var statusAfter = await client.GetFromJsonAsync<JsonElement>($"/api/vehicles/{DemoVin}/status", ct);

        Assert.False(before[0].GetProperty("hasSunroof").GetBoolean());
        Assert.Equal(JsonValueKind.Null, statusBefore.GetProperty("sunRoofOpen").ValueKind);
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        Assert.True(after[0].GetProperty("hasSunroof").GetBoolean());
        Assert.Equal(JsonValueKind.False, statusAfter.GetProperty("sunRoofOpen").ValueKind);
    }

    // The demo ZS EV, with no settings of its own and no deployment defaults configured: every
    // A run's whole life: started at the car's default, extended, stopped by switching climate off,
    // and then nothing left to extend.
    [Fact]
    public async Task ClimateRun_StartsAtTheCarsDefault_Extends_AndEndsWhenClimateGoesOff()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var runUrl = $"/api/vehicles/{DemoVin}/climate-run";
        var settingsUrl = $"/api/vehicles/{DemoVin}/settings";

        try
        {
            var settings = await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = 20 }, ct);
            var notAStep = await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = 25 }, ct);
            Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
            Assert.Equal(10, (await settings.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("defaults").GetProperty("climateRunMinutes").GetDouble());
            Assert.Equal(VehicleSettingsRules.ClimateRunStepCode, await ProblemCodeAsync(notAStep, ct));

            var started = await client.PutAsJsonAsync(runUrl, new { mode = "front" }, ct);
            var run = await started.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
            Assert.Equal("front", run.GetProperty("mode").GetString());
            Assert.True(run.GetProperty("active").GetBoolean());
            var startedAt = run.GetProperty("startedAt").GetDateTime();
            Assert.Equal(startedAt.AddMinutes(20), run.GetProperty("until").GetDateTime());
            Assert.Equal(startedAt.AddMinutes(10).AddSeconds(15), run.GetProperty("nextRestartAt").GetDateTime());

            var extended = await client.PostAsync($"{runUrl}/extend", null, ct);
            Assert.Equal(startedAt.AddMinutes(30), (await extended.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("until").GetDateTime());

            var off = await client.PostAsJsonAsync($"/api/vehicles/{DemoVin}/commands/climate", new { value = "off" }, ct);
            var after = await client.GetFromJsonAsync<JsonElement>(runUrl, ct);
            var tooLate = await client.PostAsync($"{runUrl}/extend", null, ct);
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
            Assert.False(after.GetProperty("active").GetBoolean());
            Assert.Equal("stopped", after.GetProperty("endReason").GetString());
            Assert.Equal(HttpStatusCode.Conflict, tooLate.StatusCode);
            Assert.Equal(ClimateRunEndpoints.NoRunCode, await ProblemCodeAsync(tooLate, ct));

            var badLength = await client.PutAsJsonAsync(runUrl, new { mode = "on", minutes = 15 }, ct);
            Assert.Equal(ClimateRunEndpoints.MinutesInvalidCode, await ProblemCodeAsync(badLength, ct));
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(runUrl, ct)).StatusCode);
        }
        finally
        {
            await client.PatchAsJsonAsync(settingsUrl, new { climateRunMinutes = (double?)null }, ct);
            await client.DeleteAsync(runUrl, ct);
        }
    }

    // value is what the API answered before per-car settings existed.
    [Fact]
    public async Task VehicleSettings_EmptyGiveTodaysValues_AndAPerCarValueReachesTheApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        var settingsUrl = $"/api/vehicles/{DemoVin}/settings";
        var thresholdsUrl = $"/api/vehicles/{DemoVin}/tyre-pressure-thresholds";

        try
        {
            var before = await client.GetFromJsonAsync<JsonElement>(settingsUrl, ct);
            var listBefore = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var tyresBefore = await client.GetFromJsonAsync<TyrePressureThresholds>(thresholdsUrl, ct);

            Assert.Equal(JsonValueKind.Null, before.GetProperty("values").GetProperty("tyreLowBar").ValueKind);
            Assert.Equal(2.2, before.GetProperty("defaults").GetProperty("tyreLowBar").GetDouble());
            Assert.Equal("bev", before.GetProperty("defaults").GetProperty("vehicleType").GetString());
            Assert.Equal(JsonValueKind.Null, listBefore[0].GetProperty("hvBatteryCapacityKwh").ValueKind);
            Assert.Equal(12.0, listBefore[0].GetProperty("auxBatteryLowVolt").GetDouble());
            Assert.Equal(JsonValueKind.Null, listBefore[0].GetProperty("vehicleTypeOverride").ValueKind);
            Assert.Equal(TyrePressureThresholds.Default, tyresBefore);

            var saved = await client.PatchAsJsonAsync(settingsUrl, new { tyreLowBar = 2.4, hvBatteryCapacityKwh = 51.0, auxBatteryLowVolt = 11.5, vehicleType = "phev" }, ct);
            var listAfter = await client.GetFromJsonAsync<JsonElement>("/api/vehicles", ct);
            var tyresAfter = await client.GetFromJsonAsync<TyrePressureThresholds>(thresholdsUrl, ct);
            var deployment = await client.GetFromJsonAsync<TyrePressureThresholds>("/api/vehicles/tyre-pressure-thresholds", ct);

            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Equal(2.4, (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("values").GetProperty("tyreLowBar").GetDouble());
            Assert.Equal(51.0, listAfter[0].GetProperty("hvBatteryCapacityKwh").GetDouble());
            Assert.Equal(11.5, listAfter[0].GetProperty("auxBatteryLowVolt").GetDouble());
            Assert.Equal("phev", listAfter[0].GetProperty("vehicleTypeOverride").GetString());
            Assert.Equal("bev", listAfter[0].GetProperty("vehicleType").GetString());
            Assert.Equal(TyrePressureThresholds.Default with { LowBar = 2.4 }, tyresAfter);
            Assert.Equal(TyrePressureThresholds.Default, deployment);

            // A field left out stays; a plain hybrid takes no battery size of its own.
            var hybrid = await client.PatchAsJsonAsync(settingsUrl, new { vehicleType = "hev" }, ct);
            var outOfRange = await client.PatchAsJsonAsync(settingsUrl, new { lowFuelPercent = 120 }, ct);
            var unknown = await client.PatchAsJsonAsync(settingsUrl, new { colour = "red" }, ct);
            var unknownCar = await client.GetAsync("/api/vehicles/FAKEVN00000000001/tyre-pressure-thresholds", ct);

            Assert.Equal(HttpStatusCode.BadRequest, hybrid.StatusCode);
            Assert.Equal(VehicleSettingsRules.BatteryOnHybridCode, await ProblemCodeAsync(hybrid, ct));
            Assert.Equal(VehicleSettingsRules.OutOfRangeCode, await ProblemCodeAsync(outOfRange, ct));
            Assert.Equal(VehicleSettingsEndpoints.UnknownFieldCode, await ProblemCodeAsync(unknown, ct));
            Assert.Equal(HttpStatusCode.NotFound, unknownCar.StatusCode);
        }
        finally
        {
            await client.PatchAsJsonAsync(settingsUrl, new { tyreLowBar = (double?)null, hvBatteryCapacityKwh = (double?)null, auxBatteryLowVolt = (double?)null, vehicleType = (string?)null }, ct);
        }
    }

    [Fact]
    public async Task ClimateSchedules_RoundTripThroughTheApi()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreatePasswordOnlyFactory();
        using var client = CreateClient(factory);
        await PasswordLoginAsync(client, ct);
        const string schedules = "/api/vehicles/DEMOVIN0000012345/climate-schedules";
        var request = new
        {
            name = (string?)null,
            enabled = true,
            startTime = "06:45",
            days = new[] { 6, 7 },
            timeZoneId = "Europe/Amsterdam",
            mode = "front",
            temperatureC = 21,
            rearDefroster = true,
            seatLeftLevel = 0,
            seatRightLevel = 0,
            onlyBelowC = 2.5,
            onlyAboveC = (double?)null,
        };

        var created = await client.PostAsJsonAsync(schedules, request, ct);
        using var body = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
        var schedule = body.RootElement;
        var id = schedule.GetProperty("id").GetInt32();
        var switchedOff = await client.PutAsJsonAsync($"{schedules}/{id}", request with { enabled = false }, ct);
        using var off = System.Text.Json.JsonDocument.Parse(await switchedOff.Content.ReadAsStringAsync(ct));
        var numericMode = await client.PostAsJsonAsync(schedules, new { request.startTime, request.timeZoneId, mode = 2, temperatureC = 21 }, ct);
        var deleted = await client.DeleteAsync($"{schedules}/{id}", ct);
        var deletedAgain = await client.DeleteAsync($"{schedules}/{id}", ct);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal("front", schedule.GetProperty("mode").GetString());
        Assert.Equal("06:45", schedule.GetProperty("startTime").GetString());
        Assert.EndsWith("Z", schedule.GetProperty("nextRunUtc").GetString());
        Assert.Equal(HttpStatusCode.OK, switchedOff.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, off.RootElement.GetProperty("nextRunUtc").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, numericMode.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }
}

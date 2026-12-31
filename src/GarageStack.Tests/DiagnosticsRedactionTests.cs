using GarageStack.Core.Helpers;

namespace GarageStack.Tests;

public class DiagnosticsRedactionTests
{
    private const string FirstVin = "FAKEVN00000000001";
    private const string SecondVin = "FAKEVN00000000002";

    private static readonly DiagnosticsRedaction Redaction = new([(FirstVin, "ZZ-123-Z", "+440000000000"), (SecondVin, null, null)]);

    [Fact]
    public void Scrub_NamesEachKnownCarByItsPlaceInTheList()
    {
        Assert.Equal(
            "car-1 parked, car-2 drove",
            Redaction.Scrub($"{FirstVin} parked, {SecondVin} drove"));
    }

    // The logs already shorten a VIN to its last four characters; those still say which car.
    [Fact]
    public void Scrub_NamesAKnownCarFromTheShortenedVinTheLogsWrite()
    {
        Assert.Equal(
            "Telemetry from car-2 dropped",
            Redaction.Scrub($"Telemetry from {LogRedaction.Vin(SecondVin)} dropped"));
    }

    [Fact]
    public void Scrub_ShortenedVinOfTwoCarsAlike_SaysNotWhichOne()
    {
        var alike = new DiagnosticsRedaction([("FAKEVNA0000000001", null, null), ("FAKEVNB0000000001", null, null)]);

        Assert.Equal("car-? parked", alike.Scrub("***0001 parked"));
    }

    [Fact]
    public void Scrub_ReplacesAVinItDoesNotKnow()
    {
        Assert.Equal("Unknown car car-?", Redaction.Scrub("Unknown car FAKEVN00000000009"));
    }

    [Theory]
    [InlineData("Plate ZZ123Z looked up")]
    [InlineData("Plate ZZ-123-Z looked up")]
    [InlineData("Plate zz 123 z looked up")]
    public void Scrub_ReplacesTheKnownPlate_HoweverItIsWritten(string text)
    {
        Assert.Equal("Plate [plate] looked up", Redaction.Scrub(text));
    }

    [Theory]
    [InlineData("Sign-in for user@example.com", "Sign-in for [email]")]
    [InlineData("Sign-in for u***@example.com", "Sign-in for [email]")]
    public void Scrub_ReplacesEmailAddresses_AlsoTheShortenedForm(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    [Fact]
    public void Scrub_ReplacesTheAccountInAGatewayTopic()
    {
        Assert.Equal(
            "Message on saic/[account]/vehicles/car-1/drivetrain/soc",
            Redaction.Scrub($"Message on saic/user@example.com/vehicles/{FirstVin}/drivetrain/soc"));
    }

    // An MG account can be a phone number, which no rule for email addresses finds.
    [Fact]
    public void Scrub_ReplacesTheKnownMgAccount()
    {
        Assert.Equal("Account [account] is locked", Redaction.Scrub("Account +440000000000 is locked"));
    }

    [Theory]
    [InlineData("Failed login attempt from IP=192.0.2.15", "Failed login attempt from IP=[ip]")]
    [InlineData("Connection from 2001:db8::1 refused", "Connection from [ip] refused")]
    [InlineData("Connection from 2001:db8:0:0:0:0:0:1 refused", "Connection from [ip] refused")]
    [InlineData("Connection from ::1 refused", "Connection from ::1 refused")]
    [InlineData("Connection from 127.0.0.1 refused", "Connection from 127.0.0.1 refused")]
    public void Scrub_ReplacesIpAddresses(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    [Fact]
    public void Scrub_ReplacesTheHostAndQueryOfAUrl_KeepsItsPath()
    {
        Assert.Equal(
            "Dawarich at https://[host]/api/v1/points?[query] did not answer",
            Redaction.Scrub("Dawarich at https://user:pass@dawarich.example.org:8443/api/v1/points?api_key=secret did not answer"));
    }

    [Fact]
    public void Scrub_ScrubsAUrlsPathLikeAnyText()
    {
        Assert.Equal(
            "GET https://[host]/api/vehicles/car-1/status",
            Redaction.Scrub($"GET https://garage.example.org/api/vehicles/{FirstVin}/status"));
    }

    [Theory]
    [InlineData("at http://localhost:5173/src/App.vue:12:3")]
    [InlineData("at http://127.0.0.1:5000/api/health")]
    [InlineData("at http://[::1]:5000/api/health")]
    public void Scrub_KeepsLoopbackUrls(string text)
    {
        Assert.Equal(text, Redaction.Scrub(text));
    }

    [Theory]
    [InlineData(@"in C:\Users\someone\src\Repo.cs:line 26", @"in C:\Users\[user]\src\Repo.cs:line 26")]
    [InlineData("in /home/someone/src/Repo.cs:line 26", "in /home/[user]/src/Repo.cs:line 26")]
    public void Scrub_ReplacesTheAccountNameInAHomeFolder(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    [Theory]
    [InlineData("No such host is known. (dawarich.example.org:443)", "No such host is known. ([host]:443)")]
    [InlineData("Connection refused (valhalla.home.example.net:8002)", "Connection refused ([host]:8002)")]
    [InlineData("Error while connecting with host 'mqtt.example.org:1883'", "Error while connecting with host '[host]:1883'")]
    public void Scrub_ReplacesAHostNameBeforeAPort(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    // A compose service is the same on every install, and a script's line and column are not a port.
    [Theory]
    [InlineData("Connection refused (postgres:5432)")]
    [InlineData("Connection refused (localhost:1883)")]
    [InlineData("at main.js:1:200")]
    [InlineData("at http://localhost:5173/assets/index-abc123.js:12:3")]
    public void Scrub_KeepsHostsThatSayNothing(string text)
    {
        Assert.Equal(text, Redaction.Scrub(text));
    }

    [Theory]
    [InlineData(
        "OIDC sign-in denied for Jane Doe: groups [doe-family, admins] do not match OIDC_ALLOWED_GROUPS",
        "OIDC sign-in denied for [user]: groups [groups] do not match OIDC_ALLOWED_GROUPS")]
    [InlineData(
        "OIDC sign-in denied for j***@example.com: email is not in OIDC_ALLOWED_EMAILS",
        "OIDC sign-in denied for [user]: email is not in OIDC_ALLOWED_EMAILS")]
    [InlineData("OIDC sign-in for Jane Doe (no restrictions)", "OIDC sign-in for [user] (no restrictions)")]
    public void Scrub_ReplacesTheNameAndGroupsOfASingleSignIn(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    [Fact]
    public void Scrub_ReplacesCoordinates()
    {
        Assert.Equal("Parked at [coord], [coord]", Redaction.Scrub("Parked at 52.3702157, -4.8951679"));
    }

    // Each tile is half a degree, and the ones fetched lie along where the car drives.
    [Theory]
    [InlineData(
        "Failed to pre-cache Overpass service_area tile (82,-18) for car-1",
        "Failed to pre-cache Overpass service_area tile [tile] for car-1")]
    [InlineData(
        "On-demand Overpass fetch failed for speed_camera (-83,180)",
        "On-demand Overpass fetch failed for speed_camera [tile]")]
    [InlineData(
        "OCM backing off until 2026-11-27T19:00:00.0000000Z; charging tile (104, 9) left for later",
        "OCM backing off until 2026-11-27T19:00:00.0000000Z; charging tile [tile] left for later")]
    public void Scrub_ReplacesMapTiles(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    // The end of a sentence is not part of the number.
    [Theory]
    [InlineData("Refused by 192.0.2.15.", "Refused by [ip].")]
    [InlineData("Last seen at 52.3702157.", "Last seen at [coord].")]
    public void Scrub_ReplacesAnAddressOrPositionAtTheEndOfASentence(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    // How .NET writes the address of a connection that failed on looking up its name.
    [Fact]
    public void Scrub_ReplacesTheHostOfADnsEndPoint()
    {
        var endPoint = new System.Net.DnsEndPoint("mqtt.example.org", 1883);

        Assert.Equal(
            "Name or service not known Unspecified/[host]:1883",
            Redaction.Scrub($"Name or service not known {endPoint}"));
    }

    // Rounded to a tenth of a degree, so they do not look like a position, yet they lie around the car.
    [Fact]
    public void Scrub_ReplacesTheBoundsOfAMapArea()
    {
        Assert.Equal(
            "hit the 5000-row cap for source=osm poiType=parking bounds=[tile]-[tile]",
            Redaction.Scrub("hit the 5000-row cap for source=osm poiType=parking bounds=(52.3,-4.8)-(52.5,5)"));
    }

    // A zoom 14 tile is about two kilometres wide.
    [Theory]
    [InlineData(
        "AJAXError: Failed to fetch (0): https://tiles.example.org/planet/20261216_001001_pt/14/8415/5384.pbf",
        "AJAXError: Failed to fetch (0): https://[host]/planet/20261216_001001_pt/[tile].pbf")]
    [InlineData("https://tile.example.org/14/8415/5384.png failed", "https://[host]/[tile].png failed")]
    public void Scrub_ReplacesTheTileInAMapAddress(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    // Whoever made the token named it, often after a person or their phone.
    [Fact]
    public void Scrub_ReplacesTheNameOfAnApiToken()
    {
        Assert.Equal(
            "MCP tool get_trips for token [token] failed after 12 ms",
            Redaction.Scrub("MCP tool get_trips for token Jane's laptop failed after 12 ms"));
    }

    [Theory]
    [InlineData(
        "OIDC sign-in denied for Jane Doe (Janie): email is not in OIDC_ALLOWED_EMAILS",
        "OIDC sign-in denied for [user]: email is not in OIDC_ALLOWED_EMAILS")]
    [InlineData(
        "OIDC sign-in denied for Dr: Jane Doe: no 'groups' claim was returned by the provider (OIDC_ALLOWED_GROUPS requires one)",
        "OIDC sign-in denied for [user]: no 'groups' claim was returned by the provider (OIDC_ALLOWED_GROUPS requires one)")]
    [InlineData(
        "OIDC sign-in denied for Jane Doe: groups [[doe] family, admins] do not match OIDC_ALLOWED_GROUPS",
        "OIDC sign-in denied for [user]: groups [groups] do not match OIDC_ALLOWED_GROUPS")]
    public void Scrub_ReplacesTheWholeSignInName_WhateverIsInIt(string text, string expected)
    {
        Assert.Equal(expected, Redaction.Scrub(text));
    }

    // What a bug report is about stays readable: times, versions, ordinary numbers.
    [Theory]
    [InlineData("Gateway quiet since 10:30:38, retrying in 00:05:00")]
    [InlineData("Could not load Npgsql, Version=10.0.0.0, Culture=neutral")]
    [InlineData("SoC 81.5 % at 12.6 V, 3 commands queued")]
    [InlineData("GarageStack 0.19.1 on .NET 10.0.14")]
    [InlineData("HTTP GET /api/settings responded 500 in 1.0346 ms")]
    [InlineData(@"at GarageStack.Api.Services.PoiService.GetAsync() in /src/PoiService.cs:line 31")]
    [InlineData("Column \"Cost\" has type numeric(10,2)")]
    [InlineData("HTTP DELETE /api/vehicles/car-1/maintenance/12/log/3 responded 500")]
    public void Scrub_LeavesTextWithoutIdentifiersAlone(string text)
    {
        Assert.Equal(text, Redaction.Scrub(text));
    }

    [Fact]
    public void Scrub_NullAndEmptyStayAsTheyAre()
    {
        Assert.Null(Redaction.Scrub(null));
        Assert.Equal("", Redaction.Scrub(""));
    }
}

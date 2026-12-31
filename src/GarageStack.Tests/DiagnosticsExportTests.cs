using System.IO.Compression;
using System.Text.Json;
using GarageStack.Api.Services;
using GarageStack.Core.Configuration;
using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

public sealed class DiagnosticsExportTests : IDisposable
{
    private const string Vin = "FAKEVN00000000001";
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly string _logs = Directory.CreateTempSubdirectory("garagestack-diagnostics-").FullName;

    public void Dispose() => Directory.Delete(_logs, recursive: true);

    private sealed class FixedHealth : HealthCheckService
    {
        public override Task<HealthReport> CheckHealthAsync(
            Func<HealthCheckRegistration, bool>? predicate, CancellationToken cancellationToken = default) =>
            Task.FromResult(new HealthReport(
                new Dictionary<string, HealthReportEntry>
                {
                    ["database"] = new(HealthStatus.Healthy, null, TimeSpan.Zero, null, null),
                    ["mqtt"] = new(HealthStatus.Unhealthy, "No such host is known. (mqtt.example.org:1883)", TimeSpan.Zero, null, null),
                },
                TimeSpan.Zero));
    }

    private async Task<ZipArchive> WriteAsync(CancellationToken ct)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var car = new Vehicle
        {
            Vin = Vin,
            Model = "MG HS",
            Series = "AS33P S",
            SaicUser = "owner@example.com",
            LicensePlate = "ZZ123Z",
            ParkedLatitude = 52.3702157,
            ParkedLongitude = 4.8951679,
            ConfigJson = """{"hw_version":"AS33P S","BType":"1"}""",
        };
        db.Vehicles.Add(car);
        await db.SaveChangesAsync(ct);
        db.TelemetrySnapshots.AddRange(
            new TelemetrySnapshot { VehicleId = car.Id, RecordedAt = Now.UtcDateTime.AddDays(-10), MileageOfTheDay = 1 },
            new TelemetrySnapshot
            {
                VehicleId = car.Id,
                RecordedAt = Now.UtcDateTime.AddDays(-1),
                MileageOfTheDay = 2,
                Latitude = 52.3702157,
                Longitude = 4.8951679,
                Speed = 50,
            },
            new TelemetrySnapshot { VehicleId = car.Id, RecordedAt = Now.UtcDateTime.AddHours(-23), Latitude = 52.3702157, Longitude = 4.8951679 },
            new TelemetrySnapshot { VehicleId = car.Id, RecordedAt = Now.UtcDateTime.AddHours(-22), EngineRunning = true },
            new TelemetrySnapshot { VehicleId = car.Id, RecordedAt = Now.UtcDateTime.AddHours(-21), Latitude = 52.3802157, Longitude = 4.8951679 });
        await db.SaveChangesAsync(ct);
        var gatewaySignIn = new GatewaySignInMonitor(new RecordingHub(), NullLogger<GatewaySignInMonitor>.Instance);
        await gatewaySignIn.UpdateAsync(false, ct);

        var export = new DiagnosticsExport(
            new VehicleRepository(db),
            new TelemetryRepository(db),
            new FixedHealth(),
            gatewaySignIn,
            new DiagnosticsFeatures(false, new Dictionary<string, bool> { ["rdw"] = true }),
            new LogDirectories(new Dictionary<string, string?> { ["api"] = _logs, ["worker"] = null }),
            VehicleDefaults.Default with { Battery = new HvBatteryCapacity(70) },
            new FixedTimeProvider(Now));
        var target = new MemoryStream();
        await export.WriteAsync(target, ct);
        target.Position = 0;
        return new ZipArchive(target);
    }

    private static async Task<string> ReadAsync(ZipArchive zip, string name, CancellationToken ct)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return await reader.ReadToEndAsync(ct);
    }

    [Fact]
    public async Task Write_KeepsTheLastWeekOfWarnings_Scrubbed()
    {
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(_logs, "api-20261001.log"),
            "2026-10-01 10:00:00.000 +00:00 [ERR] Too old to matter\n", ct);
        await File.WriteAllTextAsync(Path.Combine(_logs, "api-20261016.log"), string.Join('\n',
            "2026-10-16 10:00:00.000 +00:00 [WRN] Failed login attempt from IP=192.0.2.15",
            "2026-10-16 10:01:00.000 +00:00 [INF] Just information",
            "2026-10-16 10:02:00.000 +00:00 [ERR] Telemetry for ***0001 failed",
            "System.InvalidOperationException: plate ZZ123Z unknown",
            ""), ct);

        using var zip = await WriteAsync(ct);
        var logs = await ReadAsync(zip, "logs.txt", ct);

        Assert.Contains("[Warning] api: Failed login attempt from IP=[ip]", logs);
        Assert.Contains("[Error] api: Telemetry for car-1 failed", logs);
        Assert.Contains("InvalidOperationException: plate [plate] unknown", logs);
        Assert.True(logs.IndexOf("Failed login", StringComparison.Ordinal) < logs.IndexOf("Telemetry for", StringComparison.Ordinal));
        Assert.DoesNotContain("Just information", logs);
        Assert.DoesNotContain("Too old", logs);
    }

    [Fact]
    public async Task Write_KeepsTheLastWeekOfReadings_WithoutWhereTheCarWas()
    {
        var ct = TestContext.Current.CancellationToken;

        using var zip = await WriteAsync(ct);
        var lines = (await ReadAsync(zip, "cars/car-1/telemetry.csv", ct)).TrimEnd().Split('\n');

        var header = lines[0].TrimEnd('\r').Split(',');
        Assert.DoesNotContain("Latitude", header);
        Assert.DoesNotContain("Longitude", header);
        Assert.DoesNotContain("Speed", header);
        Assert.DoesNotContain("VehicleId", header);
        Assert.Equal(5, lines.Length);
        Assert.Equal("2", lines[1].TrimEnd('\r').Split(',')[Array.IndexOf(header, "MileageOfTheDay")]);
    }

    // Enough to tell a car that sent no position, or kept sending the same one, while it drove.
    [Fact]
    public async Task Write_SaysWhichReadingsCameWithAPosition_NotWhichPosition()
    {
        var ct = TestContext.Current.CancellationToken;

        using var zip = await WriteAsync(ct);
        var lines = (await ReadAsync(zip, "cars/car-1/telemetry.csv", ct)).TrimEnd().Split('\n');

        Assert.Equal(["Position", "new", "same", "", "new"], lines.Select(l => l.TrimEnd('\r').Split(',')[^1]));
    }

    [Fact]
    public async Task Write_DescribesTheCarAndTheServer_WithoutIdentifiers()
    {
        var ct = TestContext.Current.CancellationToken;

        using var zip = await WriteAsync(ct);
        foreach (var entry in zip.Entries)
        {
            var text = await ReadAsync(zip, entry.FullName, ct);
            Assert.DoesNotContain(Vin, text);
            Assert.DoesNotContain("ZZ123Z", text);
            Assert.DoesNotContain("owner@example.com", text);
            Assert.DoesNotContain("52.37", text);
            Assert.DoesNotContain("52.38", text);
        }

        using var car = JsonDocument.Parse(await ReadAsync(zip, "cars/car-1/car.json", ct));
        Assert.Equal("phev", car.RootElement.GetProperty("vehicleType").GetString());
        Assert.Equal("AS33P S", car.RootElement.GetProperty("series").GetString());
        Assert.Equal("1", car.RootElement.GetProperty("configuration").GetProperty("BType").GetString());
        // Never set for the car, so HV_BATTERY_CAPACITY_KWH counts.
        Assert.Equal(JsonValueKind.Null, car.RootElement.GetProperty("hvBatteryCapacityKwhSetting").ValueKind);
        Assert.Equal(70, car.RootElement.GetProperty("hvBatteryCapacityKwh").GetDouble());

        using var diagnostics = JsonDocument.Parse(await ReadAsync(zip, "diagnostics.json", ct));
        var root = diagnostics.RootElement;
        var health = root.GetProperty("health");
        var mqtt = health.GetProperty("checks").GetProperty("mqtt");
        Assert.Equal("Unhealthy", mqtt.GetProperty("status").GetString());
        Assert.Equal("No such host is known. ([host]:1883)", mqtt.GetProperty("reason").GetString());
        Assert.False(health.GetProperty("gatewaySignedIn").GetBoolean());
        Assert.True(root.GetProperty("features").GetProperty("rdw").GetBoolean());
        Assert.False(root.GetProperty("demoMode").GetBoolean());
        Assert.Equal(1, root.GetProperty("cars").GetInt32());
        // No SWH code and nothing set: offered, and the zip says which of the two decided.
        Assert.Equal(JsonValueKind.Null, car.RootElement.GetProperty("hasSteeringWheelHeatingSetting").ValueKind);
        Assert.True(car.RootElement.GetProperty("hasSteeringWheelHeating").GetBoolean());
        Assert.Equal(JsonValueKind.Null, car.RootElement.GetProperty("hasSunroofSetting").ValueKind);
        Assert.True(car.RootElement.GetProperty("hasSunroof").GetBoolean());
        Assert.True(car.RootElement.GetProperty("canHeatBatteryNow").GetBoolean());
    }

    // Every telemetry column goes into a file meant for a public issue unless it is left out, so a
    // new one has to be added here, after deciding it does not say where the car was (if it does,
    // it belongs in DiagnosticsExport's LocationColumns instead).
    [Fact]
    public void TelemetryColumns_AreTheOnesCheckedToSayNothingAboutWhereTheCarWas()
    {
        string[] expected =
        [
            "Id", "RecordedAt", "FuelLevelPercent", "FuelRangeKm", "OdometerKm", "IsLocked", "EngineRunning",
            "ClimateOn", "ClimateMode", "DriverDoorOpen", "PassengerDoorOpen", "RearLeftDoorOpen",
            "RearRightDoorOpen", "TrunkOpen", "BonnetOpen", "DriverWindowOpen", "PassengerWindowOpen",
            "RearLeftWindowOpen", "RearRightWindowOpen", "BatteryVoltage", "InteriorTemperature",
            "ExteriorTemperature", "EvSocPercent", "ElectricRangeKm", "IsCharging", "SunRoofOpen",
            "TyrePressureFrontLeft", "TyrePressureFrontRight", "TyrePressureRearLeft", "TyrePressureRearRight",
            "MileageOfTheDay", "PowerUsageOfDay", "MileageSinceLastCharge", "HvVoltage", "HvCurrent", "HvPower",
            "HvSocKwh", "HvTotalCapacityKwh", "PowerUsageSinceLastCharge", "ChargerConnected", "HvBatteryActive",
            "LightsMainBeam", "LightsDippedBeam", "LightsSide", "RemoteTemperature", "HeatedSeatFrontLeft",
            "HeatedSeatFrontRight", "RearWindowDefroster", "SteeringWheelHeating", "IsAvailable",
            "LastVehicleStateAt", "LastChargeStateAt", "CurrentJourneyDistance", "ChargingType",
            "ChargingCableLock", "RemainingChargingTime", "BmsChargeStatus", "OnboardChargerPlugStatus",
            "OffboardChargerPlugStatus", "LastChargeEndingPower", "ChargingLastStartAt", "ChargingLastEndAt",
            "ChargingStopReason", "SocTargetPercent", "ChargeCurrentLimit", "ChargingScheduleMode",
            "ChargingScheduleStartTime", "ChargingScheduleEndTime", "ObcCurrent", "ObcVoltage",
            "ObcPowerSinglePhase", "ObcPowerThreePhase", "BatteryHeating", "BatteryHeatingScheduleMode",
            "BatteryHeatingScheduleStartTime",
        ];

        Assert.Equal(expected, DiagnosticsExport.TelemetryColumns.Select(c => c.Name));
    }
}

using GarageStack.Core.Models;
using GarageStack.Data;
using GarageStack.Worker.Mqtt;
using GarageStack.Worker.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace GarageStack.Tests;

/// <summary>The Worker asking the API for a command over PostgreSQL, and waiting for the car's answer.</summary>
public class VehicleCommandClientTests
{
    private const string Vin = "FAKEVN00000000001";
    private const string ClimateTopic = "climate/remoteClimateState";

    private readonly CommandAnswerWaiter _answers = new();
    private readonly RecordingLogger<VehicleCommandClient> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private VehicleCommandClient Client(Action<DbContextOptionsBuilder> database) => new(
        new ServiceCollection().AddDbContext<AppDbContext>(database).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        _answers, _logger);

    [Fact]
    public async Task TheRequest_GoesOutOverPostgres_AndTheCarsAnswerComesBack()
    {
        await using var database = await PostgresDatabase.CreateAsync(Ct);
        await using var api = new NpgsqlConnection(database.ConnectionString);
        await api.OpenAsync(Ct);
        await using (var listen = new NpgsqlCommand("LISTEN vehicle_command_requested", api))
            await listen.ExecuteNonQueryAsync(Ct);
        string? asked = null;
        api.Notification += (_, e) => asked = e.Payload;

        var sending = Client(o => o.UseNpgsql(database.ConnectionString)).SendAsync(Vin, "climate", "on", Ct);
        await api.WaitAsync(Ct);
        _answers.Complete(Vin, new GatewayCommandResult(ClimateTopic, false, "return code: 8, message: busy"));
        var answer = await sending;

        var request = VehicleCommandRequestPayload.FromJson(asked!)!;
        Assert.Equal((Vin, "climate", "on"), (request.Vin, request.Command, request.Value));
        Assert.Equal(new CommandAnswer(true, false, "return code: 8, message: busy"), answer);
        Assert.True(answer.CarBusy);
        Assert.DoesNotContain(_logger.Entries, e => e.Message.Contains(Vin) || e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task ACommandThatDoesNotExist_IsRefusedBeforeAnythingIsSent()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => Client(o => o.UseInMemoryDatabase("unused")).SendAsync(Vin, "self-destruct", "on", Ct));
        Assert.Empty(_logger.Entries);
    }
}

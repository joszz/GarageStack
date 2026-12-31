using System.Security.Cryptography;
using GarageStack.Core.Configuration;
using GarageStack.Core.Models;
using GarageStack.Worker.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

// FakeServiceScopeFactory lives in WorkerTestFakes.cs.
//
// Full delivery (dead-subscription pruning, pg_notify payload) needs a working
// AppDbContext + PushSubscriptions from the DI scope, which FakeServiceScopeFactory
// deliberately doesn't provide. These tests cover what's reachable without that.

public class PushSenderServiceTests
{
    private static WebPushChannel BuildChannel(string? publicKey = null, string? privateKey = null) =>
        new(
            NullLogger<WebPushChannel>.Instance,
            new FakeServiceScopeFactory(),
            new VapidOptions { PublicKey = publicKey, PrivateKey = privateKey },
            new FakeHttpClientFactory(new HttpClient()),
            WorkerLocalizer.Notifications());

    private static PushSenderService BuildService(params INotificationChannel[] channels) =>
        new(NullLogger<PushSenderService>.Instance, new FakeServiceScopeFactory(), channels, TimeProvider.System);

    private sealed class RecordingChannel(Exception? failure = null) : INotificationChannel
    {
        public List<OutgoingNotification> Delivered { get; } = [];

        public Task DeliverAsync(OutgoingNotification notification, CancellationToken ct)
        {
            if (failure is not null) throw failure;
            Delivered.Add(notification);
            return Task.CompletedTask;
        }
    }

    // VapidAuthentication validates key shape eagerly (65-byte uncompressed P-256 public
    // key, 32-byte private scalar), so "both keys set" needs a real - if freshly generated
    // and otherwise meaningless - key pair rather than placeholder strings.
    private static (string PublicKey, string PrivateKey) GenerateFakeVapidKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);
        var publicKeyBytes = new byte[65];
        publicKeyBytes[0] = 0x04;
        Buffer.BlockCopy(p.Q.X!, 0, publicKeyBytes, 1, 32);
        Buffer.BlockCopy(p.Q.Y!, 0, publicKeyBytes, 33, 32);
        return (Base64UrlEncode(publicKeyBytes), Base64UrlEncode(p.D!));
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [Fact]
    public void IsConfigured_NoVapidKeys_ReturnsFalse()
    {
        using var svc = BuildChannel();

        Assert.False(svc.IsConfigured);
    }

    [Fact]
    public void IsConfigured_BothKeysSet_ReturnsTrue()
    {
        var (publicKey, privateKey) = GenerateFakeVapidKeyPair();
        using var svc = BuildChannel(publicKey, privateKey);

        Assert.True(svc.IsConfigured);
    }

    [Fact]
    public async Task SendToAllAsync_NoVapidKeys_StillReachesTheOtherChannels()
    {
        using var push = BuildChannel();
        var other = new RecordingChannel();

        // The record-persist step fails silently here (FakeServiceScopeFactory resolves no real
        // AppDbContext), and that must not keep the notification in either.
        await BuildService(push, other).SendToAllAsync("Low tyre", "Front left", TestContext.Current.CancellationToken, NotificationCategories.LowTyre, 7);

        var delivered = Assert.Single(other.Delivered);
        Assert.Equal(("Low tyre", "Front left", NotificationCategories.LowTyre, 7),
            (delivered.Title, delivered.Body, delivered.Category, delivered.VehicleId));
        Assert.NotEqual(Guid.Empty, delivered.EventId);
    }

    [Fact]
    public async Task SendToAllAsync_AChannelThatFails_DoesNotKeepItFromTheOthers()
    {
        var other = new RecordingChannel();

        await BuildService(new RecordingChannel(new InvalidOperationException("down")), other)
            .SendToAllAsync("Test", "Body", TestContext.Current.CancellationToken);

        Assert.Single(other.Delivered);
    }

    private static Vehicle Car(int id, string vin, string? model) => new() { Id = id, Vin = vin, Model = model };

    [Fact]
    public void TitleWithCar_OneCar_LeavesTheTitleAlone()
    {
        var title = WebPushChannel.TitleWithCar("Engine started", [Car(1, "VIN00000000000001", "MG4")], 1);

        Assert.Equal("Engine started", title);
    }

    [Fact]
    public void TitleWithCar_SeveralCars_PutsTheCarInFront()
    {
        Vehicle[] cars = [Car(1, "VIN00000000000001", "MG HS"), Car(2, "VIN00000000000002", "MG4")];

        Assert.Equal("MG4 · Engine started", WebPushChannel.TitleWithCar("Engine started", cars, 2));
    }

    [Fact]
    public void TitleWithCar_SameModelTwice_AddsTheEndOfTheVin()
    {
        Vehicle[] cars = [Car(1, "VIN00000000AAAAAA", "MG4"), Car(2, "VIN00000000BBBBBB", "MG4")];

        Assert.Equal("MG4 (…BBBBBB) · Low tyre", WebPushChannel.TitleWithCar("Low tyre", cars, 2));
    }

    [Fact]
    public void TitleWithCar_ANameOfItsOwn_WinsOverTheModel()
    {
        var named = Car(1, "VIN00000000AAAAAA", "MG4 EV URBAN 2025 BLACK PEARL");
        named.Settings = new VehicleSettings { Name = "Urban" };
        Vehicle[] cars = [named, Car(2, "VIN00000000BBBBBB", "MG4 EV URBAN 2025 BLACK PEARL")];

        Assert.Equal("Urban · Low tyre", WebPushChannel.TitleWithCar("Low tyre", cars, 1));
        // The other one no longer shares its name, so it needs no VIN to be told apart.
        Assert.Equal("MG4 EV URBAN 2025 BLACK PEARL · Low tyre", WebPushChannel.TitleWithCar("Low tyre", cars, 2));
    }

    [Fact]
    public void TitleWithCar_NoCarOrUnknownCar_LeavesTheTitleAlone()
    {
        Vehicle[] cars = [Car(1, "VIN00000000000001", "MG HS"), Car(2, "VIN00000000000002", "MG4")];

        Assert.Equal("Update", WebPushChannel.TitleWithCar("Update", cars, null));
        Assert.Equal("Update", WebPushChannel.TitleWithCar("Update", cars, 9));
    }
}

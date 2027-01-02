using System.Collections.Concurrent;
using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Data.Repositories;

namespace GarageStack.Worker.Mqtt;

/// <summary>
/// Reads the gateway's Home Assistant discovery messages for the one thing GarageStack needs from
/// them: the hardware version (and model) of each car, which is how its drivetrain is detected.
/// </summary>
public sealed class HaDiscoveryHandler(ILogger logger, VehicleResolver vehicles) : IMqttMessageHandler
{
    // Per VIN, the hardware version and model last stored. The gateway announces every one of a
    // car's ~100 entities with the same device block, and does so again on each start and each
    // time Home Assistant comes online, so only a change is logged and written.
    private readonly ConcurrentDictionary<string, (string HwVersion, string? Model)> _stored = new();

    public async Task<bool> TryHandleAsync(MqttMessage message, CancellationToken ct)
    {
        if (!message.Topic.StartsWith("homeassistant/", StringComparison.OrdinalIgnoreCase))
            return false;

        await HandleAsync(message.Payload, ct);
        return true;
    }

    private async Task HandleAsync(string payload, CancellationToken ct)
    {
        if (!payload.Contains("hw_version") || !payload.Contains("identifiers"))
            return;

        if (ReadCar(payload) is not var (vin, hwVersion, model)) return;

        try
        {
            if (_stored.TryGetValue(vin, out var stored) && stored == (hwVersion, model)) return;

            logger.LogInformation("HA discovery - VIN={Vin} hw_version={HwVersion} model={Model}", LogRedaction.Vin(vin), hwVersion, model);

            using var resolved = await vehicles.ResolveAsync(vin, null, ct);
            await resolved.Vehicles.SetConfigValueAsync(resolved.VehicleId, "hw_version", hwVersion, ct);
            if (!string.IsNullOrWhiteSpace(model))
                await resolved.Vehicles.SetModelAsync(resolved.VehicleId, model, ct);
            // Only once written, so a failed write is tried again on the next announcement.
            _stored[vin] = (hwVersion, model);
        }
        catch (Exception ex) when (!PostgresErrors.IsNotReadyYet(ex))
        {
            logger.LogError(ex, "Failed to store the HA discovery details of VIN={Vin}", LogRedaction.Vin(vin));
        }
    }

    // Other devices announce themselves under homeassistant/ too (zigbee2mqtt, ESPHome), with
    // identifiers and versions of their own, which Home Assistant also takes as a number or a bare
    // text. Only a message shaped as the gateway's, with a car's VIN, is ours to read.
    private (string Vin, string HwVersion, string? Model)? ReadCar(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            if (Property(doc.RootElement, "device") is not { } device) return null;

            // VIN is the first string in the identifiers array
            var vin = Property(device, "identifiers") is { ValueKind: JsonValueKind.Array } identifiers
                ? identifiers.EnumerateArray().Select(id => Text(id)).FirstOrDefault(id => id is not null)
                : null;
            var hwVersion = Text(Property(device, "hw_version"));
            return VinFormat.IsValid(vin) && !string.IsNullOrWhiteSpace(hwVersion)
                ? (vin, hwVersion, Text(Property(device, "model")))
                : null;
        }
        catch (JsonException ex)
        {
            logger.LogDebug("Ignoring an HA discovery message that is not JSON: {Reason}", ex.Message);
            return null;
        }
    }

    private static JsonElement? Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
}

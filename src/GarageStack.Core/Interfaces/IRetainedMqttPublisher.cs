namespace GarageStack.Core.Interfaces;

/// <summary>
/// Publishes a message the broker keeps for whoever subscribes later, such as the refresh periods
/// GarageStack hands the SAIC gateway, which it reads again each time it starts. An empty payload
/// removes the retained message.
/// </summary>
public interface IRetainedMqttPublisher
{
    Task PublishRetainedAsync(string topic, string payload, CancellationToken ct = default);
}

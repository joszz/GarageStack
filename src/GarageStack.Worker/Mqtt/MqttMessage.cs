namespace GarageStack.Worker.Mqtt;

/// <summary>One MQTT message as the Worker received it, with its topic parsed once.</summary>
public sealed record MqttMessage(string Topic, string Payload, bool Retain)
{
    /// <summary>
    /// The account, VIN and subtopic of a saic/{user}/vehicles/{vin}/... topic, or null for any
    /// other topic (Home Assistant discovery, a malformed VIN).
    /// </summary>
    public ParsedSaicTopic? Vehicle { get; } = MqttTopicParser.TryParse(Topic, out var parsed) ? parsed : null;

    /// <summary>The account and subtopic of a saic/{user}/account/... topic, or null for any other topic.</summary>
    public ParsedAccountTopic? Account { get; } = MqttTopicParser.TryParseAccount(Topic, out var account) ? account : null;

    /// <summary>
    /// When the Worker received it. A message waits in the consumer's queue while the database is
    /// down, so the time it is handled can be minutes later; a reading is stored at this time.
    /// Null only for a message a test builds by hand, which is handled at once.
    /// </summary>
    public DateTime? ReceivedAt { get; init; }
}

/// <summary>
/// Deals with one kind of gateway message. <see cref="MqttConsumerService"/> offers every message
/// to its handlers in order, and the first one that claims it is the only one to see it.
/// </summary>
public interface IMqttMessageHandler
{
    /// <returns>True when the message was this handler's, whatever it then did with it.</returns>
    /// <remarks>
    /// A database that is not taking connections (<see cref="Data.Repositories.PostgresErrors.IsNotReadyYet"/>)
    /// is left to propagate: the consumer then keeps the message and tries it again once the
    /// database is back. Any other failure is the handler's to log.
    /// </remarks>
    Task<bool> TryHandleAsync(MqttMessage message, CancellationToken ct);
}

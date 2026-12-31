using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Signs a webhook, so the other end can tell it came from this GarageStack and was not changed or
/// sent again later: HMAC-SHA256 over the moment it was sent, a dot and the body, with the webhook's
/// own secret.
/// </summary>
public static class WebhookSignature
{
    public const string EventHeader = "X-GarageStack-Event";
    public const string TimestampHeader = "X-GarageStack-Timestamp";
    public const string SignatureHeader = "X-GarageStack-Signature";

    private const string SecretPrefix = "whsec_";

    public static string NewSecret() => SecretPrefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>The signature header's value, "sha256=" and the hash in hex.</summary>
    public static string Of(string secret, long unixSeconds, string body)
    {
        var signed = string.Create(CultureInfo.InvariantCulture, $"{unixSeconds}.{body}");
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(signed));
        return "sha256=" + Convert.ToHexStringLower(hash);
    }
}

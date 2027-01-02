using System.Buffers.Text;
using System.Security.Cryptography;

namespace GarageStack.Core.Models;

/// <summary>
/// The pair of keys GarageStack signs its push notifications with when the deployment sets none
/// (VAPID_PUBLIC_KEY and VAPID_PRIVATE_KEY). Made once, by the API, and kept in the database, where
/// the Worker finds it: every browser that switched push on did so against this very pair.
/// </summary>
public class PushKeyPair
{
    /// <summary>There is one pair per installation, so its row always has this id.</summary>
    public const int OnlyId = 1;

    /// <summary>A P-256 public key in base64url, the longer of the two.</summary>
    public const int KeyMaxLength = 100;

    public int Id { get; set; } = OnlyId;

    public string PublicKey { get; set; } = "";

    /// <summary>Never leaves the server: it is not exported, logged or sent to a browser.</summary>
    public string PrivateKey { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    /// <summary>A new pair, as Web Push wants it (RFC 8292): P-256, each half in base64url.</summary>
    public static PushKeyPair Create(DateTime now)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(includePrivateParameters: true);
        // The public half as an uncompressed point: 4, then X and Y.
        byte[] point = [4, .. parameters.Q.X!, .. parameters.Q.Y!];
        return new()
        {
            PublicKey = Base64Url.EncodeToString(point),
            PrivateKey = Base64Url.EncodeToString(parameters.D!),
            CreatedAt = now,
        };
    }
}

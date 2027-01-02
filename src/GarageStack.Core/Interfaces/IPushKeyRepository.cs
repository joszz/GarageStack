using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The push keys GarageStack made for itself, one pair for the whole installation.</summary>
public interface IPushKeyRepository
{
    /// <summary>The pair, or null while none was made.</summary>
    Task<PushKeyPair?> GetAsync(CancellationToken ct = default);

    /// <summary>Keeps <paramref name="pair"/>, unless there is one already: that one always stays.</summary>
    /// <returns>The pair that is kept.</returns>
    Task<PushKeyPair> AddIfNoneAsync(PushKeyPair pair, CancellationToken ct = default);
}

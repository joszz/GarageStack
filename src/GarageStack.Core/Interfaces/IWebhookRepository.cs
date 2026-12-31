using GarageStack.Core.Models;

namespace GarageStack.Core.Interfaces;

/// <summary>The addresses notifications are sent to, one list for the whole installation.</summary>
public interface IWebhookRepository
{
    /// <summary>All of them, in the order they were added.</summary>
    Task<IReadOnlyList<Webhook>> ListAsync(CancellationToken ct = default);

    Task<Webhook?> FindAsync(int id, CancellationToken ct = default);

    Task<int> CountAsync(CancellationToken ct = default);

    Task<Webhook> AddAsync(Webhook webhook, CancellationToken ct = default);

    /// <returns>The webhook as changed, or null when there is none with that id.</returns>
    Task<Webhook?> UpdateAsync(int id, Action<Webhook> change, CancellationToken ct = default);

    /// <returns>false when there is none with that id.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
}

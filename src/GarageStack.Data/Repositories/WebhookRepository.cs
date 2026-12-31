using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace GarageStack.Data.Repositories;

public class WebhookRepository(AppDbContext db) : IWebhookRepository
{
    public async Task<IReadOnlyList<Webhook>> ListAsync(CancellationToken ct = default) =>
        await db.Webhooks.AsNoTracking().OrderBy(w => w.Id).ToListAsync(ct);

    public Task<Webhook?> FindAsync(int id, CancellationToken ct = default) =>
        db.Webhooks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);

    public Task<int> CountAsync(CancellationToken ct = default) => db.Webhooks.CountAsync(ct);

    public async Task<Webhook> AddAsync(Webhook webhook, CancellationToken ct = default)
    {
        db.Webhooks.Add(webhook);
        await db.SaveChangesAsync(ct);
        return webhook;
    }

    public async Task<Webhook?> UpdateAsync(int id, Action<Webhook> change, CancellationToken ct = default)
    {
        var webhook = await db.Webhooks.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (webhook is null) return null;

        change(webhook);
        await db.SaveChangesAsync(ct);
        return webhook;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        var webhook = await db.Webhooks.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (webhook is null) return false;

        db.Webhooks.Remove(webhook);
        await db.SaveChangesAsync(ct);
        return true;
    }
}

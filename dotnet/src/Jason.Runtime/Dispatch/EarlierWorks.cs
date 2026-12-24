using Jason.Contracts.Api;
using Jason.Contracts.Execution;
using Jason.Runtime.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Dispatch;

/// <summary>
/// What a role's later run is told its item's earlier runs created, composed at the claim from rows: the items whose creator
/// is one of the item's own earlier attempts, the newest first. The attempt is the creator the row keeps from its create, so
/// nothing new is stored and nothing is inferred: an item made in another name than the attempt's is not among them, and
/// neither is what the created items went on to create themselves.
/// </summary>
public static class EarlierWorks
{
    public static async Task<EarlierWork?> ForClaimAsync(JasonDbContext db, WorkItem item, Attempt attempt, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(attempt);
        if (item.Kind != WorkItemKind.AiRole)
        {
            return null;
        }

        var earlier = item.Attempts.Where(a => a != attempt).Select(a => a.PublicId).ToList();
        if (earlier.Count == 0)
        {
            return null;
        }

        // A run creates only after its own item exists, so the read starts at the item's row and does without an index on
        // who created what. The cost is a walk over every item of the installation made since, inside the claim's write
        // transaction: some 20 ms over 20,000 rows and under half a second over 100,000 with large contexts, paid by a
        // role's later runs alone.
        var created = db.WorkItems
            .AsNoTracking()
            .Where(w => w.Id > item.Id && w.CreatedByType == ActorType.Attempt && w.CreatedById != null && earlier.Contains(w.CreatedById));
        var rows = await created
            .OrderByDescending(w => w.Id)
            .Take(EarlierWork.MaxItems)
            .Select(w => new
            {
                w.PublicId,
                w.Kind,
                w.Role,
                w.Operation,
                Contact = w.Contact == null ? null : w.Contact.PublicId,
                w.Status,
                w.LastError,
                w.IdempotencyKey,
                w.CreatedAt,
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var total = rows.Count < EarlierWork.MaxItems ? rows.Count : await created.CountAsync(ct).ConfigureAwait(false);

        return new EarlierWork(
            [.. rows.Select(w => new EarlierWorkItem(
                w.PublicId,
                w.Kind,
                w.Role,
                w.Operation,
                w.Contact,
                w.Status,
                w.LastError?.Code,
                w.IdempotencyKey,
                new DateTimeOffset(DateTime.SpecifyKind(w.CreatedAt, DateTimeKind.Utc))))],
            total - rows.Count);
    }
}

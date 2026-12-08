using Open_Stream.Models;
using Open_Stream.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Open_Stream.Services;

internal static class AccountLibrarySync
{
    private static readonly SemaphoreSlim SyncGate = new(1);

    /// <summary>
    /// Synchronize the account collection with the remote service.
    /// </summary>
    public static async Task SyncAsync(StremioAccountClient client, string accountId, string authKey,
        CancellationToken cancellationToken = default)
    {
        await SyncGate.WaitAsync(cancellationToken);
        try
        {
            var remote = await client.GetLibraryAsync(authKey, cancellationToken);
            var items = remote.Where(item => !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.MaxBy(item => item.ModifiedAt)!,
                    StringComparer.OrdinalIgnoreCase);

            var pending = PrototypeSettings.ReadAccountLibrary(accountId).Pending;
            var changes = new List<StremioLibraryItem>();
            var now = DateTimeOffset.UtcNow;
            foreach (var edit in pending)
            {
                var item = edit.Item;
                items.TryGetValue(item.Id, out var previous);
                if (edit.Removed ? previous is null || previous.Removed : previous is { Removed: false, Temp: false })
                    continue;

                var updated = new StremioLibraryItem
                {
                    Id = item.Id, Name = item.Name, Type = item.Type, Poster = item.Poster,
                    Removed = edit.Removed, Temp = false,
                    CreatedAt = previous?.CreatedAt ?? now, ModifiedAt = now,
                    State = previous?.State ?? new StremioLibraryItemState(),
                    PosterShape = previous?.PosterShape ?? "poster", BehaviorHints = previous?.BehaviorHints
                };
                changes.Add(updated);
                items[item.Id] = updated;
            }

            await client.PutLibraryChangesAsync(authKey, changes, cancellationToken);

            // The library can be edited while the network request is in flight.
            // Acknowledge only the revisions included in this request.
            var latest = PrototypeSettings.ReadAccountLibrary(accountId);
            var acknowledged = pending.Select(edit => edit.Revision).ToHashSet();
            latest.Pending.RemoveAll(edit => acknowledged.Contains(edit.Revision));
            latest.Items = items.Values.Where(item => !item.Removed && !item.Temp)
                .OrderByDescending(item => item.ModifiedAt)
                .Select(item => new MetaItem
                {
                    Id = item.Id, Name = item.Name, Type = item.Type, Poster = item.Poster
                }).ToList();
            PrototypeSettings.SaveAccountLibrary(accountId, latest);
        }
        finally
        {
            SyncGate.Release();
        }
    }
}

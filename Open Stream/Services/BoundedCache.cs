using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.Activation;
using Windows.Storage;
using Windows.System.Profile;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Open_Stream.Services;

// UI-thread-owned cache; callers must serialize access.
internal sealed class BoundedCache<TKey, TValue> where TKey : notnull
{
    private readonly int _capacity;
    private readonly TimeSpan _lifetime;
    private readonly Dictionary<TKey, (TValue Value, DateTimeOffset Expires, LinkedListNode<TKey> Node)> _entries = new();
    private readonly LinkedList<TKey> _recency = new();
    private readonly Func<DateTimeOffset> _now;

    /// <summary>
    /// Initialize a cache with a capacity, expiration lifetime and optional clock.
    /// </summary>
    internal BoundedCache(int capacity, TimeSpan lifetime, Func<DateTimeOffset>? now = null)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (lifetime <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(lifetime));
        _capacity = capacity;
        _lifetime = lifetime;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Attempt to retrieve a valid cached value.
    /// </summary>
    internal bool TryGetValue(TKey key, out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            _recency.Remove(entry.Node);
            if (entry.Expires > _now())
            {
                _recency.AddLast(entry.Node);
                value = entry.Value;
                return true;
            }
            _entries.Remove(key);
        }
        value = default!;
        return false;
    }

    /// <summary>
    /// Store a value in the cache.
    /// </summary>
    internal void Set(TKey key, TValue value)
    {
        if (_entries.Remove(key, out var old)) _recency.Remove(old.Node);
        _entries[key] = (value, _now().Add(_lifetime), _recency.AddLast(key));
        while (_entries.Count > _capacity && _recency.First is { } oldest)
        {
            _entries.Remove(oldest.Value);
            _recency.RemoveFirst();
        }
    }
}

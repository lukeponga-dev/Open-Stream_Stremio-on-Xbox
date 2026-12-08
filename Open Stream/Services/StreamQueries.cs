using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Open_Stream.Models;

namespace Open_Stream.Services;

internal static class EpisodeIdentity
{
    /// <summary>
    /// Attempt to extract season and episode numbers from a video identifier.
    /// </summary>
    internal static bool TryParse(string parent, string? id, out int season, out int episode)
    {
        season = episode = 0;
        var parts = id?.Split(':');
        return parts is { Length: 3 } && parts[0] == parent &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out season) &&
            int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out episode);
    }

    /// <summary>
    /// Resolve the supplied input to the corresponding identifier or playback resolution.
    /// </summary>
    internal static string? Resolve(string parent, VideoItem? video)
    {
        if (video is null || string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(video.Id)) return null;
        if (!parent.StartsWith("tt", StringComparison.Ordinal) || parent.Length < 3 ||
            parent.AsSpan(2).ContainsAnyExceptInRange('0', '9'))
            return video.Id; // Other catalog namespaces own their opaque video IDs.

        if (!TryParse(parent, video.Id, out var season, out var episode) ||
            video.Season is int s && s != season || video.Episode is int e && e != episode ||
            episode == 0 && (video.Episode != 0 || video.Season != season))
            return null;
        return video.Id;
    }
}

internal enum ProviderStatus { Success, TimedOut, Failed }

internal sealed record ProviderResult(string VideoId, IReadOnlyList<StreamItem> Streams, ProviderStatus Status);

internal static class StreamQueries
{
    /// <summary>
    /// Query providers asynchronously and yield individual provider results.
    /// </summary>
    internal static async IAsyncEnumerable<ProviderResult> FetchAsync(
        IEnumerable<AddonEndpoint> addons, string? videoId,
        Func<AddonEndpoint, string, CancellationToken, Task<IReadOnlyList<StreamItem>>> fetch,
        TimeSpan timeout, [EnumeratorCancellation] CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(videoId)) yield break;
        token.ThrowIfCancellationRequested();
        var pending = addons.Select(QueryAsync).ToList();
        while (pending.Count > 0)
        {
            var next = await Task.WhenAny(pending).WaitAsync(token);
            pending.Remove(next);
            var result = await next;
            token.ThrowIfCancellationRequested();
            yield return result;
        }

        async Task<ProviderResult> QueryAsync(AddonEndpoint addon)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(timeout);
            try
            {
                var streams = await fetch(addon, videoId, deadline.Token).WaitAsync(deadline.Token);
                return new(videoId, streams, ProviderStatus.Success);
            }
            catch (OperationCanceledException)
            {
                return new(videoId, [], ProviderStatus.TimedOut);
            }
            catch (Exception)
            {
                return new(videoId, [], ProviderStatus.Failed);
            }
        }
    }
}

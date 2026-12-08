using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Open_Stream.Models;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Open_Stream.Services;

/// <summary>Communicates with a configured Stremio Streaming Server to prepare torrent playback URLs.</summary>
/// <remarks>This client deliberately separates server availability checks from the longer torrent preparation operation.</remarks>
public sealed class StremioStreamingServiceClient
{
    // Redirects are inspected explicitly when the service returns the prepared
    // playback URL, so automatic redirect following must remain disabled.
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        // Connection checks and torrent preparation have different time limits.
        // Individual operations apply bounded cancellation tokens below.
        Timeout = Timeout.InfiniteTimeSpan
    };
    // Preparing a torrent is expensive. Reuse its playback URL briefly, keyed by
    // server, hash, and selected file, while keeping the cache process-local.
    private static readonly ConcurrentDictionary<string, (Uri PlaybackUri, DateTimeOffset Expires)> PreparedTorrentCache = new();

    /// <summary>
    /// Test asynchronously.
    /// </summary>
    public async Task<string> TestAsync(Uri serviceUrl, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        using var response = await Http.GetAsync(new Uri(Normalize(serviceUrl), "settings"), timeout.Token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Stremio Service returned HTTP {(int)response.StatusCode}.");
        using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var settings = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        var values = settings.RootElement;
        if (values.ValueKind == JsonValueKind.Object && values.TryGetProperty("values", out var nested)) values = nested;
        if (values.ValueKind != JsonValueKind.Object ||
            !values.TryGetProperty("serverVersion", out var version) ||
            version.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(version.GetString()))
            throw new InvalidDataException("This address did not return Stremio server settings. Check the address and port.");
        return version.GetString()!;
    }

    /// <summary>
    /// Resolve a torrent stream through the configured playback service.
    /// </summary>
    public async Task<Uri> ResolveTorrentAsync(Uri serviceUrl, StreamItem stream,
        CancellationToken cancellationToken = default)
    {
        var infoHash = GetInfoHash(stream);
        if (string.IsNullOrWhiteSpace(infoHash) ||
            (infoHash.Length != 40 && infoHash.Length != 64) ||
            infoHash.Any(character => !Uri.IsHexDigit(character)))
            throw new InvalidDataException("The add-on returned an invalid torrent info hash.");

        var root = Normalize(serviceUrl);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        var operationToken = timeout.Token;
        var fileIndex = stream.FileIndex ?? -1;
        var cacheKey = $"{root.AbsoluteUri}|{infoHash}|{fileIndex}";
        if (PreparedTorrentCache.TryGetValue(cacheKey, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            DiagnosticsService.Current.Info("streaming-service", "Reusing prepared torrent URL");
            return cached.PlaybackUri;
        }

        var sources = new List<string>();
        foreach (var encodedSource in stream.Sources.Concat(stream.Announce).Where(value => !string.IsNullOrWhiteSpace(value)))
        {
            AddPeerSource(sources, encodedSource);
        }
        foreach (var tracker in GetMagnetTrackers(GetTorrentUri(stream))) AddPeerSource(sources, tracker);

        // Match Stremio's direct route when the add-on already selected a file
        // and supplied no peer overrides. Let the server use its default discovery.
        if (fileIndex >= 0 && sources.Count == 0)
            return new Uri(root, $"{infoHash}/{fileIndex}");

        using var guess = JsonDocument.Parse(fileIndex >= 0 ? "false" : "{}");

        var request = new StremioTorrentCreateRequest
        {
            Torrent = new StremioTorrentIdentity { InfoHash = infoHash },
            GuessFileIdx = guess.RootElement.Clone(),
            PeerSearch = sources.Count == 0 ? null : new StremioPeerSearch
            {
                Sources = new[] { $"dht:{infoHash}" }.Concat(sources).Distinct(StringComparer.Ordinal).ToList()
            },
            FileMustInclude = string.IsNullOrWhiteSpace(stream.FileMustInclude)
                ? null
                : new List<string> { stream.FileMustInclude.Trim() }
        };
        var json = JsonSerializer.Serialize(request, StremioJsonContext.Default.StremioTorrentCreateRequest);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var timer = Stopwatch.StartNew();
        HttpResponseMessage response;
        try
        {
            response = await Http.PostAsync(new Uri(root, $"{infoHash}/create"), content, operationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The server did not return torrent metadata within two minutes. Its API can be online while peer discovery is stalled. Try another source or a server with working torrent connectivity.");
        }
        int? guessedFileIndex;
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Stremio Service could not prepare the stream (HTTP {(int)response.StatusCode}).");
            guessedFileIndex = await ReadGuessedFileIndexAsync(response, operationToken);
        }

        var selectedFileIndex = fileIndex >= 0 ? fileIndex : guessedFileIndex ?? -1;
        DiagnosticsService.Current.Info("streaming-service",
            selectedFileIndex >= 0
                ? $"Torrent metadata selected file index {selectedFileIndex}"
                : "Torrent metadata did not select a file; asking the service to guess");

        // Use the public HTTP stream route directly. The official server's
        // external=1 response can advertise its container/LAN HTTPS endpoint;
        // that redirect is not reachable through Render's public TLS edge.
        // The selected file index is already known from the create response, so
        // no redirect is needed for remote playback.
        var trackerQuery = sources.Count == 0 ? "" : "?" + string.Join("&",
            sources.Distinct(StringComparer.Ordinal).Select(source => "tr=" + Uri.EscapeDataString(source)));
        var playbackUri = new Uri(root, $"{infoHash}/{selectedFileIndex}{trackerQuery}");
        PreparedTorrentCache[cacheKey] = (playbackUri, DateTimeOffset.UtcNow.AddMinutes(15));
        DiagnosticsService.Current.Info("streaming-service", $"Torrent prepared in {timer.ElapsedMilliseconds} ms");
        return playbackUri;
    }

    /// <summary>
    /// Read guessed file index asynchronously.
    /// </summary>
    private static async Task<int?> ReadGuessedFileIndexAsync(HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength == 0) return null;
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("guessedFileIdx", out var value)) return null;
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var index) && index >= 0
                ? index
                : null;
        }
        catch (JsonException)
        {
            // Some compatible services return an empty/non-JSON create response.
            // The stream endpoint can still select a file with -1.
            return null;
        }
    }

    /// <summary>
    /// Normalize.
    /// </summary>
    private static Uri Normalize(Uri value)
    {
        if (value.Scheme != Uri.UriSchemeHttp && value.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("The Stremio Service URL must use HTTP or HTTPS.", nameof(value));
        return new Uri(value.AbsoluteUri.TrimEnd('/') + "/");
    }

    /// <summary>
    /// Get info hash.
    /// </summary>
    private static string? GetInfoHash(StreamItem stream)
    {
        var value = stream.InfoHash?.Trim();
        if (string.IsNullOrWhiteSpace(value) && Uri.TryCreate(GetTorrentUri(stream), UriKind.Absolute, out var magnetUri) &&
            string.Equals(magnetUri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase))
        {
            var hashValue = GetMagnetValues(magnetUri).FirstOrDefault(pair =>
                pair.Key.Equals("xt", StringComparison.OrdinalIgnoreCase) &&
                pair.Value.StartsWith("urn:btih:", StringComparison.OrdinalIgnoreCase)).Value;
            if (!string.IsNullOrWhiteSpace(hashValue)) value = hashValue["urn:btih:".Length..];
        }
        return value?.ToLowerInvariant();
    }

    /// <summary>
    /// Get magnet trackers.
    /// </summary>
    private static IEnumerable<string> GetMagnetTrackers(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var magnetUri) ||
            !string.Equals(magnetUri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase)) return Array.Empty<string>();
        return GetMagnetValues(magnetUri).Where(pair => pair.Key.Equals("tr", StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Value);
    }

    /// <summary>
    /// Get torrent uri.
    /// </summary>
    private static string? GetTorrentUri(StreamItem stream) =>
        string.IsNullOrWhiteSpace(stream.Url) ? stream.ExternalUrl : stream.Url;

    private static IEnumerable<KeyValuePair<string, string>> GetMagnetValues(Uri magnetUri) =>
        magnetUri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            var separator = part.IndexOf('=');
            var key = separator < 0 ? part : part[..separator];
            var value = separator < 0 ? "" : part[(separator + 1)..];
            return new KeyValuePair<string, string>(Uri.UnescapeDataString(key), Uri.UnescapeDataString(value));
        });

    /// <summary>
    /// Add peer source.
    /// </summary>
    private static void AddPeerSource(ICollection<string> sources, string value)
    {
        var source = Uri.UnescapeDataString(value.Trim());
        if (string.IsNullOrWhiteSpace(source)) return;
        if (source.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)) return;
        sources.Add(source.StartsWith("dht:", StringComparison.OrdinalIgnoreCase) ||
                    source.StartsWith("tracker:", StringComparison.OrdinalIgnoreCase)
            ? source
            : "tracker:" + source);
    }

}

using System.Text.Json;
using Open_Stream.Models;
using Windows.Storage;
using System;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.Activation;
using Windows.Storage;
using Windows.System.Profile;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using System.Collections.Generic;
using System.Linq;
namespace Open_Stream.Services;

public static class PrototypeSettings
{
    public const string DefaultStreamingServiceUrl = "https://watchstream-stremio-server.onrender.com/";
    private const string PreviousHostedStreamingServiceUrl = "https://watchstream-stremio-server.onrender.com/";
    private const string LegacyStreamingServiceUrl = "http://192.168.1.103:32768/";
    private const string StreamAddonsKey = "StreamAddons";
    private const string LibraryKey = "Library";
    public static string? ActiveAccountId { get; set; }
    private const string RemovedAddonUrlsKey = "RemovedAddonUrls";
    private const string StreamingServiceUrlKey = "StreamingServiceUrl";
    private const string PosterAnimationsKey = "PosterAnimations";
    private const string StreamingCacheKey = "StreamingCache";
    private const string LocalFilesAddonKey = "LocalFilesAddon";
    private const string RemoteHttpsKey = "RemoteHttps";
    private const string TorrentProfileKey = "TorrentProfile";

    /// <summary>
    /// Get selected episode.
    /// </summary>
    public static string? GetSelectedEpisode(string seriesId) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("Episode:" + seriesId, null)] as string;

    /// <summary>
    /// Save selected episode.
    /// </summary>
    public static void SaveSelectedEpisode(string seriesId, string videoId) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("Episode:" + seriesId, null)] = videoId;

    /// <summary>
    /// Get streaming cache.
    /// </summary>
    public static string GetStreamingCache() =>
        ApplicationData.Current.LocalSettings.Values[StreamingCacheKey] as string ?? "2GB";

    /// <summary>
    /// Set streaming cache.
    /// </summary>
    public static void SetStreamingCache(string value) =>
        ApplicationData.Current.LocalSettings.Values[StreamingCacheKey] = value;

    /// <summary>
    /// Get local files addon enabled.
    /// </summary>
    public static bool GetLocalFilesAddonEnabled() =>
        ApplicationData.Current.LocalSettings.Values[LocalFilesAddonKey] as bool? ?? false;

    /// <summary>
    /// Set local files addon enabled.
    /// </summary>
    public static void SetLocalFilesAddonEnabled(bool enabled) =>
        ApplicationData.Current.LocalSettings.Values[LocalFilesAddonKey] = enabled;

    /// <summary>
    /// Get remote https mode.
    /// </summary>
    public static string GetRemoteHttpsMode() =>
        ApplicationData.Current.LocalSettings.Values[RemoteHttpsKey] as string ?? "Disabled";

    /// <summary>
    /// Set remote https mode.
    /// </summary>
    public static void SetRemoteHttpsMode(string value) =>
        ApplicationData.Current.LocalSettings.Values[RemoteHttpsKey] = value;

    /// <summary>
    /// Get torrent profile.
    /// </summary>
    public static string GetTorrentProfile() =>
        ApplicationData.Current.LocalSettings.Values[TorrentProfileKey] as string ?? "Default";

    /// <summary>
    /// Set torrent profile.
    /// </summary>
    public static void SetTorrentProfile(string value) =>
        ApplicationData.Current.LocalSettings.Values[TorrentProfileKey] = value;

    /// <summary>
    /// Get poster animations enabled.
    /// </summary>
    public static bool GetPosterAnimationsEnabled() =>
        ApplicationData.Current.LocalSettings.Values[PosterAnimationsKey] as bool? ?? true;

    /// <summary>
    /// Set poster animations enabled.
    /// </summary>
    public static void SetPosterAnimationsEnabled(bool enabled) =>
        ApplicationData.Current.LocalSettings.Values[PosterAnimationsKey] = enabled;
    private const string ProfileEmailKey = "ProfileEmail";
    private const string ProfileIdKey = "ProfileId";
    private const string ProfileAvatarKey = "ProfileAvatar";
    private const string ProfileAddonCountKey = "ProfileAddonCount";

    /// <summary>
    /// Get profile cache.
    /// </summary>
    public static AccountProfileCache? GetProfileCache()
    {
        var email = ApplicationData.Current.LocalSettings.Values[ProfileEmailKey] as string;
        if (string.IsNullOrWhiteSpace(email)) return null;
        var id = ApplicationData.Current.LocalSettings.Values[ProfileIdKey] as string ?? "";
        var avatar = ApplicationData.Current.LocalSettings.Values[ProfileAvatarKey] as string;
        var count = ApplicationData.Current.LocalSettings.Values[ProfileAddonCountKey] as int? ?? 0;
        return new AccountProfileCache(email, id, avatar, count);
    }

    /// <summary>
    /// Save profile cache.
    /// </summary>
    public static void SaveProfileCache(AccountProfileCache profile)
    {
        ApplicationData.Current.LocalSettings.Values[ProfileEmailKey] = profile.Email;
        ApplicationData.Current.LocalSettings.Values[ProfileIdKey] = profile.Id;
        ApplicationData.Current.LocalSettings.Values[ProfileAvatarKey] = profile.Avatar ?? "";
        ApplicationData.Current.LocalSettings.Values[ProfileAddonCountKey] = profile.AddonCount;
    }

    /// <summary>
    /// Clear profile cache.
    /// </summary>
    public static void ClearProfileCache()
    {
        foreach (var key in new[] { ProfileEmailKey, ProfileIdKey, ProfileAvatarKey, ProfileAddonCountKey })
            ApplicationData.Current.LocalSettings.Values.Remove(key);
    }

    /// <summary>
    /// Account prefix.
    /// </summary>
    private static string AccountPrefix(string? accountId) =>
        accountId is null ? "" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(accountId))) + "-";

    /// <summary>
    /// Account key.
    /// </summary>
    private static string AccountKey(string key, string? accountId) =>
        AccountPrefix(accountId ?? ActiveAccountId) + key;

    /// <summary>
    /// Get stream addons.
    /// </summary>
    public static IReadOnlyList<AddonEndpoint> GetStreamAddons(string? accountId = null)
    {
        var raw = ApplicationData.Current.LocalSettings.Values[AccountKey(StreamAddonsKey, accountId)] as string;
        return ParseStreamAddons(raw);
    }

    /// <summary>
    /// Parse stream addons.
    /// </summary>
    public static IReadOnlyList<AddonEndpoint> ParseStreamAddons(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<AddonEndpoint>();

        return raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => Uri.TryCreate(line, UriKind.Absolute, out var uri) &&
                           uri.Scheme == Uri.UriSchemeHttps)
            .Select((line, index) => new AddonEndpoint($"Configured add-on {index + 1}", new Uri(line)))
            .ToList();
    }

    /// <summary>
    /// Get stream addon text.
    /// </summary>
    public static string GetStreamAddonText(string? accountId = null) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey(StreamAddonsKey, accountId)] as string ?? "";

    /// <summary>
    /// Set stream addon text.
    /// </summary>
    public static void SetStreamAddonText(string value, string? accountId = null) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey(StreamAddonsKey, accountId)] = value.Trim();

    /// <summary>
    /// Set stream addons.
    /// </summary>
    public static void SetStreamAddons(IEnumerable<AddonEndpoint> addons, string? accountId = null) =>
        SetStreamAddonText(string.Join(Environment.NewLine, addons.Select(addon => addon.ManifestUri.AbsoluteUri)), accountId);

    /// <summary>
    /// Get removed addon urls.
    /// </summary>
    public static HashSet<string> GetRemovedAddonUrls(string? accountId = null)
    {
        var raw = ApplicationData.Current.LocalSettings.Values[AccountKey(RemovedAddonUrlsKey, accountId)] as string;
        if (string.IsNullOrWhiteSpace(raw)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return (JsonSerializer.Deserialize(raw, StremioJsonContext.Default.ListString) ?? new List<string>())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>
    /// Mark addon removed.
    /// </summary>
    public static void MarkAddonRemoved(string url, string? accountId = null)
    {
        var removed = GetRemovedAddonUrls(accountId);
        removed.Add(url.TrimEnd('/'));
        ApplicationData.Current.LocalSettings.Values[AccountKey(RemovedAddonUrlsKey, accountId)] =
            JsonSerializer.Serialize(removed.ToList(), StremioJsonContext.Default.ListString);
    }

    /// <summary>
    /// Clear removed addon.
    /// </summary>
    public static void ClearRemovedAddon(string url, string? accountId = null)
    {
        var removed = GetRemovedAddonUrls(accountId);
        removed.Remove(url.TrimEnd('/'));
        ApplicationData.Current.LocalSettings.Values[AccountKey(RemovedAddonUrlsKey, accountId)] =
            JsonSerializer.Serialize(removed.ToList(), StremioJsonContext.Default.ListString);
    }

    /// <summary>
    /// Clear removed addons.
    /// </summary>
    public static void ClearRemovedAddons(string accountId) =>
        ApplicationData.Current.LocalSettings.Values.Remove(AccountKey(RemovedAddonUrlsKey, accountId));

    /// <summary>
    /// Get streaming service url text.
    /// </summary>
    public static string GetStreamingServiceUrlText()
    {
        var saved = ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] as string;
        if (saved is null) return DefaultStreamingServiceUrl;

        // Migrate previous defaults while preserving custom servers and an explicit disconnect.
        var normalized = saved.Trim().TrimEnd('/') + "/";
        if (string.Equals(normalized, LegacyStreamingServiceUrl, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, PreviousHostedStreamingServiceUrl, StringComparison.OrdinalIgnoreCase))
        {
            ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] = DefaultStreamingServiceUrl;
            return DefaultStreamingServiceUrl;
        }

        return saved;
    }

    /// <summary>
    /// Get streaming service url.
    /// </summary>
    public static Uri? GetStreamingServiceUrl()
    {
        var value = GetStreamingServiceUrlText().Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return null;
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    /// <summary>
    /// Set streaming service url.
    /// </summary>
    public static void SetStreamingServiceUrl(Uri uri) =>
        ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] = uri.AbsoluteUri.TrimEnd('/') + "/";

    /// <summary>
    /// Clear streaming service url.
    /// </summary>
    public static void ClearStreamingServiceUrl() =>
        ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] = "";

    /// <summary>
    /// Library file path.
    /// </summary>
    private static string LibraryFilePath(string fileName) =>
        System.IO.Path.Combine(ApplicationData.Current.LocalFolder.Path, fileName);

    /// <summary>
    /// Read library file.
    /// </summary>
    private static IReadOnlyList<MetaItem> ReadLibraryFile(string fileName, string legacyKey)
    {
        try
        {
            var path = LibraryFilePath(fileName);
            if (System.IO.File.Exists(path))
                return JsonSerializer.Deserialize(System.IO.File.ReadAllText(path), StremioJsonContext.Default.ListMetaItem)
                    ?? new List<MetaItem>();

            // Migrate older builds' LocalSettings values once. Large libraries are
            // stored in LocalFolder files from this build onward (LocalSettings has a small value limit).
            var legacy = ApplicationData.Current.LocalSettings.Values[legacyKey] as string;
            if (string.IsNullOrWhiteSpace(legacy)) return Array.Empty<MetaItem>();
            var migrated = JsonSerializer.Deserialize(legacy, StremioJsonContext.Default.ListMetaItem)
                ?? new List<MetaItem>();
            WriteLibraryFile(fileName, migrated);
            ApplicationData.Current.LocalSettings.Values.Remove(legacyKey);
            return migrated;
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("library", $"Could not read {fileName}: {exception.Message}");
            return Array.Empty<MetaItem>();
        }
    }

    /// <summary>
    /// Write library file.
    /// </summary>
    private static void WriteLibraryFile(string fileName, IEnumerable<MetaItem> items)
    {
        var path = LibraryFilePath(fileName);
        var json = JsonSerializer.Serialize(items, StremioJsonContext.Default.ListMetaItem);
        WriteAtomically(path, json);
    }

    /// <summary>
    /// Persist JSON using an atomic file replacement strategy.
    /// </summary>
    private static void WriteAtomically(string path, string json)
    {
        var temporaryPath = path + ".tmp";
        System.IO.File.WriteAllText(temporaryPath, json);
        System.IO.File.Move(temporaryPath, path, overwrite: true);
    }

    /// <summary>
    /// Read account library.
    /// </summary>
    internal static AccountLibrary ReadAccountLibrary(string accountId)
    {
        var path = LibraryFilePath(AccountPrefix(accountId) + "library.json");
        return System.IO.File.Exists(path)
            ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(path), StremioJsonContext.Default.AccountLibrary)
                ?? new AccountLibrary()
            : new AccountLibrary();
    }

    /// <summary>
    /// Save account library.
    /// </summary>
    internal static void SaveAccountLibrary(string accountId, AccountLibrary library)
    {
        var path = LibraryFilePath(AccountPrefix(accountId) + "library.json");
        WriteAtomically(path, JsonSerializer.Serialize(library, StremioJsonContext.Default.AccountLibrary));
    }

    /// <summary>
    /// Get library.
    /// </summary>
    public static IReadOnlyList<MetaItem> GetLibrary()
    {
        if (ActiveAccountId is not { } accountId)
            return ReadLibraryFile("library.json", LibraryKey);

        var library = ReadAccountLibrary(accountId);
        var editedIds = library.Pending.Select(edit => edit.Item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return library.Pending.Where(edit => !edit.Removed).Select(edit => edit.Item)
            .Concat(library.Items.Where(item => !editedIds.Contains(item.Id))).ToList();
    }
    /// <summary>
    /// Is in library.
    /// </summary>
    public static bool IsInLibrary(string id) => GetLibrary().Any(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

    private static ApplicationDataContainer WatchHistory =>
        ApplicationData.Current.LocalSettings.CreateContainer("WatchHistory", ApplicationDataCreateDisposition.Always);

    /// <summary>
    /// Get watch history.
    /// </summary>
    public static IReadOnlyList<WatchProgress> GetWatchHistory()
    {
        // Ignore corrupt or incomplete entries independently so one bad value
        // cannot hide the rest of the shelf. Very short starts are not history.
        var history = new List<WatchProgress>();
        foreach (var value in WatchHistory.Values.Values.OfType<string>())
        {
            try
            {
                var progress = JsonSerializer.Deserialize(value, StremioJsonContext.Default.WatchProgress);
                if (progress?.Item is not null && !string.IsNullOrWhiteSpace(progress.Item.Id) &&
                    !string.IsNullOrWhiteSpace(progress.VideoId) && double.IsFinite(progress.PositionSeconds) &&
                    double.IsFinite(progress.DurationSeconds) && progress.PositionSeconds >= 10 &&
                    progress.DurationSeconds > progress.PositionSeconds && progress.Percent < 95)
                    history.Add(progress);
            }
            catch (JsonException) { }
        }
        return history.OrderByDescending(item => item.UpdatedAt).Take(12).ToList();
    }

    /// <summary>
    /// Get watch progress.
    /// </summary>
    public static WatchProgress? GetWatchProgress(string type, string id, string videoId) =>
        GetWatchHistory().FirstOrDefault(progress => progress.Item.Type == type &&
            progress.Item.Id == id && progress.VideoId == videoId);

    /// <summary>
    /// Save watch progress.
    /// </summary>
    public static void SaveWatchProgress(MetaItem item, string videoId, double position, double duration, bool completed = false)
    {
        // Store only title identity and artwork, never expiring or credential-bearing
        // stream URLs. One bounded value per title avoids LocalSettings' string limit.
        try
        {
            // Key by title rather than episode: a series occupies one shelf card,
            // while VideoId remembers which episode should resume.
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{item.Type}/{item.Id}")));
            if (!double.IsFinite(position) || !double.IsFinite(duration)) return;
            // Treat the final 5% as finished to avoid keeping end credits on Home.
            // The explicit flag also handles players that reset position at EOF.
            if (completed || (duration > 0 && position / duration >= 0.95))
            {
                WatchHistory.Values.Remove(key);
                return;
            }
            // Preserve previous progress when opening fails or duration is unknown.
            if (position < 10 || duration <= position) return;
            var snapshot = new MetaItem { Id = item.Id, Type = item.Type, Name = item.Name,
                Poster = item.Poster, ReleaseInfo = item.ReleaseInfo };
            var progress = new WatchProgress(snapshot, videoId, position, duration, DateTimeOffset.UtcNow);
            WatchHistory.Values[key] = JsonSerializer.Serialize(progress, StremioJsonContext.Default.WatchProgress);
            // Prune storage as well as the displayed list to keep history bounded.
            var keep = GetWatchHistory().Select(entry => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{entry.Item.Type}/{entry.Item.Id}")))).ToHashSet();
            foreach (var stale in WatchHistory.Values.Keys.Where(value => !keep.Contains(value)).ToList())
                WatchHistory.Values.Remove(stale);
        }
        catch (Exception exception) { DiagnosticsService.Current.Warn("watch-history", "Could not save progress: " + exception.Message); }
    }

    /// <summary>
    /// Toggle library.
    /// </summary>
    public static bool ToggleLibrary(MetaItem item)
    {
        var library = GetLibrary().ToList();
        var existing = library.FindIndex(value => string.Equals(value.Id, item.Id, StringComparison.OrdinalIgnoreCase));
        var added = existing < 0;
        if (ActiveAccountId is { } accountId)
        {
            var state = ReadAccountLibrary(accountId);
            state.Pending.RemoveAll(edit => string.Equals(edit.Item.Id, item.Id, StringComparison.OrdinalIgnoreCase));
            state.Pending.Insert(0, new LibraryEdit(added ? item : library[existing], !added, Guid.NewGuid()));
            SaveAccountLibrary(accountId, state);
        }
        else
        {
            if (added) library.Insert(0, item);
            else library.RemoveAt(existing);
            WriteLibraryFile("library.json", library);
        }
        return added;
    }
}

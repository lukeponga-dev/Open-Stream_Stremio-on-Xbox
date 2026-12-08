using System.Text.Json;
using System.Text.Json.Serialization;
using Open_Stream.Services;

namespace Open_Stream.Models;

public sealed class StremioLoginRequest
{
    [JsonPropertyName("authKey")]
    public string? AuthKey { get; set; }
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";
    [JsonPropertyName("password")]
    public string Password { get; set; } = "";
    [JsonPropertyName("facebook")]
    public bool Facebook { get; set; }
}

public class StremioAuthenticatedRequest
{
    [JsonPropertyName("authKey")]
    public string AuthKey { get; set; } = "";
}

public sealed class StremioAddonCollectionRequest : StremioAuthenticatedRequest
{
    [JsonPropertyName("update")]
    public bool Update { get; set; } = true;
    [JsonPropertyName("addFromURL")]
    public List<string> AddFromUrl { get; set; } = new();
}

public sealed class StremioLoginEnvelope
{
    [JsonPropertyName("result")]
    public StremioLoginResult? Result { get; set; }
    [JsonPropertyName("error")]
    public JsonElement? Error { get; set; }
}

public sealed class StremioUserEnvelope
{
    [JsonPropertyName("result")]
    public StremioUser? Result { get; set; }
    [JsonPropertyName("error")]
    public JsonElement? Error { get; set; }
}

public sealed class StremioApiEnvelope
{
    [JsonPropertyName("result")]
    public JsonElement? Result { get; set; }
    [JsonPropertyName("error")]
    public JsonElement? Error { get; set; }
}

public sealed class StremioLoginResult
{
    [JsonPropertyName("authKey")]
    public string AuthKey { get; set; } = "";
    [JsonPropertyName("user")]
    public StremioUser? User { get; set; }
}

public sealed class StremioFacebookCredentialsEnvelope
{
    [JsonPropertyName("user")]
    public StremioFacebookCredentials? User { get; set; }
}

public sealed class StremioFacebookCredentials
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";
    [JsonPropertyName("fbLoginToken")]
    public string LoginToken { get; set; } = "";
}

public sealed class StremioUser
{
    [JsonPropertyName("_id")]
    public string Id { get; set; } = "";
    [JsonPropertyName("email")]
    public string Email { get; set; } = "";
    [JsonPropertyName("avatar")]
    public string? Avatar { get; set; }
}

public sealed record StremioAccountSession(string Email, string AuthKey, StremioUser? User = null);

internal sealed record LibraryEdit(MetaItem Item, bool Removed, Guid Revision);

internal sealed class AccountLibrary
{
    public List<MetaItem> Items { get; set; } = new();
    public List<LibraryEdit> Pending { get; set; } = new();
}

public sealed record AccountProfileCache(string Email, string Id, string? Avatar, int AddonCount);

public sealed record StremioFacebookLoginAttempt(string State, Uri LoginUri);

public sealed class StremioAddonCollectionSetRequest : StremioAuthenticatedRequest
{
    [JsonPropertyName("addons")]
    public List<StremioAddonDescriptor> Addons { get; set; } = new();
}

public sealed class StremioDatastoreRequest : StremioAuthenticatedRequest
{
    [JsonPropertyName("collection")]
    public string Collection { get; set; } = "libraryItem";
    [JsonPropertyName("ids")]
    public List<string> Ids { get; set; } = new();
    [JsonPropertyName("all")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool All { get; set; }
    [JsonPropertyName("changes")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<StremioLibraryItem>? Changes { get; set; }
}

public sealed class StremioDatastoreEnvelope
{
    [JsonPropertyName("result")]
    public JsonElement? Result { get; set; }
    [JsonPropertyName("error")]
    public JsonElement? Error { get; set; }
}

public sealed class StremioLibraryItem
{
    [JsonPropertyName("_id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "movie";
    [JsonPropertyName("poster")] public string? Poster { get; set; }
    [JsonPropertyName("posterShape")] public string PosterShape { get; set; } = "poster";
    [JsonPropertyName("removed")] public bool Removed { get; set; }
    [JsonPropertyName("temp")] public bool Temp { get; set; }
    [JsonPropertyName("_ctime")] public DateTimeOffset? CreatedAt { get; set; }
    [JsonPropertyName("_mtime")] public DateTimeOffset ModifiedAt { get; set; }
    [JsonPropertyName("state")] public StremioLibraryItemState State { get; set; } = new();
    [JsonPropertyName("behaviorHints")] public JsonElement? BehaviorHints { get; set; }
}

public sealed class StremioLibraryItemState
{
    // Library edits send this state back to Stremio, so preserve its original JSON value.
    [JsonPropertyName("lastWatched")] public JsonElement? LastWatched { get; set; }
    [JsonPropertyName("timeWatched")] public long TimeWatched { get; set; }
    [JsonPropertyName("timeOffset")] public long TimeOffset { get; set; }
    [JsonPropertyName("overallTimeWatched")] public long OverallTimeWatched { get; set; }
    [JsonPropertyName("timesWatched")] public int TimesWatched { get; set; }
    [JsonPropertyName("flaggedWatched")] public int FlaggedWatched { get; set; }
    [JsonPropertyName("duration")] public long Duration { get; set; }
    [JsonPropertyName("video_id")] public string? VideoId { get; set; }
    [JsonPropertyName("watched")] public JsonElement? Watched { get; set; }
    [JsonPropertyName("noNotif")] public bool NoNotif { get; set; }
}

public sealed class StremioAddonCollectionEnvelope
{
    [JsonPropertyName("result")]
    public StremioAddonCollectionResult? Result { get; set; }
    [JsonPropertyName("error")]
    public JsonElement? Error { get; set; }
}

public sealed class StremioAddonCollectionResult
{
    [JsonPropertyName("addons")]
    public List<StremioAddonDescriptor> Addons { get; set; } = new();
    [JsonPropertyName("lastModified")]
    public string? LastModified { get; set; }
}

public sealed class StremioAddonDescriptor
{
    [JsonPropertyName("manifest")]
    public AddonManifest? Manifest { get; set; }
    [JsonPropertyName("transportUrl")]
    public string TransportUrl { get; set; } = "";
    [JsonPropertyName("flags")]
    public JsonElement? Flags { get; set; }
}

public sealed class AddonManifest
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("logo")]
    public string? Logo { get; set; }

    // The official protocol permits each resource to be either a string or
    // an object with its own types and idPrefixes. JsonElement preserves both.
    [JsonPropertyName("resources")]
    public List<JsonElement> Resources { get; set; } = new();

    [JsonPropertyName("types")]
    public List<string> Types { get; set; } = new();

    [JsonPropertyName("idPrefixes")]
    public List<string> IdPrefixes { get; set; } = new();

    [JsonPropertyName("catalogs")]
    public List<AddonCatalog> Catalogs { get; set; } = new();

    [JsonPropertyName("behaviorHints")]
    public AddonManifestBehaviorHints? BehaviorHints { get; set; }
}

public sealed class AddonCatalog
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("extra")]
    public List<AddonCatalogExtra> Extra { get; set; } = new();
}

public sealed class AddonCatalogExtra
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("isRequired")]
    public bool IsRequired { get; set; }

    [JsonPropertyName("options")]
    public List<string> Options { get; set; } = new();
}

public sealed class AddonManifestBehaviorHints
{
    [JsonPropertyName("configurable")]
    public bool Configurable { get; set; }

    [JsonPropertyName("configurationRequired")]
    public bool ConfigurationRequired { get; set; }

    [JsonPropertyName("p2p")]
    public bool P2P { get; set; }

    [JsonPropertyName("adult")]
    public bool Adult { get; set; }
}

public sealed class CatalogResponse
{
    [JsonPropertyName("metas")]
    public List<MetaItem> Metas { get; set; } = new();
}

public sealed class MetaResponse
{
    [JsonPropertyName("meta")]
    public MetaItem? Meta { get; set; }
}

public sealed class MetaItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "movie";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "Untitled";

    [JsonPropertyName("poster")]
    public string? Poster { get; set; }

    [JsonPropertyName("background")]
    public string? Background { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("releaseInfo")]
    public string? ReleaseInfo { get; set; }

    [JsonPropertyName("imdbRating")]
    public string? ImdbRating { get; set; }

    [JsonPropertyName("runtime")]
    public string? Runtime { get; set; }

    [JsonPropertyName("videos")]
    public List<VideoItem> Videos { get; set; } = new();

    [JsonPropertyName("genres")]
    public List<string> Genres { get; set; } = new();

    [JsonPropertyName("cast")]
    public List<string> Cast { get; set; } = new();

    [JsonIgnore]
    public WatchProgress? WatchProgress { get; set; }

    [JsonIgnore]
    public string Subtitle => string.IsNullOrWhiteSpace(ReleaseInfo) ? Type : $"{Type} · {ReleaseInfo}";

    [JsonIgnore]
    public string CardMetadata => string.Join(" · ", new[]
    {
        ReleaseInfo,
        string.IsNullOrWhiteSpace(ImdbRating) ? null : $"★ {ImdbRating}",
        Runtime
    }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } details
        ? details : "Details unavailable";
}

public sealed class VideoItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("season")]
    public int? Season { get; set; }

    [JsonPropertyName("episode")]
    public int? Episode { get; set; }

    [JsonPropertyName("thumbnail")]
    public string? Thumbnail { get; set; }

    [JsonPropertyName("overview")]
    public string? Overview { get; set; }

    [JsonPropertyName("runtime")]
    public string? Runtime { get; set; }

    [JsonIgnore]
    public string EpisodeBadge
    {
        get
        {
            var parts = Id.Split(':');
            var season = Season ?? (parts.Length == 3 && int.TryParse(parts[1], out var s) ? s : 0);
            var episode = Episode ?? (parts.Length == 3 && int.TryParse(parts[2], out var e) ? e : 0);
            return $"S{season:0}  •  E{episode:0}";
        }
    }

    [JsonIgnore]
    public string EpisodeRuntimeText => string.IsNullOrWhiteSpace(Runtime) ? "Runtime unavailable" : Runtime;

    [JsonIgnore]
    public string DisplayEpisodeTitle
    {
        get
        {
            var title = Title?.Trim();
            var name = Name?.Trim();
            var genericTitle = !string.IsNullOrWhiteSpace(title) &&
                System.Text.RegularExpressions.Regex.IsMatch(title, @"^Episode\s+\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!string.IsNullOrWhiteSpace(name) && (string.IsNullOrWhiteSpace(title) || genericTitle))
                return name;
            return !string.IsNullOrWhiteSpace(title) ? title :
                !string.IsNullOrWhiteSpace(name) ? name : $"Episode {Episode?.ToString() ?? "?"}";
        }
    }

    [JsonIgnore]
    public string EpisodeCardTitle => DisplayEpisodeTitle;

    [JsonIgnore]
    public string EpisodeOverview => string.IsNullOrWhiteSpace(Overview)
        ? "No episode overview supplied."
        : Overview;

    [JsonIgnore]
    public string DisplayTitle
    {
        get
        {
            var parts = Id.Split(':');
            var season = Season ?? (parts.Length >= 3 && int.TryParse(parts[^2], out var parsedSeason)
                ? parsedSeason : (int?)null);
            var episode = Episode ?? (parts.Length >= 3 && int.TryParse(parts[^1], out var parsedEpisode)
                ? parsedEpisode : (int?)null);
            var episodeNumber = season.HasValue && episode.HasValue
                ? $"S{season:00} E{episode:00}"
                : season.HasValue ? (season.Value == 0 ? "Special" : $"Season {season}") : null;
            if (episodeNumber is null) return string.IsNullOrWhiteSpace(Title) ? Id : Title;
            return string.IsNullOrWhiteSpace(Title) ? episodeNumber : $"{episodeNumber} · {Title}";
        }
    }

    [JsonIgnore]
    public string EpisodeDescription
    {
        get
        {
            var parts = Id.Split(':');
            var season = Season ?? (parts.Length >= 3 && int.TryParse(parts[^2], out var parsedSeason)
                ? parsedSeason : (int?)null);
            var episode = Episode ?? (parts.Length >= 3 && int.TryParse(parts[^1], out var parsedEpisode)
                ? parsedEpisode : (int?)null);
            return season == 0 ? $"Specials · Episode {episode?.ToString() ?? "?"}"
                : $"Season {season?.ToString() ?? "?"} · Episode {episode?.ToString() ?? "?"}";
        }
    }
}

public sealed class StreamResponse
{
    [JsonPropertyName("streams")]
    public List<StreamItem> Streams { get; set; } = new();
}

public sealed class StreamItem
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("ytId")]
    public string? YouTubeId { get; set; }

    [JsonPropertyName("infoHash")]
    public string? InfoHash { get; set; }

    [JsonPropertyName("fileIdx")]
    public int? FileIndex { get; set; }

    [JsonPropertyName("fileMustInclude")]
    public string? FileMustInclude { get; set; }

    [JsonPropertyName("sources")]
    public List<string> Sources { get; set; } = new();

    [JsonPropertyName("announce")]
    public List<string> Announce { get; set; } = new();

    [JsonPropertyName("nzbUrl")]
    public string? NzbUrl { get; set; }

    [JsonPropertyName("rarUrls")]
    public List<StreamSource> RarUrls { get; set; } = new();

    [JsonPropertyName("zipUrls")]
    public List<StreamSource> ZipUrls { get; set; } = new();

    [JsonPropertyName("7zipUrls")]
    public List<StreamSource> SevenZipUrls { get; set; } = new();

    [JsonPropertyName("tgzUrls")]
    public List<StreamSource> TgzUrls { get; set; } = new();

    [JsonPropertyName("tarUrls")]
    public List<StreamSource> TarUrls { get; set; } = new();

    [JsonPropertyName("externalUrl")]
    public string? ExternalUrl { get; set; }

    [JsonPropertyName("behaviorHints")]
    public StreamBehaviorHints? BehaviorHints { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalSources { get; set; }

    [JsonIgnore]
    public string Provider { get; set; } = "Unknown add-on";

    [JsonIgnore]
    public StreamResolution Resolution { get; set; } = StreamResolution.Unsupported("Not resolved");

    [JsonIgnore]
    public string CardProvider => string.IsNullOrWhiteSpace(Provider) ? "Unknown provider" : Provider.Trim();

    [JsonIgnore]
    public string ProviderGlyph
    {
        get
        {
            if (Provider.Contains("torrentio", StringComparison.OrdinalIgnoreCase)) return "🧲";
            if (Provider.Contains("mediafusion", StringComparison.OrdinalIgnoreCase)) return "∞";
            if (Provider.Contains("debrid", StringComparison.OrdinalIgnoreCase)) return "☁";
            if (Provider.Contains("subtitle", StringComparison.OrdinalIgnoreCase)) return "💬";
            return "▶";
        }
    }

    [JsonIgnore]
    public string CardQuality
    {
        get
        {
            var text = string.Join(" ", Name, Title, Description, BehaviorHints?.Filename);
            var tags = new List<string>();
            if (text.Contains("2160p", StringComparison.OrdinalIgnoreCase) || text.Contains("4k", StringComparison.OrdinalIgnoreCase)) tags.Add("4K");
            else if (text.Contains("1080p", StringComparison.OrdinalIgnoreCase) || text.Contains("1080", StringComparison.OrdinalIgnoreCase)) tags.Add("1080p");
            else if (text.Contains("720p", StringComparison.OrdinalIgnoreCase)) tags.Add("720p");
            if (text.Contains("hdr", StringComparison.OrdinalIgnoreCase) || text.Contains("dolby vision", StringComparison.OrdinalIgnoreCase)) tags.Add("HDR");
            if (text.Contains("atmos", StringComparison.OrdinalIgnoreCase)) tags.Add("ATMOS");
            return tags.Count > 0 ? string.Join("  ·  ", tags) : "Quality not specified";
        }
    }

    [JsonIgnore]
    public string CardMetrics
    {
        get
        {
            var size = StreamFileSize.Read(this);
            var seeds = StreamSeederCount.Read(AdditionalSources, Description, Title, Name);
            var details = new List<string>();
            if (size.HasValue) details.Add(size.Value >= 1024L * 1024 * 1024
                ? $"{size.Value / 1024d / 1024d / 1024d:0.0} GB"
                : $"{size.Value / 1024d / 1024d:0} MB");
            if (seeds.HasValue) details.Add($"{seeds.Value:N0} seeds");
            if (!string.IsNullOrWhiteSpace(InfoHash)) details.Add("Torrent");
            return details.Count > 0 ? string.Join("  ·  ", details) : "Availability details not supplied";
        }
    }

    [JsonIgnore]
    public string CardSeeders
    {
        get
        {
            var count = StreamSeederCount.Read(AdditionalSources, Description, Title, Name);
            return count.HasValue ? $"Seeders: {count.Value:N0}" : "Seeders: Not provided";
        }
    }

    [JsonIgnore]
    public string CardAudioVideo
    {
        get
        {
            var text = string.Join(" ", Name, Title, Description, BehaviorHints?.Filename).ToUpperInvariant();
            var video = new[] { "AV1", "HEVC", "H.265", "X265", "H.264", "X264", "VP9" }
                .FirstOrDefault(codec => text.Contains(codec, StringComparison.Ordinal));
            var audio = new[] { "TRUEHD", "ATMOS", "DTS-HD", "DTS", "EAC3", "DDP", "AAC", "AC3", "FLAC" }
                .Where(codec => text.Contains(codec, StringComparison.Ordinal)).Distinct().ToList();
            var details = new List<string>();
            if (video is not null) details.Add("Video: " + video);
            if (audio.Count > 0) details.Add("Audio: " + string.Join("/", audio));
            return details.Count > 0 ? string.Join("  ·  ", details) : "Audio/video details not supplied";
        }
    }

    [JsonIgnore]
    public string CardTitle
    {
        get
        {
            var value = new[] { BehaviorHints?.Filename, Title, Name, Description }
                .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate));
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
            if (Uri.TryCreate(Url, UriKind.Absolute, out var uri)) return uri.Host;
            return "Stream from " + CardProvider;
        }
    }

    [JsonIgnore]
    public string CardSubtitle
    {
        get
        {
            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(Name) && !Name.Equals(CardTitle, StringComparison.OrdinalIgnoreCase))
                details.Add(Name.Trim());
            if (!string.IsNullOrWhiteSpace(Description) && !Description.Equals(CardTitle, StringComparison.OrdinalIgnoreCase))
                details.Add(Description.Trim());
            if (!string.IsNullOrWhiteSpace(Resolution.Label)) details.Add(Resolution.Label);
            if (BehaviorHints?.VideoSize is long size && size > 0)
                details.Add(size >= 1024L * 1024 * 1024
                    ? $"{size / 1024d / 1024d / 1024d:0.0} GB"
                    : $"{size / 1024d / 1024d:0} MB");
            if (!string.IsNullOrWhiteSpace(InfoHash)) details.Add("Torrent");
            return details.Count > 0 ? string.Join("  ·  ", details) : "Details not supplied by provider";
        }
    }

    [JsonIgnore]
    public string DisplayName => CardTitle;

    [JsonIgnore]
    public string ResolutionLabel => Resolution.Label;
}

public sealed class StreamBehaviorHints
{
    [JsonPropertyName("notWebReady")]
    public bool NotWebReady { get; set; }

    [JsonPropertyName("proxyHeaders")]
    public JsonElement? ProxyHeaders { get; set; }

    [JsonPropertyName("countryWhitelist")]
    public List<string> CountryWhitelist { get; set; } = new();

    [JsonPropertyName("bingeGroup")]
    public string? BingeGroup { get; set; }

    [JsonPropertyName("videoHash")]
    public string? VideoHash { get; set; }

    [JsonPropertyName("videoSize")]
    public long? VideoSize { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }
}

public sealed class StreamSource
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("bytes")]
    public long? Bytes { get; set; }
}

public sealed class StremioTorrentCreateRequest
{
    [JsonPropertyName("torrent")]
    public StremioTorrentIdentity Torrent { get; set; } = new();

    [JsonPropertyName("guessFileIdx")]
    public JsonElement GuessFileIdx { get; set; }

    [JsonPropertyName("peerSearch")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StremioPeerSearch? PeerSearch { get; set; }

    [JsonPropertyName("fileMustInclude")]
    public List<string>? FileMustInclude { get; set; }
}

public sealed class StremioTorrentIdentity
{
    [JsonPropertyName("infoHash")]
    public string InfoHash { get; set; } = "";
}

public sealed class StremioPeerSearch
{
    [JsonPropertyName("min")]
    public int Min { get; set; } = 40;

    [JsonPropertyName("max")]
    public int Max { get; set; } = 200;

    [JsonPropertyName("sources")]
    public List<string> Sources { get; set; } = new();
}

public enum StreamResolutionKind
{
    NativeDirect,
    RequiresStreamingService,
    External,
    Unsupported
}

public sealed record StreamResolution(StreamResolutionKind Kind, string Label, Uri? PlaybackUri)
{
    /// <summary>
    /// Direct.
    /// </summary>
    public static StreamResolution Direct(Uri uri) => new(StreamResolutionKind.NativeDirect, "Native direct", uri);
    /// <summary>
    /// Service.
    /// </summary>
    public static StreamResolution Service(string reason) => new(StreamResolutionKind.RequiresStreamingService, reason, null);
    /// <summary>
    /// External.
    /// </summary>
    public static StreamResolution External(string reason) => new(StreamResolutionKind.External, reason, null);
    /// <summary>
    /// Unsupported.
    /// </summary>
    public static StreamResolution Unsupported(string reason) => new(StreamResolutionKind.Unsupported, reason, null);
}

public sealed record AddonEndpoint(string Name, Uri ManifestUri);

public sealed record WatchProgress(MetaItem Item, string VideoId, double PositionSeconds, double DurationSeconds, DateTimeOffset UpdatedAt)
{
    [JsonIgnore]
    public double Percent => DurationSeconds > 0 ? Math.Clamp(PositionSeconds / DurationSeconds * 100, 0, 100) : 0;
    [JsonIgnore]
    public string RemainingText => $"{Math.Max(1, (int)Math.Ceiling((DurationSeconds - PositionSeconds) / 60))} min left";
}

public sealed record PlaybackRequest(Uri Uri, string Title, string Source, MetaItem? Item = null, string? VideoId = null);
public sealed record StreamPlaybackRequest(StreamItem Stream, Uri ServiceUri, string Title, MetaItem? Item = null, string? VideoId = null);

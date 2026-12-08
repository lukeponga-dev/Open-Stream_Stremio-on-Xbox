using System.Collections.ObjectModel;
using Open_Stream.Models;
using Open_Stream.Services;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace Open_Stream;

/// <summary>
/// Controller-first media details page.
///
/// Responsibilities:
/// - Display movie and series metadata
/// - Manage season and episode selection
/// - Query configured Stremio providers for streams
/// - Handle playback initiation
/// - Manage library membership
/// - Maintain predictable Xbox and TV remote navigation
///
/// The page aggressively cancels obsolete metadata and stream
/// requests as users navigate between titles and episodes.
/// </summary>
public sealed partial class DetailsPage : Page
{
    // Shared Stremio metadata, stream, and catalog client.
    private readonly StremioAddonClient _client = new();

    // Stremio account and library synchronization client.
    private readonly StremioAccountClient _accountClient = new();

    // Currently displayed movie or series.
    private MetaItem? _item;

    // Active stream discovery request.
    private CancellationTokenSource? _request;

    // Metadata enrichment request used when loading title details.
    private CancellationTokenSource? _metadataRequest;

    // Prevents duplicate playback launches while navigation is in progress.
    private bool _isOpeningStream;

    // Last selected stream source so focus can be restored when returning
    // from the player page.
    private StreamItem? _returnSource;

    // Indicates focus restoration is required after back navigation.
    private bool _restoreSourceFocus;

    // Episode identifier associated with the currently loaded stream results.
    private string? _resultsVideoId;

    // Prevents recursive season and episode selection events.
    private bool _isUpdatingSelectors;

    // Saved watch progress for the current title.
    private WatchProgress? _resume;

    // Flattened episode collection for season navigation.
    private List<VideoItem> _seriesVideos = new();

    // Currently selected episode.
    private VideoItem? _selectedVideo;


    /// <summary>
    /// Replaces all visual items without using ItemsSource binding.
    ///
    /// This avoids rebuilding collection views and keeps focus and
    /// virtualization behavior predictable for TV navigation.
    /// </summary>
    private static void ReplaceItems(Windows.UI.Xaml.Controls.ItemsControl control, System.Collections.IEnumerable items)
    {
        control.Items.Clear();
        foreach (var item in items) control.Items.Add(item);
    }

    /// <summary>
    /// Initialize the title details interface and its input handlers.
    /// </summary>
    public DetailsPage()
    {
        InitializeComponent();
        NavigationCacheMode = NavigationCacheMode.Required;
        Loaded += DetailsPageLoaded;
    }

    /// <summary>
    /// Details page loaded.
    /// 
    /// Returning from playback should restore focus to the previously
    /// selected stream source whenever possible.
    /// </summary>
    private void DetailsPageLoaded(object sender, RoutedEventArgs e)
    {
        if (_restoreSourceFocus && _returnSource is not null)
        {
            _restoreSourceFocus = false;
            StreamList.SelectedItem = _returnSource;
            StreamList.ScrollIntoView(_returnSource);
            StreamList.UpdateLayout();
            if (StreamList.ContainerFromItem(_returnSource) is Control source && source.Focus(FocusState.Keyboard)) return;
            if (StreamList.Focus(FocusState.Keyboard)) return;
        }

        // First visit defaults focus to the primary play action.
        LoadStreamsButton.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// Details page key down.
    /// 
    ///     B/Escape behaves as a universal back action on controller devices.
    ///     Shoulder buttons provide fast season switching without requiring
    ///     users to move focus into the season rail.
    /// </summary>
    private void DetailsPageKeyDown(object sender, Windows.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.GamepadB || e.Key == VirtualKey.Escape)
        {
            GoBack();
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.GamepadLeftShoulder)
        {
            MoveSeason(-1);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.GamepadRightShoulder)
        {
            MoveSeason(1);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Shelf focus changed.
    /// </summary>
    private void ShelfFocusChanged(object sender, RoutedEventArgs e)
    {
        // Apply a lightweight focus scale animation that exposes the
        // currently highlighted season or episode card.
        if (e.OriginalSource is not ListViewItem card) return;
        card.CenterPoint = new System.Numerics.Vector3((float)card.ActualWidth / 2, (float)card.ActualHeight / 2, 0);
        card.ScaleTransition ??= new Vector3Transition { Duration = TimeSpan.FromMilliseconds(120) };
        card.Scale = card.FocusState == FocusState.Unfocused
            ? System.Numerics.Vector3.One : new System.Numerics.Vector3(1.04f, 1.04f, 1);
    }

    /// <summary>
    /// Move season.
    /// </summary>
    private void MoveSeason(int delta)
    {
        // Circular navigation allows season browsing without hitting
        // a dead end when the first or last season is reached.
        if (SeasonRail.Items.Count == 0) return;
        var current = Math.Max(0, SeasonRail.SelectedIndex);
        var next = (current + delta + SeasonRail.Items.Count) % SeasonRail.Items.Count;
        if (next == current) return;
        SeasonRail.SelectedIndex = next;
        if (SeasonRail.ContainerFromIndex(next) is Control container)
            container.StartBringIntoView();
    }

    /// <summary>
    /// Handle page activation and initialize the current navigation context.
    /// </summary>
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        // Cancel any work associated with the previous title before
        // beginning metadata or stream operations for the new item.
        base.OnNavigatedTo(e);
        ResetStreamOpening();
        if (e.NavigationMode == NavigationMode.Back && _returnSource is not null &&
            e.Parameter is MetaItem previous && _item is not null && previous.Id == _item.Id && previous.Type == _item.Type)
        {
            _restoreSourceFocus = true;
            BusyIndicator.IsActive = false;
            StreamStatusText.Text = DescribeStreams(StreamList.Items.OfType<StreamItem>().ToList(), false);
            return;
        }
        _returnSource = null;
        _restoreSourceFocus = false;
        _resultsVideoId = null;

        _metadataRequest?.Cancel();
        _request?.Cancel();

        var metadataRequest = new CancellationTokenSource();
        _metadataRequest = metadataRequest;

        StreamList.Items.Clear();
        SeasonRail.Items.Clear();
        EpisodeRail.Items.Clear();
        _seriesVideos.Clear();
        _selectedVideo = null;

        _item = e.Parameter as MetaItem;
        if (_item is null)
        {
            metadataRequest.Dispose();
            _metadataRequest = null;
            return;
        }

        // Restore cached progress for resume actions and episode highlighting.
        _resume = PrototypeSettings.GetWatchHistory().FirstOrDefault(progress =>
            progress.Item.Type == _item.Type && progress.Item.Id == _item.Id) ?? _item.WatchProgress;
        ApplyItem(_item);
        UpdateLibraryButton();

        try
        {
            try
            {
                // Enrich partial catalog metadata asynchronously.
                var complete = await _client.GetMetaAsync(_item.Type, _item.Id, metadataRequest.Token);
                metadataRequest.Token.ThrowIfCancellationRequested();
                if (complete is not null && complete.Id == _item.Id && complete.Type == _item.Type &&
                    _request is null && _resultsVideoId is null)
                {
                    _item = complete;
                    ApplyItem(complete);
                }
            }
            catch (OperationCanceledException) when (metadataRequest.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("details", "Metadata enrichment failed: " + exception.Message);
            }

            metadataRequest.Token.ThrowIfCancellationRequested();
            if (!string.Equals(_item.Type, "series", StringComparison.OrdinalIgnoreCase) &&
                _request is null && _resultsVideoId is null) await LoadStreamsAsync();
        }
        catch (OperationCanceledException) when (metadataRequest.IsCancellationRequested)
        {
            // Navigation away cancels metadata and stream work.
        }
        finally
        {
            if (ReferenceEquals(_metadataRequest, metadataRequest))
                _metadataRequest = null;
            metadataRequest.Dispose();
        }
    }

    /// <summary>
    /// Handle page deactivation and release page-specific work.
    /// </summary>
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        _metadataRequest?.Cancel();
        _request?.Cancel();
        base.OnNavigatedFrom(e);
    }

    /// <summary>
    /// Populate the details interface from the selected media item.
    /// </summary>
    private void ApplyItem(MetaItem item)
    {
        // Populate primary title information from available metadata.
        TitleText.Text = item.Name;
        var rating = string.IsNullOrWhiteSpace(item.ImdbRating) ? "Not rated" : "★ " + item.ImdbRating;
        var year = string.IsNullOrWhiteSpace(item.ReleaseInfo) ? "Year unknown" : item.ReleaseInfo;
        var runtime = string.IsNullOrWhiteSpace(item.Runtime) ? "Runtime unavailable" : item.Runtime;
        SubtitleText.Text = string.Join("  •  ", new[] { year, rating, runtime });
        var synopsis = string.IsNullOrWhiteSpace(item.Description)
            ? "No synopsis supplied by the metadata provider."
            : item.Description;
        DescriptionText.Text = synopsis;
        AboutDescriptionText.Text = synopsis;

        // Build a human-friendly About section.
        var genreText = item.Genres is { Count: > 0 } ? string.Join(", ", item.Genres) : "Not supplied";
        var castText = item.Cast is { Count: > 0 } ? string.Join(", ", item.Cast) : "Not supplied";
        AboutMetadataText.Text = string.Join(Environment.NewLine, new[]
        {
            "Release year: " + year,
            "Rating: " + rating,
            "Runtime: " + runtime,
            "Genres: " + genreText,
            "Cast: " + castText,
            "IMDb ID: " + item.Id
        });

        if (Uri.TryCreate(item.Background, UriKind.Absolute, out var backdropUri))
            Backdrop.Source = new BitmapImage(backdropUri);

        var isSeries = string.Equals(item.Type, "series", StringComparison.OrdinalIgnoreCase);
        // Normalize and order episodes for consistent provider identifiers.
        _seriesVideos = isSeries
            ? item.Videos
                .Where(video => EpisodeIdentity.Resolve(item.Id, video) is not null)
                .OrderBy(video => GetSeasonNumber(video))
                .ThenBy(GetEpisodeNumber)
                .ToList()
            : new List<VideoItem>();

        _isUpdatingSelectors = true;
        try
        {
            var seasons = _seriesVideos
                .Select(GetSeasonNumber)
                .Distinct()
                .OrderBy(number => number == 0 ? int.MaxValue : number)
                .Select(number => new SeasonOption(number, number == 0 ? "Specials" : $"Season {number}"))
                .ToList();

            SeriesSelectionPanel.Visibility = seasons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EpisodeRailPanel.Visibility = seasons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReplaceItems(SeasonRail, seasons);

            // Restore the last watched or previously selected episode.
            VideoItem? resumeVideo = _seriesVideos.FirstOrDefault(video =>
                string.Equals(video.Id, _resume?.VideoId, StringComparison.Ordinal));
            var savedId = PrototypeSettings.GetSelectedEpisode(item.Id);
            // Fall back to the first regular episode when no saved selection exists.
            var defaultVideo = _seriesVideos.FirstOrDefault(video => video.Id == savedId) ?? resumeVideo
                ?? _seriesVideos.FirstOrDefault(video => GetSeasonNumber(video) == 1 && GetEpisodeNumber(video) == 1)
                ?? _seriesVideos.FirstOrDefault(video => GetSeasonNumber(video) > 0)
                ?? _seriesVideos.FirstOrDefault();

            if (defaultVideo is not null)
            {
                var seasonNumber = GetSeasonNumber(defaultVideo);
                SeasonRail.SelectedItem = seasons.FirstOrDefault(season => season.Number == seasonNumber);
                SetActiveSeason(seasonNumber);
                PopulateEpisodes(seasonNumber, defaultVideo);
            }
            else
            {
                EpisodeRail.Items.Clear();
                _selectedVideo = null;
            }
        }
        finally
        {
            _isUpdatingSelectors = false;
        }

        UpdateHeroPlayLabel();
        if (isSeries) ResetEpisodeSources();
        ConfigureControllerFocus();
    }

    /// <summary>
    /// Set active season.
    /// </summary>
    private void SetActiveSeason(int seasonNumber)
    {
        // Update the visual selection state of the season rail.
        foreach (var season in SeasonRail.Items.OfType<SeasonOption>())
            season.SetSelected(season.Number == seasonNumber);
    }

    /// <summary>
    /// Populate the episode selector for the requested season.
    /// </summary>
    private void PopulateEpisodes(int seasonNumber, VideoItem? preferred = null)
    {
        var episodes = _seriesVideos
            .Where(video => GetSeasonNumber(video) == seasonNumber)
            .OrderBy(GetEpisodeNumber)
            .ToList();

        var fallbackThumbnail = Uri.TryCreate(_item?.Background, UriKind.Absolute, out var uri) ? uri : null;
        // Generate episode tiles with available resume progress.
        var options = episodes.Select(video => new EpisodeOption(video, fallbackThumbnail,
            _resume?.VideoId == video.Id ? _resume.Percent : 0)).ToList();
        ReplaceItems(EpisodeRail, options);
        // Preserve the preferred episode or choose a sensible default.
        var selected = preferred is not null && episodes.Any(video => video.Id == preferred.Id)
            ? episodes.First(video => video.Id == preferred.Id)
            : episodes.FirstOrDefault(video => video.Id == _resume?.VideoId)
              ?? episodes.FirstOrDefault(video => GetEpisodeNumber(video) == 1)
              ?? episodes.FirstOrDefault();

        EpisodeRail.SelectedItem = options.FirstOrDefault(option => option.Video == selected);
        _selectedVideo = selected;
        UpdateHeroPlayLabel();
        ConfigureControllerFocus();
    }

    /// <summary>
    /// Get season number.
    /// </summary>
    private int GetSeasonNumber(VideoItem video)
    {
        // Prefer explicit season metadata before parsing the identifier.
        if (video.Season.HasValue)
            return video.Season.Value;

        if (_item is not null && EpisodeIdentity.TryParse(_item.Id, video.Id, out var season, out _))
            return season;

        return 1;
    }

    /// <summary>
    /// Get episode number.
    /// </summary>
    private int GetEpisodeNumber(VideoItem video)
    {
        // Prefer explicit episode metadata before parsing the identifier.
        if (video.Episode.HasValue)
            return video.Episode.Value;

        if (_item is not null && EpisodeIdentity.TryParse(_item.Id, video.Id, out _, out var episode))
            return episode;

        return int.MaxValue;
    }

    /// <summary>
    /// Keep the hero action synchronized with the selected episode; movies use a generic Play action.
    /// </summary>
    private void UpdateHeroPlayLabel()
    {
        if (_item is null) return;
        if (!string.Equals(_item.Type, "series", StringComparison.OrdinalIgnoreCase))
        {
            SelectedEpisodeText.Text = string.Empty;
            SelectedEpisodeText.Visibility = Visibility.Collapsed;
            LoadStreamsButton.Content = "Play";
            return;
        }

        if (_selectedVideo is VideoItem selectedVideo &&
            (EpisodeIdentity.TryParse(_item.Id, selectedVideo.Id, out _, out _) ||
             GetEpisodeNumber(selectedVideo) != int.MaxValue))
        {
            var season = GetSeasonNumber(selectedVideo);
            var episode = GetEpisodeNumber(selectedVideo);
            var seasonText = season == 0 ? "Specials" : $"Season {season}";
            var episodeTitle = selectedVideo.DisplayEpisodeTitle;

            SelectedEpisodeText.Text = $"{seasonText}  •  Episode {episode}: {episodeTitle}";
            SelectedEpisodeText.Visibility = Visibility.Visible;
            LoadStreamsButton.Content = $"Play S{season} E{episode}";
        }
        else
        {
            SelectedEpisodeText.Text = "Select a season and episode";
            SelectedEpisodeText.Visibility = Visibility.Visible;
            LoadStreamsButton.Content = "Choose an episode";
        }
    }

    /// <summary>
    /// Configure directional focus between the details page controls.
    /// </summary>
    private void ConfigureControllerFocus()
    {
        // Explicit focus paths make directional TV navigation predictable.
        LoadStreamsButton.XYFocusRight = LibraryButton;
        LibraryButton.XYFocusLeft = LoadStreamsButton;

        var hasSeries = SeriesSelectionPanel.Visibility == Visibility.Visible;
        var hasEpisodes = EpisodeRail.Items.Count > 0;
        Control firstContent = hasSeries ? (Control)SeasonRail : StreamList;
        LoadStreamsButton.XYFocusDown = firstContent;
        LibraryButton.XYFocusDown = firstContent;

        SeasonRail.XYFocusDown = hasEpisodes ? EpisodeRail : StreamList;
        SeasonRail.XYFocusUp = LoadStreamsButton;
        EpisodeRail.XYFocusUp = SeasonRail;
        EpisodeRail.XYFocusDown = StreamList;
        StreamList.XYFocusUp = hasEpisodes ? EpisodeRail : hasSeries ? SeasonRail : LoadStreamsButton;
        BackButton.XYFocusDown = LoadStreamsButton;
    }

    /// <summary>
    /// Go back.
    /// </summary>
    private void GoBack(object sender, RoutedEventArgs e) => GoBack();

    /// <summary>
    /// Go back.
    /// </summary>
    private void GoBack()
    {
        if (Frame.CanGoBack) Frame.GoBack();
    }

    /// <summary>
    /// Season item click.
    /// </summary>
    private void SeasonItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SeasonOption season)
            SeasonRail.SelectedItem = season;
    }

    /// <summary>
    /// Changing season invalidates previously discovered episode-specific streams.
    /// </summary>
    private void SeasonSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingSelectors || _item is null ||
            SeasonRail.SelectedItem is not SeasonOption season)
            return;

        _isUpdatingSelectors = true;
        try
        {
            PopulateEpisodes(season.Number);
            SetActiveSeason(season.Number);
        }
        finally
        {
            _isUpdatingSelectors = false;
        }

        if (_selectedVideo is not null) PrototypeSettings.SaveSelectedEpisode(_item.Id, _selectedVideo.Id);
        ResetEpisodeSources();
    }

    /// <summary>
    /// Episode item click.
    /// </summary>
    private async void EpisodeItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not EpisodeOption option) return;
        EpisodeRail.SelectedItem = option;
        if (_request is null && StreamList.Items.Count == 0)
            await LoadStreamsAsync();
    }

    /// <summary>
    /// Episode changes invalidate provider results for the previous episode.
    /// </summary>
    private void EpisodeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingSelectors || EpisodeRail.SelectedItem is not EpisodeOption option)
            return;
        var video = option.Video;
        if (string.Equals(_selectedVideo?.Id, video.Id, StringComparison.Ordinal))
            return;

        _selectedVideo = video;
        if (_item is not null) PrototypeSettings.SaveSelectedEpisode(_item.Id, video.Id);
        UpdateHeroPlayLabel();
        ResetEpisodeSources();
    }

    /// <summary>
    /// Cancel obsolete provider requests and clear results when the selected episode changes.
    /// </summary>
    private void ResetEpisodeSources()
    {
        _request?.Cancel();
        _request = null;
        _resultsVideoId = null;
        StreamList.Items.Clear();
        BusyIndicator.IsActive = false;
        LoadStreamsButton.IsEnabled = GetSelectedVideoId() is not null;
        StreamsHeading.Text = _selectedVideo is null ? "Streams" : $"Streams for {_selectedVideo.EpisodeBadge}";
        StreamStatusText.Text = LoadStreamsButton.IsEnabled
            ? "Select the episode to see sources, or choose Play."
            : "No verified episode is available.";
    }

    /// <summary>
    /// Resolve the exact movie or episode identifier required by streaming providers.
    /// </summary>
    private string? GetSelectedVideoId()
    {
        if (_item is null) return null;
        if (!string.Equals(_item.Type, "series", StringComparison.OrdinalIgnoreCase))
            return _item.Id;

        return EpisodeIdentity.Resolve(_item.Id, (EpisodeRail.SelectedItem as EpisodeOption)?.Video);
    }

    /// <summary>
    /// Play first stream.
    /// </summary>
    private async void PlayFirstStream(object sender, RoutedEventArgs e)
    {
        // Play the first available ranked result or discover sources first.
        if (StreamList.Items.Count > 0 && StreamList.Items[0] is StreamItem first)
        {
            await PlaySelectedStreamAsync(first);
            return;
        }

        var requestedId = GetSelectedVideoId();
        if (_request is not null || !await LoadStreamsAsync()) return;
        if (ReferenceEquals(Frame?.Content, this) && requestedId == _resultsVideoId && StreamList.Items.Count > 0 && StreamList.Items[0] is StreamItem available)
            await PlaySelectedStreamAsync(available);
    }

    /// <summary>
    /// Toggle library.
    /// </summary>
    private async void ToggleLibrary(object sender, RoutedEventArgs e)
    {
        if (_item is null) return;
        var accountId = PrototypeSettings.ActiveAccountId;
        try
        {
            // Persist locally before synchronizing the account.
            var added = PrototypeSettings.ToggleLibrary(_item);
            DiagnosticsService.Current.Info("library", $"{(added ? "Added" : "Removed")} {_item.Id}");
            UpdateLibraryButton();
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("library", "Could not save library change: " + exception.Message);
            return;
        }

        if (accountId is null) return;
        try
        {
            var session = _accountClient.TryGetSession();
            if (session is not null)
            {
                var user = await _accountClient.GetUserAsync(session.AuthKey);
                if (string.Equals(user.Id, accountId, StringComparison.Ordinal))
                    await AccountLibrarySync.SyncAsync(_accountClient, accountId, session.AuthKey);
            }
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("library", "Library change will retry on the next account sync: " + exception.Message);
        }
    }
    /// <summary>
    /// Update library button.
    /// </summary>
    private void UpdateLibraryButton()
    {
        if (_item is not null)
            LibraryButton.Content = PrototypeSettings.IsInLibrary(_item.Id)
                ? "Remove from Library" : "Add to Library";
    }

    /// <summary>
    /// Query configured providers and progressively append unique playable results.
    /// </summary>
    private async Task<bool> LoadStreamsAsync()
    {
        if (_item is null) return false;

        var videoId = GetSelectedVideoId();
        _resultsVideoId = null;
        StreamsHeading.Text = _selectedVideo is null ? "Streams" : $"Streams for {_selectedVideo.EpisodeBadge}";
        if (string.IsNullOrWhiteSpace(videoId))
        {
            _request?.Cancel();
            StreamList.Items.Clear();
            BusyIndicator.IsActive = false;
            LoadStreamsButton.IsEnabled = true;
            StreamStatusText.Text = string.Equals(_item.Type, "series", StringComparison.OrdinalIgnoreCase)
                ? "No verified episode is selected. Add-ons have not been queried."
                : "No playable item is selected.";
            return false;
        }

        DiagnosticsService.Current.Info("streams", $"Loading {_item.Type} streams for exact video ID {videoId}");
        // Clear obsolete episode results before discovery.
        var addons = PrototypeSettings.GetStreamAddons();
        _request?.Cancel();
        StreamList.Items.Clear();

        if (addons.Count == 0)
        {
            BusyIndicator.IsActive = false;
            LoadStreamsButton.IsEnabled = true;
            StreamStatusText.Text = "Add a compatible provider from Add-ons, or sign in to sync your configured providers.";
            return false;
        }

        var request = new CancellationTokenSource();
        _request = request;
        var cancellationToken = request.Token;
        BusyIndicator.IsActive = true;
        LoadStreamsButton.IsEnabled = false;
        StreamStatusText.Text = $"Searching {addons.Count} add-on(s) for {videoId}…";

        var type = _item.Type;
        var remaining = addons.Count;
        var timedOut = 0;
        var failed = 0;
        var streams = new ObservableCollection<StreamItem>();
        var identities = new HashSet<string>(StringComparer.Ordinal);


        try
        {
            // Query providers concurrently with per-provider timeouts.
            await foreach (var result in StreamQueries.FetchAsync(addons, videoId,
                (addon, id, token) => _client.GetStreamsAsync(addon, type, id, token),
                TimeSpan.FromSeconds(12), cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                remaining--;
                if (result.Status == ProviderStatus.TimedOut) timedOut++;
                if (result.Status == ProviderStatus.Failed) failed++;
                // Append ranked provider batches without replacing existing focused containers.
                // Deduplicate results while preserving ranking within each provider batch.
                foreach (var stream in OrderAndDeduplicateStreams(result.Streams.Where(IsPlayable)))
                    if (identities.Add(StreamIdentity(stream)))
                    {
                        StreamList.Items.Add(stream);
                        streams.Add(stream);
                    }
                _resultsVideoId = result.VideoId;
                LoadStreamsButton.IsEnabled = streams.Count > 0;
                // Report discovery progress as providers respond.
                StreamStatusText.Text = DescribeStreams(streams, remaining > 0);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var playable = streams;
            StreamStatusText.Text = playable.Count == 0
                ? $"No playable streams found for {videoId}. Try another episode or check Add-ons."
                : DescribeStreams(playable, checkingProviders: false) +
                  (PrototypeSettings.GetWatchProgress(_item.Type, _item.Id, videoId) is WatchProgress progress
                      ? $"  •  Resume available: {progress.RemainingText}"
                      : "");
            if (failed + timedOut == addons.Count) StreamStatusText.Text = "No providers responded successfully.";
            if (timedOut > 0) StreamStatusText.Text += $"  Timed out: {timedOut}.";
            if (failed > 0) StreamStatusText.Text += $"  Failed: {failed}.";
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                BusyIndicator.IsActive = false;
                LoadStreamsButton.IsEnabled = true;
                _request = null;
            }
            request.Dispose();
        }
    }

    /// <summary>
    /// Determine whether a stream candidate can be offered for playback.
    /// </summary>
    private static bool IsPlayable(StreamItem stream) =>
        stream.Resolution.Kind is StreamResolutionKind.NativeDirect or StreamResolutionKind.RequiresStreamingService;

    /// <summary>
    /// Generate a concise user-facing summary of the current stream set.
    /// </summary>
    private static string DescribeStreams(IReadOnlyCollection<StreamItem> streams, bool checkingProviders)
    {
        var direct = streams.Count(stream => stream.Resolution.Kind == StreamResolutionKind.NativeDirect);
        var service = streams.Count(stream => stream.Resolution.Kind == StreamResolutionKind.RequiresStreamingService);
        var parts = new List<string>();
        if (direct > 0) parts.Add($"{direct} direct");
        if (service > 0) parts.Add($"{service} server-backed");
        if (parts.Count == 0)
            return checkingProviders ? "Checking add-ons…" : "No playable streams found.";

        var status = string.Join(" + ", parts) + " stream(s) found";
        if (service > 0 && PrototypeSettings.GetStreamingServiceUrl() is null)
            status += ". Connect a compatible streaming service to play server-backed sources.";
        if (checkingProviders) status += "  •  Checking more add-ons…";
        return status;
    }

    /// <summary>
    /// Apply playback ranking rules before collapsing duplicate entries.
    /// </summary>
    private static List<StreamItem> OrderAndDeduplicateStreams(IEnumerable<StreamItem> streams) =>
        StreamPlaybackOrder.Order(streams)
            .GroupBy(StreamIdentity, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();

    /// <summary>
    /// Generate a deduplication key for a stream candidate.
    /// </summary>
    private static string StreamIdentity(StreamItem stream)
    {
        if (stream.Resolution.PlaybackUri is not null)
            return stream.Resolution.PlaybackUri.AbsoluteUri;
        if (!string.IsNullOrWhiteSpace(stream.InfoHash))
            return $"torrent:{stream.InfoHash}:{stream.FileIndex}";
        if (!string.IsNullOrWhiteSpace(stream.Url)) return stream.Url;
        return $"{stream.Provider}:{stream.Name}:{stream.Title}:{stream.Description}";
    }

    /// <summary>
    /// Stream container changing.
    /// </summary>
    private void StreamContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || args.ItemIndex != 0) return;
        args.ItemContainer.XYFocusUp = EpisodeRail.Items.Count > 0
            ? EpisodeRail
            : LoadStreamsButton;
    }

    /// <summary>
    /// Play stream.
    /// </summary>
    private async void PlayStream(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is StreamItem stream)
            await PlaySelectedStreamAsync(stream);
    }

    /// <summary>
    /// Resolve the selected stream and initiate playback.
    /// </summary>
    private async Task PlaySelectedStreamAsync(StreamItem stream)
    {
        if (_item is null || _isOpeningStream) return;
        var selectedVideoId = GetSelectedVideoId();
        // Reject stale results for a previously selected episode.
        if (string.IsNullOrWhiteSpace(selectedVideoId) || selectedVideoId != _resultsVideoId || !StreamList.Items.Contains(stream))
        {
            StreamStatusText.Text = "Choose a valid episode before playing a series stream.";
            return;
        }

        DiagnosticsService.Current.Info("streams",
            $"Selected {stream.Provider} source for exact video ID {selectedVideoId}");
        // Remember the source for focus restoration after playback.
        _returnSource = stream;
        _isOpeningStream = true;
        StreamList.IsEnabled = false;
        LoadStreamsButton.IsEnabled = false;
        StreamStatusText.Text = stream.Resolution.Kind == StreamResolutionKind.NativeDirect
            ? "Opening stream…"
            : "Preparing stream through Stremio Service…";

        // Native streams can launch without a playback server.
        if (stream.Resolution.Kind == StreamResolutionKind.NativeDirect &&
            stream.Resolution.PlaybackUri is not null)
        {
            OpenPlayer(new PlaybackRequest(stream.Resolution.PlaybackUri, _item.Name,
                stream.Provider, _item, selectedVideoId));
            return;
        }

        // Server-backed streams require a configured playback service.
        if (stream.Resolution.Kind == StreamResolutionKind.RequiresStreamingService)
        {
            var serviceUrl = PrototypeSettings.GetStreamingServiceUrl();
            if (serviceUrl is null)
            {
                await new ContentDialog
                {
                    Title = "Connect your playback server",
                    Content = "Open Server under Developer / Advanced, connect your server, then try this stream again.",
                    CloseButtonText = "OK"
                }.ShowAsync();
                ResetStreamOpening();
                return;
            }

            OpenPlayer(new StreamPlaybackRequest(stream, serviceUrl, _item.Name,
                _item, selectedVideoId));
            return;
        }

        await new ContentDialog
        {
            Title = "Stream cannot be played",
            Content = stream.Resolution.Label + ". Choose a native stream or configure a compatible streaming service.",
            CloseButtonText = "Choose another stream"
        }.ShowAsync();
        ResetStreamOpening();
    }

    /// <summary>
    /// Open player.
    /// </summary>
    private void OpenPlayer(object request)
    {
        try
        {
            if (Frame.Navigate(typeof(PlayerPage), request)) return;
            throw new InvalidOperationException("The player page could not be opened.");
        }
        catch (Exception exception)
        {
            ResetStreamOpening();
            StreamStatusText.Text = "Could not open player: " + exception.Message;
            DiagnosticsService.Current.Error("player-navigation", exception.ToString());
        }
    }

    /// <summary>
    /// Restores the UI after a playback attempt completes or fails.
    /// </summary>
    private void ResetStreamOpening()
    {
        _isOpeningStream = false;
        StreamList.IsEnabled = true;
        LoadStreamsButton.IsEnabled = true;
    }
}



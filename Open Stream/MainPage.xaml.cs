using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Open_Stream.Models;
using Open_Stream.Controls;
using Open_Stream.Services;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.SpeechRecognition;
using Windows.System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;
namespace Open_Stream
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a <see cref="Frame">.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private readonly StremioAddonClient _client = new();
        private readonly StremioAccountClient _accountClient = new();
        private readonly StremioStreamingServiceClient _streamingServiceClient = new();
        private CancellationTokenSource? _request;
        private CancellationTokenSource? _serverRequest;
        private CancellationTokenSource? _posterRequest;
        private CancellationTokenSource? _voiceRequest;
        private PosterCard? _focusedCard;
        private MetaItem? _featuredItem; 
        private readonly DispatcherTimer _featuredTimer = new() { Interval = TimeSpan.FromSeconds(8) };
        private readonly List<MetaItem> _featuredItems = new();
        private int _featuredIndex;
        private bool _featuredActive;

        private void AddFeaturedItems(IEnumerable<MetaItem> items)
        {
            foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i.Background)).Take(4))
                if (!_featuredItems.Any(i => i.Id == item.Id && i.Type == item.Type))
                    _featuredItems.Add(item);
            if (_featuredItems.Count == 0 && items.FirstOrDefault() is MetaItem fallback)
                _featuredItems.Add(fallback);
            if (_featuredItem is null && _featuredItems.Count > 0)
                ShowFeatured(0, false);
        }

        private void RotateFeatured(object sender, object e)
        {
            if (!_featuredActive || _featuredItems.Count < 2 || HomeShelves.Visibility != Visibility.Visible)
                return;
            for (var element = FocusManager.GetFocusedElement() as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
                if (ReferenceEquals(element, FeaturedHero)) return;
            for (DependencyObject element = HomeShelves; element != null; element = VisualTreeHelper.GetParent(element))
                if (element is UIElement ui && ui.Visibility != Visibility.Visible) return;
            ShowFeatured((_featuredIndex + 1) % _featuredItems.Count, true);
        }

        private void ShowFeatured(int index, bool animate)
        {
            _featuredIndex = index;
            var featured = _featuredItems[index];
            _featuredItem = featured;
            FeaturedTitleText.Text = featured.Name;
            FeaturedMetadataText.Text = string.Join("  |  ", new[] { featured.ReleaseInfo, featured.Type == "series" ? "Series" : "Movie", string.IsNullOrWhiteSpace(featured.ImdbRating) ? null : "Rating " + featured.ImdbRating }.Where(value => !string.IsNullOrWhiteSpace(value)));
            FeaturedDescriptionText.Text = string.IsNullOrWhiteSpace(featured.Description) ? "Explore more from your configured add-ons." : featured.Description;
            FeaturedArtwork.Source = null;
            if (Uri.TryCreate(featured.Background ?? featured.Poster, UriKind.Absolute, out var artworkUri) &&
                (artworkUri.Scheme == Uri.UriSchemeHttp || artworkUri.Scheme == Uri.UriSchemeHttps))
                FeaturedArtwork.Source = new BitmapImage(artworkUri) { DecodePixelWidth = 1600 };
            FeaturedIndicators.Children.Clear();
            for (int i = 0; i < _featuredItems.Count; i++)
                FeaturedIndicators.Children.Add(new Windows.UI.Xaml.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(i == index ? Windows.UI.Colors.White : Windows.UI.Colors.SlateGray) });
            if (animate)
            {
                var fade = new Windows.UI.Xaml.Media.Animation.DoubleAnimation { From = 0.25, To = 0.96, Duration = new Duration(TimeSpan.FromMilliseconds(350)), EnableDependentAnimation = true };
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, FeaturedArtwork);
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
                var storyboard = new Windows.UI.Xaml.Media.Animation.Storyboard();
                storyboard.Children.Add(fade);
                storyboard.Begin();
            }
        }

        private readonly BoundedCache<string, MetaItem> _metadataCache = new(100, TimeSpan.FromMinutes(30));
        private bool _startupCompleted;
        private Button? _firstKeyboardKey;
        private readonly DispatcherTimer _memoryTimer = new() { Interval = TimeSpan.FromSeconds(2) };
        private Control? _lastFocusedItem;
        private bool _isSignedIn;
        private bool _isSyncing;
        private bool _discoverHasResults;
        private readonly Dictionary<string, AddonManifest> _addonMetadata = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _addonMetadataFailures = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _addonMetadataRequest;

        public ObservableCollection<DiagnosticEntry> Diagnostics => DiagnosticsService.Current.Entries;

        /// <summary>
        /// Initialize the discovery interface, loading placeholders and page event handlers.
        /// </summary>
        public MainPage()
        {
            try
            {
                InitializeComponent();

                AddonUrlsBox.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(AddonUrlsBoxKeyDown), true);
                AddonSyncAccountButton.XYFocusRight = AddProviderButton;
                AddonSyncAccountButton.XYFocusDown = AddonCards;
                AddProviderButton.XYFocusLeft = AddonSyncAccountButton;
                AddProviderButton.XYFocusDown = AddonCards;
                AddonUrlsBox.XYFocusDown = SaveProvidersButton;
                SaveProvidersButton.XYFocusUp = AddonUrlsBox;
                SaveProvidersButton.XYFocusRight = SyncProvidersButton;
                SyncProvidersButton.XYFocusUp = AddonUrlsBox;
                SyncProvidersButton.XYFocusLeft = SaveProvidersButton;
                AddonUrlsBox.Text = "";

                UpdateAddonSummary();
                StreamingServiceUrlBox.Text = PrototypeSettings.GetStreamingServiceUrlText();
                StreamingServerUrlText.Text = PrototypeSettings.GetStreamingServiceUrlText();
                SelectComboItem(StreamingCacheCombo, PrototypeSettings.GetStreamingCache());
                LocalFilesAddonToggle.IsOn = PrototypeSettings.GetLocalFilesAddonEnabled();
                SelectComboItem(RemoteHttpsCombo, PrototypeSettings.GetRemoteHttpsMode());
                SelectComboItem(TorrentProfileCombo, PrototypeSettings.GetTorrentProfile());
                PosterAnimationsToggle.IsOn = PrototypeSettings.GetPosterAnimationsEnabled();

                BuildSearchKeyboard();
                for (int i = 0; i < 8; i++)
                {
                    MovieSkeletons.Items.Add(i.ToString());
                    SeriesSkeletons.Items.Add(i.ToString());
                }
                _memoryTimer.Tick += (_, _) => UpdateMemory();
                NavigationCacheMode = NavigationCacheMode.Required;
                Loaded += PageLoaded;
                _featuredTimer.Tick += RotateFeatured;
                Unloaded += (_, _) => { _featuredActive = false; _featuredTimer.Stop(); };
            }
            catch (Exception ex)
            {
                App.WriteStartupCrash("MainPage.ctor", ex);
                throw;
            }
        }

        /// <summary>
        /// Handle page activation and initialize the current navigation context.
        /// </summary>
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _featuredActive = true; _featuredTimer.Start();
            RefreshContinueWatching();
            // Returning from Details/Player should restore the last content position.
            // If that virtualized control has been recycled, fall back to the Home tab
            // instead of leaving gamepad focus on a detached element.
            if (_lastFocusedItem is not null && _lastFocusedItem.IsEnabled &&
                _lastFocusedItem.Visibility == Visibility.Visible &&
                _lastFocusedItem.Focus(FocusState.Programmatic))
                return;

            _lastFocusedItem = null;
            Shell?.FocusContent();
        }

        /// <summary>
        /// Handle page deactivation and release page-specific work.
        /// </summary>
        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _request?.Cancel();
            _serverRequest?.Cancel();
            _posterRequest?.Cancel();
            _voiceRequest?.Cancel();
            _featuredActive = false; _featuredTimer.Stop();
            base.OnNavigatedFrom(e);
        }

        /// <summary>
        /// Page loaded.
        /// </summary>
        private async void PageLoaded(object sender, RoutedEventArgs e)
        {
            if (_startupCompleted) return;
            _startupCompleted = true;
            Shell?.FocusContent();
            // Catalog and server checks are independent, so start both without making
            // the first screen wait for a sleeping hosted server.
            _ = LoadHomeAsync();
            _ = CheckSavedServerAsync();
            var cachedProfile = PrototypeSettings.GetProfileCache();
            _isSyncing = true;
            try
            {
                var session = await _accountClient.RestoreSessionAsync();
                if (session is not null)
                {
                    SetAccountStatus($"Signed in as {session.Email}. Session verified by Stremio.", AccountStatus.Success);
                    var user = session.User!;
                    ActivateAccount(user, session.Email, cachedProfile?.Id == user.Id ? cachedProfile.AddonCount : 0);
                    await SyncAccountAddonsAsync(session.AuthKey, user.Id, CancellationToken.None);
                }
                else
                {
                    SetAccountStatus("Not signed in", AccountStatus.Neutral);
                    UpdateAccountNavigation(false);
                }
            }
            catch (Exception exception)
            {
                SetAccountStatus("Startup account sync failed. Check your connection, then try Sync add-ons.", AccountStatus.Error);
                DiagnosticsService.Current.Warn("account", "Startup account sync failed: " + exception.Message);
            }
            finally { _isSyncing = false; }
        }

        /// <summary>
        /// Load the home catalog and populate the content shelves.
        /// </summary>
        private async Task LoadHomeAsync()
        {
            RefreshContinueWatching();
            BeginRequest("Loading public catalogs...");
            var request = _request!;
            HomeLoadingPanel.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            HomeShelves.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            try
            {
                var movies = LoadShelfAsync("movie");
                var series = LoadShelfAsync("series");
                var counts = await Task.WhenAll(movies, series);
                request.Token.ThrowIfCancellationRequested();
                if (counts.All(count => count < 0))
                    throw new InvalidOperationException("Both catalogs are unavailable.");
                NetworkStatusText.Text = $"Loaded {counts.Sum(count => Math.Max(0, count))} catalog items" +
                    (counts.Any(count => count < 0) ? " · Some titles unavailable" : "");
                DiagnosticsService.Current.Info("catalog", NetworkStatusText.Text);

                async Task<int> LoadShelfAsync(string type)
                {
                    try
                    {
                        var items = await _client.GetCatalogAsync(type, cancellationToken: request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        if (type == "movie")
                        {
                            ReplaceItems(MovieGrid, items.Take(8).ToList());
                            ReplaceItems(TrendingMoviesGrid, items.Skip(8).Take(8).ToList());
                            TrendingMoviesShelf.Visibility = TrendingMoviesGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                        }
                        else
                        {
                            ReplaceItems(SeriesGrid, items.Take(12).ToList());
                            PopularSeriesShelf.Visibility = SeriesGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                        }
                        AddFeaturedItems(items);
                        UpdateHomeGridColumns(ContentSurface.ActualWidth);
                        if (items.Count > 0)
                        {
                            HomeShelves.Visibility = Visibility.Visible;
                            HomeLoadingPanel.Visibility = Visibility.Collapsed;
                        }
                        return items.Count;
                    }
                    catch (OperationCanceledException) when (request.IsCancellationRequested) { throw; }
                    catch (Exception exception)
                    {
                        DiagnosticsService.Current.Warn("catalog", type + " catalog: " + exception.Message);
                        return -1;
                    }
                }
                var empty = MovieGrid.Items.Count + TrendingMoviesGrid.Items.Count + SeriesGrid.Items.Count + ContinueWatchingGrid.Items.Count == 0;
                HomeShelves.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                HomeUnavailablePanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                HomeStateTitle.Text = "No titles found yet";
                HomeStateText.Text = "Try refreshing the catalog in a moment.";
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                NetworkStatusText.Text = "Catalog unavailable";
                DiagnosticsService.Current.Error("catalog", exception.Message);
                HomeStateTitle.Text = "We couldn't load your movies and series";
                HomeStateText.Text = "Check your internet connection, then try again.";
                HomeUnavailablePanel.Visibility = Visibility.Visible;
                HomeShelves.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (ContinueWatchingGrid.Items.Count > 0)
                {
                    HomeUnavailablePanel.Visibility = Visibility.Collapsed;
                    PageSubtitle.Text = "Your saved progress is available. Use Refresh to retry popular titles.";
                }
            }
            finally
            {
                // A newer navigation or refresh may already own _request. Only the
                // request that is still current may hide the shared loading state.
                if (ReferenceEquals(_request, request))
                {
                    HomeLoadingPanel.Visibility = Visibility.Collapsed;
                    EndRequest();
                }
            }
        }

        /// <summary>
        /// Search.
        /// </summary>
        private async void Search(object sender, RoutedEventArgs e) => await SearchAsync();

        /// <summary>
        /// Search box key down.
        /// </summary>
        private async void SearchBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                await SearchAsync();
            }
        }

        /// <summary>
        /// Main page key down.
        /// </summary>
        private void MainPageKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.GamepadY) return;
            e.Handled = true;
            OpenSection("Search");
            SearchBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Set discover results visible.
        /// </summary>
        private void SetDiscoverResultsVisible(bool visible)
        {
            _discoverHasResults = visible;
            DiscoverSuggestions.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            DiscoverGrid.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Search asynchronously.
        /// </summary>
        private async Task SearchAsync()
        {
            var query = SearchBox.Text.Trim();
            if (query.Length == 0)
            {
                DiscoverStatusText.Text = "Enter a movie or series title to search.";
                return;
            }
            Shell?.SelectSection("Discover");
            ShowPanel(DiscoverPanel, "Discover", "Find your next movie or series");
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(true);
            InputPane.GetForCurrentView().TryHide();
            BeginRequest("Searching...");
            var request = _request!;
            DiscoverStatusText.Text = $"Searching for \"{query}\"...";
            DiscoverGrid.Items.Clear();
            try
            {
                var movies = _client.GetCatalogAsync("movie", search: query, cancellationToken: request.Token);
                var series = _client.GetCatalogAsync("series", search: query, cancellationToken: request.Token);
                await Task.WhenAll(movies, series);
                request.Token.ThrowIfCancellationRequested();
                ReplaceItems(DiscoverGrid, movies.Result.Concat(series.Result).ToList());
                NetworkStatusText.Text = $"{DiscoverGrid.Items.Count} search results";
                DiscoverStatusText.Text = DiscoverGrid.Items.Count == 0
                    ? $"No matches for \"{query}\". Try another title or a shorter name."
                    : $"Results for \"{query}\"";
                if (DiscoverGrid.Items.Count > 0) DiscoverGrid.Focus(FocusState.Programmatic);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Error("search", exception.Message);
                DiscoverStatusText.Text = "Search couldn't connect. Check your internet connection and try again.";
            }
            finally
            {
                if (ReferenceEquals(_request, request)) EndRequest();
            }
        }

        /// <summary>
        /// Construct the on-screen keyboard for controller-driven search.
        /// </summary>
        private void BuildSearchKeyboard()
        {
            var keyStyle = ResolveStyle("KeyboardKeyButtonStyle");

            foreach (var keys in new[] { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" })
            {
                var row = new Grid();
                for (var index = 0; index < keys.Length; index++)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    var button = new Button
                    {
                        Content = keys[index].ToString(),
                        Tag = keys[index].ToString().ToLowerInvariant(),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Margin = new Thickness(3, 0, 3, 0)
                    };
                    if (keyStyle is not null) button.Style = keyStyle;
                    button.Click += SearchKeyboardKey;
                    Grid.SetColumn(button, index);
                    row.Children.Add(button);
                    _firstKeyboardKey ??= button;
                }
                KeyboardRows.Children.Add(row);
            }

            var actions = new Grid();
            var labels = new[] { "Space", "Delete", "Clear", "Done" };
            for (var index = 0; index < labels.Length; index++)
            {
                actions.ColumnDefinitions.Add(new ColumnDefinition());
                var button = new Button
                {
                    Content = labels[index],
                    Tag = labels[index],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(3, 0, 3, 0)
                };
                if (keyStyle is not null) button.Style = keyStyle;
                button.Click += SearchKeyboardKey;
                Grid.SetColumn(button, index);
                actions.Children.Add(button);
            }
            KeyboardRows.Children.Add(actions);
        }

        /// <summary>
        /// Resolve style.
        /// </summary>
        private Style? ResolveStyle(string key)
        {
            if (Resources.TryGetValue(key, out var pageRes) && pageRes is Style pageStyle)
                return pageStyle;

            if (Application.Current.Resources.TryGetValue(key, out var appRes) && appRes is Style appStyle)
                return appStyle;

            DiagnosticsService.Current.Warn("ui", $"Missing XAML style resource: {key}");
            return null;
        }

        private ShellPage? Shell => Frame?.Tag as ShellPage;

        /// <summary>
        /// Open section.
        /// </summary>
        internal void OpenSection(string section)
        {
            var args = new RoutedEventArgs();
            switch (section)
            {
                case "Home": ShowHome(this, args); break;
                case "Search": ShowDiscover(this, args); break;
                case "Discover": ShowDiscover(this, args); DiscoverMovieCollectionButton.Focus(FocusState.Programmatic); break;
                case "Library": ShowLibrary(this, args); break;
                case "Add-ons": ShowAddons(this, args); break;
                case "Profile": ShowAccount(this, args); break;
                case "Settings": ShowSettings(this, args); break;
            }
            Shell?.SelectSection(section);
        }

        /// <summary>
        /// Toggle search keyboard.
        /// </summary>
        private void ToggleSearchKeyboard(object sender, RoutedEventArgs e)
        {
            var opening = SearchKeyboardPanel.Visibility != Visibility.Visible;
            SearchKeyboardPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
            DiscoverSuggestions.Visibility = opening || _discoverHasResults ? Visibility.Collapsed : Visibility.Visible;
            DiscoverGrid.Visibility = opening || !_discoverHasResults ? Visibility.Collapsed : Visibility.Visible;
            InputPane.GetForCurrentView().TryHide();
            if (opening) _firstKeyboardKey?.Focus(FocusState.Programmatic);
            else KeyboardButton.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Search keyboard key.
        /// </summary>
        private async void SearchKeyboardKey(object sender, RoutedEventArgs e)
        {
            var key = (string)((Button)sender).Tag;
            var start = SearchBox.SelectionStart;
            var length = SearchBox.SelectionLength;
            var text = SearchBox.Text;
            if (key == "Done") { await SearchAsync(); return; }
            if (key == "Clear") { SearchBox.Text = ""; return; }
            if (key == "Delete")
            {
                if (length == 0 && start > 0) { start--; length = 1; }
                SearchBox.Text = text.Remove(start, length);
                SearchBox.Select(start, 0);
                return;
            }
            var inserted = key == "Space" ? " " : key;
            SearchBox.Text = text.Remove(start, length).Insert(start, inserted);
            SearchBox.Select(start + inserted.Length, 0);
        }

        /// <summary>
        /// Voice search.
        /// </summary>
        private async void VoiceSearch(object sender, RoutedEventArgs e)
        {
            _voiceRequest?.Cancel();
            var request = new CancellationTokenSource();
            _voiceRequest = request;
            VoiceSearchButton.IsEnabled = false;
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(_discoverHasResults);
            DiscoverStatusText.Text = "Say a movie or series title...";
            try
            {
                using var recognizer = new SpeechRecognizer();
                recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.WebSearch, "titles"));
                recognizer.UIOptions.AudiblePrompt = "Say a movie or series title";
                recognizer.UIOptions.ExampleText = "For example, The Lord of the Rings";
                var compilation = await recognizer.CompileConstraintsAsync().AsTask(request.Token);
                if (compilation.Status != SpeechRecognitionResultStatus.Success)
                    throw new InvalidOperationException("Speech recognition is unavailable.");
                var result = await recognizer.RecognizeWithUIAsync().AsTask(request.Token);
                request.Token.ThrowIfCancellationRequested();
                if (result.Status == SpeechRecognitionResultStatus.Success && !string.IsNullOrWhiteSpace(result.Text))
                {
                    SearchBox.Text = result.Text;
                    _voiceRequest = null;
                    await SearchAsync();
                }
                else DiscoverStatusText.Text = "No title heard. Try Voice again or use Keyboard.";
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("voice-search", exception.Message);
                DiscoverStatusText.Text = "Voice search is unavailable. Check your microphone and speech permissions, or use Keyboard.";
            }
            finally
            {
                if (ReferenceEquals(_voiceRequest, request)) _voiceRequest = null;
                VoiceSearchButton.IsEnabled = true;
                request.Dispose();
            }
        }

        /// <summary>
        /// Configure poster containers as the virtualized list prepares or recycles them.
        /// </summary>
        private void PosterContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            container.GotFocus -= PosterGotFocus;
            container.LostFocus -= PosterLostFocus;
            if (args.InRecycleQueue)
            {
                FindPosterCard(container)?.SetFocused(false);
                return;
            }
            container.GotFocus += PosterGotFocus;
            container.LostFocus += PosterLostFocus;
            container.XYFocusLeft = null;
            container.XYFocusRight = null;
            container.XYFocusUp = null;
            container.XYFocusDown = null;
            if (args.Item is MetaItem item)
                Windows.UI.Xaml.Automation.AutomationProperties.SetName(container, item.Name);
            if (args.Phase == 0) args.RegisterUpdateCallback(PosterContainerChanging);
            else if (ReferenceEquals(sender, MovieGrid) || ReferenceEquals(sender, TrendingMoviesGrid) ||
                     ReferenceEquals(sender, SeriesGrid) || ReferenceEquals(sender, DiscoverGrid) || ReferenceEquals(sender, ContinueWatchingGrid))
                FindPosterCard(container)?.SetCardWidth(
                    ReferenceEquals(sender, DiscoverGrid) ? 180 : TvLayout.GetHomeGridCardWidth(sender.ActualWidth), ReferenceEquals(sender, ContinueWatchingGrid));

            // Let the wrap panel handle movement between poster rows. Only the
            // first row returns to its section heading and the last row advances to
            // the next section, so D-pad navigation never skips an entire row.
            if (!ReferenceEquals(sender, ContinueWatchingGrid) &&
                GetSectionHeader(sender) is Button sectionHeader)
            {
                var columns = TvLayout.GetHomeGridColumnCount(sender.ActualWidth);
                var row = args.ItemIndex / columns;
                var lastRow = Math.Max(0, (sender.Items.Count - 1) / columns);
                if (row == 0) container.XYFocusUp = sectionHeader;
                if (row == lastRow) container.XYFocusDown = GetNextSectionHeader(sender);
                if (args.ItemIndex == 0) sectionHeader.XYFocusDown = container;
            }
            else if (ReferenceEquals(sender, ContinueWatchingGrid))
            {
                if (args.ItemIndex > 0 && sender.ContainerFromIndex(args.ItemIndex - 1) is Control previous)
                    container.XYFocusLeft = previous;
                if (args.ItemIndex + 1 < sender.Items.Count &&
                    sender.ContainerFromIndex(args.ItemIndex + 1) is Control next)
                    container.XYFocusRight = next;
            }

            if (args.ItemIndex == 0 &&
                (ReferenceEquals(sender, ContinueWatchingGrid) || ContinueWatchingGrid.Items.Count == 0))
            {
                var firstSection = ContinueWatchingGrid.Items.Count > 0
                    ? ContinueWatchingHeader : RecommendedHeader;
                FeaturedPlayButton.XYFocusDown = firstSection;
                FeaturedDetailsButton.XYFocusDown = firstSection;
            }

            if (args.Phase > 0)
                FindPosterCard(container)?.SetFocused(container.FocusState != FocusState.Unfocused);
        }

        /// <summary>
        /// Get section header.
        /// </summary>
        private Button? GetSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return ContinueWatchingHeader;
            if (ReferenceEquals(grid, MovieGrid)) return RecommendedHeader;
            if (ReferenceEquals(grid, TrendingMoviesGrid)) return TrendingMoviesHeader;
            if (ReferenceEquals(grid, SeriesGrid)) return PopularSeriesHeader;
            return null;
        }

        /// <summary>
        /// Get next section header.
        /// </summary>
        private Button? GetNextSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return RecommendedHeader;
            if (ReferenceEquals(grid, MovieGrid))
            {
                if (TrendingMoviesShelf.Visibility == Visibility.Visible) return TrendingMoviesHeader;
                if (PopularSeriesShelf.Visibility == Visibility.Visible) return PopularSeriesHeader;
            }
            if (ReferenceEquals(grid, TrendingMoviesGrid) && PopularSeriesShelf.Visibility == Visibility.Visible)
                return PopularSeriesHeader;
            return null;
        }

        /// <summary>
        /// Shelf size changed.
        /// </summary>
        private void ShelfSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var shelf = (GridView)sender;
            if (ReferenceEquals(shelf, ContinueWatchingGrid))
            {
                shelf.Height = 160;
                return;
            }

            UpdateHomeShelfLayout(shelf);
        }

        /// <summary>
        /// Update home shelf layout.
        /// </summary>
        private void UpdateHomeShelfLayout(GridView shelf)
        {
            var width = shelf.ActualWidth;
            if (!double.IsFinite(width) || width <= 0) return;

            var columns = TvLayout.GetHomeGridColumnCount(width);
            var cardWidth = TvLayout.GetHomeGridCardWidth(width);
            var panel = FindItemsWrapGrid(shelf);
            if (panel is not null)
                panel.MaximumRowsOrColumns = columns;

            // The parent ScrollViewer owns vertical scrolling. Size each GridView
            // for every wrapped row so its final posters are never clipped by a
            // fixed-height inner viewport.
            var rows = shelf.Items.Count == 0 ? 1 : (int)Math.Ceiling(shelf.Items.Count / (double)columns);
            var cardHeight = (cardWidth - 28) * 1.42 + 80;
            shelf.Height = rows * cardHeight + Math.Max(0, rows - 1) * 12 + 12;

            for (var index = 0; index < shelf.Items.Count; index++)
                if (shelf.ContainerFromIndex(index) is DependencyObject container)
                    FindPosterCard(container)?.SetCardWidth(cardWidth);
        }

        /// <summary>
        /// Update home grid columns.
        /// </summary>
        private void UpdateHomeGridColumns(double width)
        {
            foreach (var grid in new[] { MovieGrid, TrendingMoviesGrid, SeriesGrid })
            {
                var gridWidth = grid.ActualWidth > 0 ? grid.ActualWidth : width;
                UpdateGridColumns(grid, gridWidth);
                UpdateHomeShelfLayout(grid);
            }
        }

        /// <summary>
        /// Update grid columns.
        /// </summary>
        private static void UpdateGridColumns(GridView grid, double width)
        {
            var panel = FindItemsWrapGrid(grid);
            if (panel is not null)
                panel.MaximumRowsOrColumns = TvLayout.GetHomeGridColumnCount(width);
        }

        /// <summary>
        /// Find items wrap grid.
        /// </summary>
        private static ItemsWrapGrid? FindItemsWrapGrid(DependencyObject root)
        {
            if (root is ItemsWrapGrid panel) return panel;
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var result = FindItemsWrapGrid(VisualTreeHelper.GetChild(root, index));
                if (result is not null) return result;
            }
            return null;
        }

        /// <summary>
        /// Viewport size changed.
        /// </summary>
        private void ViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var width = Math.Max(1, e.NewSize.Width);
            var height = Math.Max(1, e.NewSize.Height);
            var layout = TvLayout.GetViewportLayout(width, height);
            UpdateHomeGridColumns(width);
            var horizontalInset = layout.HorizontalInset;

            // Recalculate all safe areas from the effective viewport rather than
            // assuming a fixed desktop/1080p window. This also protects TV overscan.
            ContentSurface.Padding = new Thickness(horizontalInset, Math.Max(8, layout.VerticalInset * 0.45),
                horizontalInset, Math.Max(8, layout.VerticalInset * 0.45));

            HeaderActionsColumn.Width = layout.StackHeader ? new GridLength(0) : GridLength.Auto;
            Grid.SetColumn(HeaderActions, layout.StackHeader ? 0 : 1);
            Grid.SetRow(HeaderActions, layout.StackHeader ? 1 : 0);
            HeaderActions.Margin = layout.StackHeader ? new Thickness(0, 8, 0, 0) : new Thickness(0, 4, 0, 0);
            HeaderText.Margin = layout.StackHeader ? new Thickness(0) : new Thickness(0, 0, 16, 0);

            PageSubtitle.Visibility = height < 560 ? Visibility.Collapsed : Visibility.Visible;

            // Avoid leaving controller focus on a navigation target that just hid.
            var focusedControl = FocusManager.GetFocusedElement() as Control;
            if (focusedControl is not null && focusedControl.Visibility != Visibility.Visible)
                Shell?.FocusContent();

            PageTitle.FontSize = Math.Clamp(width * 0.028, 25, height < 620 ? 32 : 44);
            PageTitle.LineHeight = PageTitle.FontSize * 1.3;
            PageSubtitle.FontSize = width < 1100 ? 14 : width < 1500 ? 16 : 19;
            FeaturedHero.Height = Math.Clamp(height * 0.32, 250, 320);
            FeaturedTitleText.FontSize = Math.Clamp(width * 0.032, 28, 48);
            FeaturedDescriptionText.FontSize = width < 1000 ? 14 : 17;

            var contentWidth = Math.Max(1, width - horizontalInset * 2);
            var compactSearch = contentWidth < 620;
            Grid.SetColumnSpan(SearchBox, compactSearch ? 4 : 1);
            foreach (var button in new[] { SearchSubmitButton, KeyboardButton, VoiceSearchButton })
            {
                Grid.SetRow(button, compactSearch ? 1 : 0);
                button.Margin = new Thickness(compactSearch ? 8 : 10, compactSearch ? 8 : 0, 0, 0);
            }
            var stackCollections = contentWidth < 620;
            DiscoverBrowseActions.RowSpacing = stackCollections ? 16 : 0;
            Grid.SetColumnSpan(DiscoverMovieCollectionButton, stackCollections ? 2 : 1);
            Grid.SetColumn(DiscoverSeriesCollectionButton, stackCollections ? 0 : 1);
            Grid.SetColumnSpan(DiscoverSeriesCollectionButton, stackCollections ? 2 : 1);
            Grid.SetRow(DiscoverSeriesCollectionButton, stackCollections ? 1 : 0);
            SearchKeyboardPanel.MaxHeight = Math.Max(90, Math.Min(260, height * 0.34));

            // The hero remains prominent without consuming the entire short window.
            FeaturedHero.Height = Math.Clamp(height * 0.32, 250, 320);
            FeaturedTitleText.FontSize = Math.Clamp(width * 0.032, 25, 44);
            FeaturedDescriptionText.Visibility = height < 620 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Find poster card.
        /// </summary>
        private static PosterCard? FindPosterCard(DependencyObject root)
        {
            if (root is PosterCard card) return card;
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var found = FindPosterCard(VisualTreeHelper.GetChild(root, index));
                if (found is not null) return found;
            }
            return null;
        }

        /// <summary>
        /// Poster got focus.
        /// </summary>
        private async void PosterGotFocus(object sender, RoutedEventArgs e)
        {
            var card = FindPosterCard((DependencyObject)sender);
            if (card?.Item is not MetaItem item) return;
            _focusedCard?.SetFocused(false);
            _focusedCard = card;
            card.SetFocused(true);
            _posterRequest?.Cancel();
            var request = new CancellationTokenSource();
            _posterRequest = request;
            var key = $"{item.Type}/{item.Id}";
            try
            {
                if (!_metadataCache.TryGetValue(key, out var details))
                {
                    if (!string.IsNullOrWhiteSpace(item.Runtime) && !string.IsNullOrWhiteSpace(item.ImdbRating)) details = item;
                    else
                    {
                        await Task.Delay(300, request.Token);
                        details = await _client.GetMetaAsync(item.Type, item.Id, request.Token) ?? item;
                    }
                    request.Token.ThrowIfCancellationRequested();
                    _metadataCache.Set(key, details);
                }
                if (card.IsPosterFocused && ReferenceEquals(card.Item, item))
                {
                    card.SetDetails(details);
                    Windows.UI.Xaml.Automation.AutomationProperties.SetHelpText((DependencyObject)sender, details.CardMetadata);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { DiagnosticsService.Current.Warn("poster", exception.Message); }
            finally
            {
                if (ReferenceEquals(_posterRequest, request)) _posterRequest = null;
                request.Dispose();
            }
        }

        /// <summary>
        /// Poster lost focus.
        /// </summary>
        private void PosterLostFocus(object sender, RoutedEventArgs e)
        {
            var card = FindPosterCard((DependencyObject)sender);
            card?.SetFocused(false);
            if (ReferenceEquals(_focusedCard, card))
            {
                _posterRequest?.Cancel();
                _focusedCard = null;
            }
        }

        /// <summary>
        /// Poster animations changed.
        /// </summary>
        private void PosterAnimationsChanged(object sender, RoutedEventArgs e)
        {
            PrototypeSettings.SetPosterAnimationsEnabled(((ToggleSwitch)sender).IsOn);
            _focusedCard?.SetFocused(true);
        }

        /// <summary>
        /// Retry home.
        /// </summary>
        private async void RetryHome(object sender, RoutedEventArgs e) => await LoadHomeAsync();

        /// <summary>
        /// Populate the native item collection directly to avoid marshaling a managed collection as ItemsSource.
        /// </summary>
        private static void ReplaceItems(ItemsControl control, System.Collections.IEnumerable items)
        {
            control.ItemsSource = null;
            control.Items.Clear();
            foreach (var item in items) control.Items.Add(item);
        }

        /// <summary>
        /// Rebuild the resume shelf from saved playback progress.
        /// </summary>
        private void RefreshContinueWatching()
        {
            // Attach real playback history for the compact horizontal dashboard cards.
            // The progress attachment is UI-only (JsonIgnore), not persisted with catalog metadata.
            var items = PrototypeSettings.GetWatchHistory().Select(progress =>
            {
                progress.Item.WatchProgress = progress;
                return progress.Item;
            }).ToList();
            ReplaceItems(ContinueWatchingGrid, items);
            ContinueWatchingShelf.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // Local history remains available even when the public catalog is offline.
            if (items.Count > 0 && HomeLoadingPanel.Visibility != Visibility.Visible)
            {
                HomeShelves.Visibility = Visibility.Visible;
                HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Show settings.
        /// </summary>
        private void ShowSettings(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(SettingsPanel, "Settings", "Make the TV experience comfortable for you");
        }

        /// <summary>
        /// Open featured item.
        /// </summary>
        private void OpenFeaturedItem(object sender, RoutedEventArgs e)
        {
            if (_featuredItem is null) return;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            Frame.Navigate(typeof(DetailsPage), _featuredItem);
        }

        /// <summary>
        /// Open item.
        /// </summary>
        private void OpenItem(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not MetaItem item) return;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            Frame.Navigate(typeof(DetailsPage), item);
        }

        /// <summary>
        /// Play direct url.
        /// </summary>
        private void PlayDirectUrl(object sender, RoutedEventArgs e)
        {
            if (!Uri.TryCreate(DirectUrlBox.Text.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                _ = ShowErrorAsync("Invalid media URL", "Enter an absolute HTTP or HTTPS URL.");
                return;
            }
            Frame.Navigate(typeof(PlayerPage), new PlaybackRequest(uri, "Playback lab", "Manual direct URL"));
        }

        /// <summary>
        /// Save addons.
        /// </summary>
        private async void SaveAddons(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            var accountId = PrototypeSettings.ActiveAccountId;
            var input = AddonUrlsBox.Text.Trim();
            if (input.Length == 0)
            {
                AddonSaveStatus.Text = "Enter at least one HTTPS manifest URL.";
                return;
            }
            var candidates = PrototypeSettings.ParseStreamAddons(input);
            if (candidates.Count == 0)
            {
                AddonSaveStatus.Text = "Enter at least one HTTPS manifest URL.";
                return;
            }

            BeginRequest("Validating add-on manifests...");
            var request = _request!;
            var accepted = new List<AddonEndpoint>();
            try
            {
                foreach (var candidate in candidates)
                {
                    try
                    {
                        var manifest = await _client.GetManifestAsync(candidate.ManifestUri, request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        if (!manifest.Resources.Any(resource =>
                                resource.ValueKind == System.Text.Json.JsonValueKind.String && resource.GetString() == "stream" ||
                                resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                                resource.TryGetProperty("name", out var name) && name.GetString() == "stream"))
                        {
                            DiagnosticsService.Current.Warn("settings", $"{manifest.Name} has no stream resource");
                            continue;
                        }
                        accepted.Add(new AddonEndpoint(manifest.Name, candidate.ManifestUri));
                        _addonMetadata[candidate.ManifestUri.AbsoluteUri] = manifest;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        DiagnosticsService.Current.Warn("settings", $"Rejected {candidate.ManifestUri.Host}: {exception.Message}");
                    }
                }

                request.Token.ThrowIfCancellationRequested();
                if (accepted.Count == 0)
                {
                    AddonSaveStatus.Text = "No valid stream add-ons found. Your saved add-ons have been kept. See Diagnostics.";
                    return;
                }
                if (_isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;
                foreach (var addon in accepted) PrototypeSettings.ClearRemovedAddon(addon.ManifestUri.AbsoluteUri);
                var existing = PrototypeSettings.GetStreamAddons();
                var combined = existing.Concat(accepted)
                    .GroupBy(addon => addon.ManifestUri.AbsoluteUri, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First()).ToList();
                PrototypeSettings.SetStreamAddons(combined);
                AddonUrlsBox.Text = "";
                AddonSaveStatus.Text = $"Saved {accepted.Count}: {string.Join(", ", accepted.Select(addon => addon.Name))}.";
                UpdateAddonSummary();
                RenderAddonCards();
                DiagnosticsService.Current.Info("settings", $"Validated and saved {accepted.Count} stream add-ons");
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(_request, request)) EndRequest();
            }
        }

        /// <summary>
        /// Addon urls box key down.
        /// </summary>
        private void AddonUrlsBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.GamepadDPadDown || e.Key == VirtualKey.GamepadLeftThumbstickDown)
            {
                e.Handled = true;
                SaveProvidersButton.Focus(FocusState.Programmatic);
            }
            else if (e.Key == VirtualKey.GamepadDPadLeft || e.Key == VirtualKey.GamepadLeftThumbstickLeft)
            {
                e.Handled = true;
                Shell?.FocusLeftRail();
            }
        }

        /// <summary>
        /// Select combo item.
        /// </summary>
        private static void SelectComboItem(ComboBox combo, string value)
        {
            combo.SelectedIndex = Math.Max(0, combo.Items.OfType<ComboBoxItem>()
                .ToList().FindIndex(item => string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// Streaming cache changed.
        /// </summary>
        private void StreamingCacheChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetStreamingCache(item.Content?.ToString() ?? "2GB");
        }

        /// <summary>
        /// Local files addon changed.
        /// </summary>
        private void LocalFilesAddonChanged(object sender, RoutedEventArgs e) =>
            PrototypeSettings.SetLocalFilesAddonEnabled(((ToggleSwitch)sender).IsOn);

        /// <summary>
        /// Remote https changed.
        /// </summary>
        private void RemoteHttpsChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetRemoteHttpsMode(item.Content?.ToString() ?? "Disabled");
        }

        /// <summary>
        /// Torrent profile changed.
        /// </summary>
        private void TorrentProfileChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetTorrentProfile(item.Content?.ToString() ?? "Default");
        }

        /// <summary>
        /// Copy streaming server url.
        /// </summary>
        private async void CopyStreamingServerUrl(object sender, RoutedEventArgs e)
        {
            var value = PrototypeSettings.GetStreamingServiceUrlText();
            var package = new DataPackage();
            package.SetText(value);
            Clipboard.SetContent(package);
            await ShowErrorAsync("Streaming server URL", "The streaming server URL was copied to the clipboard.");
        }

        /// <summary>
        /// Save streaming service.
        /// </summary>
        private async void SaveStreamingService(object sender, RoutedEventArgs e)
        {
            if (!Uri.TryCreate(StreamingServiceUrlBox.Text.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                StreamingServiceStatus.Text = "Enter an absolute HTTP or HTTPS compatible streaming service URL.";
                return;
            }

            await ConnectServerAsync(uri, save: true);
        }

        /// <summary>
        /// Check saved server asynchronously.
        /// </summary>
        private async Task CheckSavedServerAsync()
        {
            var uri = PrototypeSettings.GetStreamingServiceUrl();
            if (uri is null)
            {
                ServerConnectionState.Text = "Offline";
                StreamingServerUrlText.Text = "Not configured";
                StreamingServiceStatus.Text = "Enter your server address to connect.";
                HomeConnectionText.Text = "Playback server not connected";
                HomeReconnectButton.Content = "Connect";
                HomeConnectionNotice.Visibility = Visibility.Visible;
                return;
            }
            await ConnectServerAsync(uri, save: false);
        }

        /// <summary>
        /// Connect server asynchronously.
        /// </summary>
        private async Task ConnectServerAsync(Uri uri, bool save)
        {
            // A new attempt supersedes the previous one. This prevents a slow server
            // response from overwriting the status of a more recent connection.
            _serverRequest?.Cancel();
            var request = new CancellationTokenSource();
            _serverRequest = request;
            ConnectServerButton.IsEnabled = false;
            HomeReconnectButton.IsEnabled = false;
            HomeConnectionText.Text = "Connecting to playback server...";
            ServerConnectionState.Text = "Checking...";
            StreamingServiceStatus.Text = $"Connecting to {uri.Host}:{uri.Port}...";
            try
            {
                var version = await _streamingServiceClient.TestAsync(uri, request.Token);
                request.Token.ThrowIfCancellationRequested();
                // Persist a user-entered address only after it proves that it exposes
                // the Stremio Service settings endpoint.
                if (save) PrototypeSettings.SetStreamingServiceUrl(uri);
                StreamingServiceUrlBox.Text = PrototypeSettings.GetStreamingServiceUrlText();
                StreamingServerUrlText.Text = PrototypeSettings.GetStreamingServiceUrlText();
                ServerConnectionState.Text = "Online";
                HomeConnectionNotice.Visibility = Visibility.Collapsed;
                StreamingServiceStatus.Text = $"Connected to {uri.Host}:{uri.Port} | Stremio {version}. Ready to stream.";
                DiagnosticsService.Current.Info("streaming-service", $"Connected to {uri.Host}");
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception exception)
            {
                ServerConnectionState.Text = "Offline";
                HomeConnectionText.Text = "Playback server offline";
                HomeReconnectButton.Content = "Reconnect";
                HomeConnectionNotice.Visibility = Visibility.Visible;
                StreamingServiceStatus.Text = $"Cannot reach {uri.Host}:{uri.Port}. The hosted server may still be waking up; wait a minute and try again. " + exception.Message;
                DiagnosticsService.Current.Error("streaming-service", exception.Message);
            }
            finally
            {
                if (ReferenceEquals(_serverRequest, request))
                {
                    _serverRequest = null;
                    ConnectServerButton.IsEnabled = true;
                    HomeReconnectButton.IsEnabled = true;
                }
                request.Dispose();
            }
        }

        /// <summary>
        /// Disconnect server.
        /// </summary>
        private void DisconnectServer(object sender, RoutedEventArgs e)
        {
            _serverRequest?.Cancel();
            PrototypeSettings.ClearStreamingServiceUrl();
            StreamingServiceUrlBox.Text = "";
            StreamingServerUrlText.Text = "Not configured";
            ServerConnectionState.Text = "Offline";
            HomeConnectionText.Text = "Playback server not connected";
            HomeReconnectButton.Content = "Connect";
            HomeConnectionNotice.Visibility = Visibility.Visible;
            StreamingServiceStatus.Text = "Disconnected. Enter a server address to reconnect.";
        }

        /// <summary>
        /// Show server.
        /// </summary>
        private void ShowServer(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(ServerPanel, "Streaming Service", "Connect your TV to your streaming server");
            StreamingServiceUrlBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show connection details.
        /// </summary>
        private async void ShowConnectionDetails(object sender, RoutedEventArgs e)
        {
            await ShowErrorAsync("Playback server", PrototypeSettings.GetStreamingServiceUrl() is null
                ? "Connect a playback server when you're ready to watch. You can still browse movies, series, and your library. Choose Connect to enter your server address."
                : "Your playback server is offline. You can still browse movies, series, and your library. Check that your server is running, then choose Reconnect.");
        }

        /// <summary>
        /// Reconnect server.
        /// </summary>
        private async void ReconnectServer(object sender, RoutedEventArgs e)
        {
            var uri = PrototypeSettings.GetStreamingServiceUrl();
            if (uri is null) { ShowServer(sender, e); return; }
            await ConnectServerAsync(uri, save: false);
        }

        /// <summary>
        /// Sign in and sync.
        /// </summary>
        private async void SignInAndSync(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (string.IsNullOrWhiteSpace(AccountEmailBox.Text) || string.IsNullOrEmpty(AccountPasswordBox.Password))
            {
                SetAccountStatus("Enter your Stremio email and password.", AccountStatus.Error);
                return;
            }

            _isSyncing = true;
            BeginRequest("Signing in to Stremio...");
            var request = _request!;
            var cancellationToken = request.Token;
            try
            {
                var login = await _accountClient.LoginAsync(AccountEmailBox.Text, AccountPasswordBox.Password, cancellationToken);
                AccountPasswordBox.Password = "";
                var user = await VerifyLoginUserAsync(login, cancellationToken);
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? AccountEmailBox.Text : user.Email);
                SetAccountStatus($"Signed in as {AccountEmailBox.Text}. Syncing account...", AccountStatus.Neutral);
                SyncAddonsButton.IsEnabled = false;
                await SyncAccountAddonsAsync(login.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AccountPasswordBox.Password = "";
                SetAccountStatus("Sign-in failed: " + exception.Message, AccountStatus.Error);
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Sign in with facebook.
        /// </summary>
        private async void SignUpForStremio(object sender, RoutedEventArgs e)
        {
            try
            {
                if (await Launcher.LaunchUriAsync(new Uri("https://www.stremio.com/register")))
                    SetAccountStatus("Create your account in the browser, then return here to sign in.", AccountStatus.Neutral);
                else
                    SetAccountStatus("Open stremio.com/register on another device, then sign in here.", AccountStatus.Neutral);
            }
            catch (Exception)
            {
                SetAccountStatus("Open stremio.com/register on another device, then sign in here.", AccountStatus.Neutral);
            }
        }

        private async void SignInWithFacebook(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            _isSyncing = true;
            BeginRequest("Starting Facebook sign-in...");
            var request = _request!;
            var cancellationToken = request.Token;
            try
            {
                var attempt = _accountClient.CreateFacebookLoginAttempt();
                SetAccountStatus("Complete Facebook sign-in in Microsoft Edge, then return to this app.", AccountStatus.Neutral);
                if (!await Launcher.LaunchUriAsync(attempt.LoginUri))
                    throw new InvalidOperationException("Xbox could not open the Stremio Facebook sign-in page.");

                var login = await _accountClient.CompleteFacebookLoginAsync(attempt.State, cancellationToken);
                var user = await VerifyLoginUserAsync(login, cancellationToken);
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? "Facebook user" : user.Email);
                SetAccountStatus($"Signed in as {AccountEmailBox.Text}. Syncing account...", AccountStatus.Neutral);
                SyncAddonsButton.IsEnabled = false;
                await SyncAccountAddonsAsync(login.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                SetAccountStatus("Facebook sign-in failed: " + exception.Message, AccountStatus.Error);
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Sync account addons.
        /// </summary>
        private async void SyncAccountAddons(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            var session = _accountClient.TryGetSession();
            if (session is null)
            {
                SetAccountStatus("Sign in first.", AccountStatus.Error);
                return;
            }

            BeginRequest("Syncing Stremio add-ons...");
            var request = _request!;
            var cancellationToken = request.Token;
            _isSyncing = true;
            SyncAddonsButton.IsEnabled = false;
            AddonSyncAccountButton.IsEnabled = false;
            try
            {
                var user = await _accountClient.GetUserAsync(session.AuthKey, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var profile = PrototypeSettings.GetProfileCache();
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? session.Email : user.Email,
                    profile?.Id == user.Id ? profile.AddonCount : 0);
                await SyncAccountAddonsAsync(session.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                SetAccountStatus("Sync failed: " + exception.Message, AccountStatus.Error);
                if (AddonsPanel.Visibility == Visibility.Visible)
                    AddonSummaryText.Text = "Sync failed. Check your connection or sign in again.";
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; AddonSyncAccountButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Verify login user asynchronously.
        /// </summary>
        private async Task<StremioUser> VerifyLoginUserAsync(StremioLoginResult login, CancellationToken cancellationToken)
        {
            var user = login.User;
            if (user is null || string.IsNullOrWhiteSpace(user.Id))
                user = await _accountClient.GetUserAsync(login.AuthKey, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return user;
        }

        /// <summary>
        /// Activate account.
        /// </summary>
        private void ActivateAccount(StremioUser user, string email, int addonCount = 0)
        {
            PrototypeSettings.ActiveAccountId = user.Id;
            AccountEmailBox.Text = email;
            UpdateAccountNavigation(true, email, user.Id, addonCount, user.Avatar);
            RefreshAccountCollections();
        }

        /// <summary>
        /// Refresh account collections.
        /// </summary>
        private void RefreshAccountCollections()
        {
            UpdateAddonSummary();
            if (LibraryPanel.Visibility != Visibility.Visible) return;
            var items = PrototypeSettings.GetLibrary();
            ReplaceItems(LibraryGrid, items);
            EmptyLibraryText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Sync account addons asynchronously.
        /// </summary>
        private async Task SyncAccountAddonsAsync(string authKey, string accountId, CancellationToken cancellationToken)
        {
            await AccountLibrarySync.SyncAsync(_accountClient, accountId, authKey, cancellationToken);
            RefreshAccountCollections();

            var addonCount = await AccountAddonSync.SyncAsync(_accountClient, _client, accountId, authKey, cancellationToken);

            AddonUrlsBox.Text = "";
            UpdateAddonSummary();
            var profile = PrototypeSettings.GetProfileCache();
            UpdateAccountNavigation(true, AccountEmailBox.Text, accountId, addonCount, profile?.Avatar);
            SetAccountStatus($"Synced {addonCount} stream add-on(s) and your library with Stremio.", AccountStatus.Success);
            DiagnosticsService.Current.Info("account", AccountStatusText.Text);
        }

        /// <summary>
        /// Sign out.
        /// </summary>
        private async void SignOut(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            var confirmation = new ContentDialog
            {
                Title = "Sign out of Stremio?",
                Content = "You will need to sign in again to sync your Stremio add-ons and library.",
                PrimaryButtonText = "Sign out",
                CloseButtonText = "Cancel"
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing) return;
            _isSyncing = true;
            var session = _accountClient.TryGetSession();
            if (session is not null)
            {
                try { await _accountClient.LogoutAsync(session.AuthKey); }
                catch (Exception exception) { DiagnosticsService.Current.Warn("account", "Remote logout failed: " + exception.Message); }
            }
            AccountPasswordBox.Password = "";
            PrototypeSettings.ActiveAccountId = null;
            PrototypeSettings.ClearProfileCache();
            RefreshAccountCollections();
            _isSyncing = false;
            UpdateAccountNavigation(false);
            SetAccountStatus("Signed out.", AccountStatus.Neutral);
            Shell?.SelectSection("Home");
            ShowPanel(HomePanel, "Home", "Pick up where you left off or find your next favourite");
            if (MovieGrid.Items.Count + SeriesGrid.Items.Count == 0) await LoadHomeAsync();
        }

        /// <summary>
        /// Show home.
        /// </summary>
        private async void ShowHome(object sender, RoutedEventArgs e)
        {
            RefreshContinueWatching();
            Shell?.SelectSection("Home");
            ShowPanel(HomePanel, "Home", "Pick up where you left off or find your next favourite");
            if (MovieGrid.Items.Count + SeriesGrid.Items.Count == 0) await LoadHomeAsync();
        }

        /// <summary>
        /// Show discover.
        /// </summary>
        private void ShowDiscover(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Discover");
            ShowPanel(DiscoverPanel, "Discover", "Find your next movie or series");
            SearchBox.Text = "";
            DiscoverStatusText.Text = "Search for a title or browse a popular collection.";
            SetDiscoverResultsVisible(false);
            SearchBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show movie catalog.
        /// </summary>
        private async void ShowMovieCatalog(object sender, RoutedEventArgs e) => await ShowCatalogAsync("movie");
        /// <summary>
        /// Show series catalog.
        /// </summary>
        private async void ShowSeriesCatalog(object sender, RoutedEventArgs e) => await ShowCatalogAsync("series");

        /// <summary>
        /// Show catalog asynchronously.
        /// </summary>
        private async Task ShowCatalogAsync(string type)
        {
            ShowDiscover(this, new RoutedEventArgs());
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(true);
            SearchBox.Text = "";
            var label = type == "movie" ? "Popular movies" : "Popular series";
            BeginRequest("Loading " + label.ToLowerInvariant());
            var request = _request!;
            DiscoverGrid.Items.Clear();
            DiscoverStatusText.Text = "Loading " + label.ToLowerInvariant() + "...";
            try
            {
                var items = await _client.GetCatalogAsync(type, cancellationToken: request.Token);
                request.Token.ThrowIfCancellationRequested();
                ReplaceItems(DiscoverGrid, items);
                DiscoverStatusText.Text = items.Count == 0 ? "No titles yet. Try again in a moment." : label;
                if (items.Count > 0) DiscoverGrid.Focus(FocusState.Programmatic);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Error("catalog", exception.Message);
                DiscoverStatusText.Text = "We couldn't load these titles. Check your internet connection and try again.";
            }
            finally { if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Discover category click.
        /// </summary>
        private async void DiscoverCategoryClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not string category)
                return;

            switch (category)
            {
                case "all":
                    ShowDiscover(this, new RoutedEventArgs());
                    return;
                case "movie":
                    await ShowCatalogAsync("movie");
                    return;
                case "series":
                    await ShowCatalogAsync("series");
                    return;
                default:
                    SearchBox.Text = category;
                    Search(this, new RoutedEventArgs());
                    return;
            }
        }
        /// <summary>
        /// Show library.
        /// </summary>
        private void ShowLibrary(object sender, RoutedEventArgs e)
        {
            var items = PrototypeSettings.GetLibrary();
            ReplaceItems(LibraryGrid, items);
            EmptyLibraryText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Shell?.SelectSection("Library");
            ShowPanel(LibraryPanel, "My library", "Titles saved locally on this device");
        }

        /// <summary>
        /// Show playback lab.
        /// </summary>
        private void ShowPlaybackLab(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(PlaybackLabPanel, "Playback lab", "Test a direct stream through the native media pipeline");
            DirectUrlBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show addons.
        /// </summary>
        private void ShowAddons(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Add-ons");
            UpdateAddonSummary();
            ShowPanel(AddonsPanel, "Add-ons", "Manage your installed providers");
            RenderAddonCards();
            AddonSyncAccountButton.Focus(FocusState.Programmatic);
            _ = LoadAddonMetadataAsync();
        }

        /// <summary>
        /// Update addon summary.
        /// </summary>
        private void UpdateAddonSummary()
        {
            var addons = PrototypeSettings.GetStreamAddons();
            var installedCount = addons.Count + 1; // Include the built-in Cinemeta catalogue.
            AddonCountText.Text = $"{installedCount} Provider{(installedCount == 1 ? "" : "s")} Installed";
            if (AddonsPanel.Visibility == Visibility.Visible) RenderAddonCards();
        }

        /// <summary>
        /// Render addon cards.
        /// </summary>
        private void RenderAddonCards()
        {
            if (AddonCards is null) return;
            var cards = new List<AddonCardView>
        {
            new("Cinemeta", "Built-in", "Movies & Series",
                "Movie and series catalogue available in OpenStream TV.", StremioAddonClient.CinemetaManifest.AbsoluteUri, false,
                GetAddonLogoUri(StremioAddonClient.CinemetaManifest))
        };
            foreach (var addon in PrototypeSettings.GetStreamAddons())
            {
                if (string.Equals(addon.ManifestUri.AbsoluteUri, StremioAddonClient.CinemetaManifest.AbsoluteUri,
                        StringComparison.OrdinalIgnoreCase)) continue;

                var manifestUrl = addon.ManifestUri.AbsoluteUri;
                _addonMetadata.TryGetValue(manifestUrl, out var manifest);
                var unavailable = _addonMetadataFailures.Contains(manifestUrl);
                var displayName = GetAddonDisplayName(manifest, addon.ManifestUri);
                var category = GetAddonCategory(manifest);
                var status = unavailable ? "Unavailable" : manifest is null ? "Checking…" : "Installed";
                var statusBackground = unavailable ? "#45232B" : manifest is null ? "#3A321D" : "#173A2D";
                var statusForeground = unavailable ? "#FFC0C8" : manifest is null ? "#FFE29A" : "#9BE7BD";

                var description = unavailable
                    ? "The provider manifest could not be reached. Check the connection or import an updated manifest."
                    : GetAddonDescription(manifest?.Description, addon.ManifestUri, category);
                cards.Add(new AddonCardView(displayName,
                    string.IsNullOrWhiteSpace(manifest?.Version) ? "" : "v" + manifest.Version,
                    category, description,
                    manifestUrl, true, GetAddonLogoUri(addon.ManifestUri), status,
                    statusBackground, statusForeground));
            }

            var installedCount = cards.Count(card => card.StatusText == "Installed" || card.StatusText == "Built-in");
            var unavailableCount = cards.Count(card => card.StatusText == "Unavailable");
            AddonSummaryText.Text = cards.Count == 1
                ? "Your built-in catalogue is ready. Import a manifest or sync your account to add stream providers."
                : $"{installedCount} ready  ·  {unavailableCount} unavailable  ·  {cards.Count - 1 - installedCount - unavailableCount} checking. Select a provider for details or actions.";
            ReplaceItems(AddonCards, cards);
            AddonEmptyDetail.Visibility = Visibility.Collapsed;
            UpdateAddonGridLayout(AddonCards.ActualWidth);
        }

        /// <summary>
        /// Get addon display name.
        /// </summary>
        private static string GetAddonDisplayName(AddonManifest? manifest, Uri manifestUri)
        {
            if (!string.IsNullOrWhiteSpace(manifest?.Name)) return manifest.Name.Trim();
            if (!string.IsNullOrWhiteSpace(manifest?.Id))
            {
                var id = manifest.Id.Trim();
                var separator = id.LastIndexOf('.');
                var candidate = separator >= 0 ? id[(separator + 1)..] : id;
                if (!string.IsNullOrWhiteSpace(candidate)) return ToDisplayWords(candidate);
            }

            var host = manifestUri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? manifestUri.Host[4..] : manifestUri.Host;
            var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
            var name = labels.Length > 1 ? labels[^2] : labels[0];
            return ToDisplayWords(name);
        }

        /// <summary>
        /// To display words.
        /// </summary>
        private static string ToDisplayWords(string value)
        {
            var words = value.Replace('-', ' ').Replace('_', ' ').Trim();
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words);
        }

        /// <summary>
        /// Get addon category.
        /// </summary>
        private static string GetAddonCategory(AddonManifest? manifest)
        {
            if (manifest is null) return "Stremio add-on";
            var types = manifest.Types.Where(type => !string.IsNullOrWhiteSpace(type))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (types.Count > 0) return string.Join(" · ", types.Select(ToDisplayWords));
            if (manifest.Resources.Any(resource => resource.ValueKind == System.Text.Json.JsonValueKind.String &&
                    string.Equals(resource.GetString(), "stream", StringComparison.OrdinalIgnoreCase)))
                return "Stream provider";
            if (manifest.Catalogs.Count > 0) return "Catalogue provider";
            return "Stremio add-on";
        }

        /// <summary>
        /// Get addon description.
        /// </summary>
        private static string GetAddonDescription(string? description, Uri manifestUri, string category)
        {
            if (!string.IsNullOrWhiteSpace(description) &&
                (description.Contains("OBSOLETE CONFIGURATION", StringComparison.OrdinalIgnoreCase) ||
                 description.Contains("PLEASE RE-CONFIGURE", StringComparison.OrdinalIgnoreCase)))
            {
                return "Configuration needs updating. Generate a fresh manifest from the provider, then import it again. Your saved entry has been kept.";
            }

            if (!string.IsNullOrWhiteSpace(description)) return description.Trim();
            return category switch
            {
                "Stream provider" => $"Provides stream sources through {manifestUri.Host}.",
                "Catalogue provider" => $"Provides browseable movie or series catalogues through {manifestUri.Host}.",
                _ => $"Connected Stremio provider at {manifestUri.Host}."
            };
        }

        /// <summary>
        /// Get addon logo uri.
        /// </summary>
        private Uri? GetAddonLogoUri(Uri manifestUri)
        {
            if (!_addonMetadata.TryGetValue(manifestUri.AbsoluteUri, out var manifest) ||
                string.IsNullOrWhiteSpace(manifest.Logo)) return null;
            if (!Uri.TryCreate(manifestUri, manifest.Logo, out var logoUri) || logoUri.Scheme != Uri.UriSchemeHttps)
                return null;
            return logoUri;
        }

        /// <summary>
        /// Load addon metadata asynchronously.
        /// </summary>
        private async Task LoadAddonMetadataAsync()
        {
            _addonMetadataRequest?.Cancel();
            var request = new CancellationTokenSource();
            _addonMetadataRequest = request;
            var addons = new[] { new AddonEndpoint("Cinemeta", StremioAddonClient.CinemetaManifest) }
                .Concat(PrototypeSettings.GetStreamAddons()).ToList();
            foreach (var addon in addons)
            {
                if (request.IsCancellationRequested || AddonsPanel.Visibility != Visibility.Visible) break;
                if (_addonMetadata.ContainsKey(addon.ManifestUri.AbsoluteUri)) continue;
                try
                {
                    var manifest = await _client.GetManifestAsync(addon.ManifestUri, request.Token);
                    if (request.IsCancellationRequested) break;
                    _addonMetadata[addon.ManifestUri.AbsoluteUri] = manifest;
                    _addonMetadataFailures.Remove(addon.ManifestUri.AbsoluteUri);
                    RenderAddonCards();
                }
                catch (OperationCanceledException) { break; }
                catch (Exception exception)
                {
                    _addonMetadataFailures.Add(addon.ManifestUri.AbsoluteUri);
                    DiagnosticsService.Current.Warn("addons", $"Metadata unavailable for {addon.ManifestUri.Host}: {exception.Message}");
                    RenderAddonCards();
                }
            }
            if (ReferenceEquals(_addonMetadataRequest, request)) _addonMetadataRequest = null;
            request.Dispose();
        }

        /// <summary>
        /// Toggle add provider form.
        /// </summary>
        private void ToggleAddProviderForm(object sender, RoutedEventArgs e)
        {
            AddProviderForm.Visibility = AddProviderForm.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (AddProviderForm.Visibility == Visibility.Visible) AddonUrlsBox.Focus(FocusState.Programmatic);
            else AddProviderButton.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Sync addons from page.
        /// </summary>
        private void SyncAddonsFromPage(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (_accountClient.TryGetSession() is null)
            {
                ShowAccount(sender, e);
                return;
            }
            AddonSummaryText.Text = "Syncing add-ons from your Stremio account...";
            SyncAccountAddons(sender, e);
        }

        /// <summary>
        /// Addon grid host loaded.
        /// </summary>
        private void AddonGridHostLoaded(object sender, RoutedEventArgs e) =>
            UpdateAddonGridLayout(AddonCards.ActualWidth);

        /// <summary>
        /// Update addon grid layout.
        /// </summary>
        private void UpdateAddonGridLayout(double width)
        {
            if (width <= 0) return;

            // Keep the provider list strictly vertical so D-pad up/down always
            // moves between predictable rows, regardless of TV viewport width.
            var layout = TvLayout.GetAddonGridLayout(width);
            AddonImportActions.Orientation = layout.StackImportActions ? Orientation.Vertical : Orientation.Horizontal;
            SaveProvidersButton.XYFocusDown = layout.StackImportActions ? SyncProvidersButton : AddonCards;
            SyncProvidersButton.XYFocusUp = layout.StackImportActions ? SaveProvidersButton : AddonUrlsBox;
            AddonSyncAccountButton.XYFocusDown = AddonCards;
            AddonCards.XYFocusUp = AddonSyncAccountButton;
        }

        /// <summary>
        /// Addon cards pointer moved.
        /// </summary>
        private void AddonCardsPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            DependencyObject? current = e.OriginalSource as DependencyObject;
            while (current is not null && current is not ListViewItem)
                current = VisualTreeHelper.GetParent(current);

            if (current is ListViewItem item && item.IsEnabled && item.Visibility == Visibility.Visible)
                item.Focus(FocusState.Pointer);
        }

        /// <summary>
        /// Focus addon list.
        /// </summary>
        private void FocusAddonList(object sender, RoutedEventArgs e)
        {
            AddonCards.Focus(FocusState.Programmatic);
            if (AddonCards.Items.Count > 0 && AddonCards.ContainerFromIndex(0) is ListViewItem firstItem)
                firstItem.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Remove addon card.
        /// </summary>
        private async void RemoveAddonCard(object sender, RoutedEventArgs e)
        {
            if (_isSyncing || sender is not Button button || button.Tag is not AddonCardView addon ||
                addon.RemoveVisibility != Visibility.Visible) return;

            var accountId = PrototypeSettings.ActiveAccountId;
            var confirmation = new ContentDialog
            {
                Title = $"Remove {addon.Name}?",
                Content = "This removes the provider from this Xbox. You can import it again later.",
                PrimaryButtonText = "Remove",
                CloseButtonText = "Cancel"
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;

            PrototypeSettings.MarkAddonRemoved(addon.ManifestUrl);
            PrototypeSettings.SetStreamAddons(PrototypeSettings.GetStreamAddons()
                .Where(item => !string.Equals(item.ManifestUri.AbsoluteUri, addon.ManifestUrl, StringComparison.OrdinalIgnoreCase)));
            _addonMetadata.Remove(addon.ManifestUrl);
            UpdateAddonSummary();
            AddonSummaryText.Text = $"Removed {addon.Name}.";
            AddonCards.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Addon tile clicked.
        /// </summary>
        private async void AddonTileClicked(object sender, ItemClickEventArgs e)
        {
            if (_isSyncing || e.ClickedItem is not AddonCardView addon) return;
            var accountId = PrototypeSettings.ActiveAccountId;
            var details = new ContentDialog
            {
                Title = addon.Name,
                Content = $"{addon.Category}{(addon.Version.Length > 0 ? " | " + addon.Version : "")}\n\n{addon.Description}\n\n{addon.ManifestUrl}",
                PrimaryButtonText = addon.RemoveVisibility == Visibility.Visible ? "Remove" : "Copy manifest URL",
                SecondaryButtonText = addon.RemoveVisibility == Visibility.Visible ? "Copy manifest URL" : "",
                CloseButtonText = "Back"
            };
            var result = await details.ShowAsync();
            if (result == ContentDialogResult.Secondary || result == ContentDialogResult.Primary && addon.RemoveVisibility != Visibility.Visible)
            {
                CopyAddonUrl(addon.ManifestUrl);
            }
            else if (result == ContentDialogResult.Primary)
            {
                var confirmation = new ContentDialog
                {
                    Title = $"Remove {addon.Name}?",
                    Content = "This removes the provider from this Xbox. You can import it again later.",
                    PrimaryButtonText = "Remove",
                    CloseButtonText = "Cancel"
                };
                if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;
                PrototypeSettings.MarkAddonRemoved(addon.ManifestUrl);
                PrototypeSettings.SetStreamAddons(PrototypeSettings.GetStreamAddons()
                    .Where(item => !string.Equals(item.ManifestUri.AbsoluteUri, addon.ManifestUrl, StringComparison.OrdinalIgnoreCase)));
                _addonMetadata.Remove(addon.ManifestUrl);
                UpdateAddonSummary();
                AddonSummaryText.Text = $"Removed {addon.Name}.";
            }
        }

        /// <summary>
        /// Copy addon url.
        /// </summary>
        private void CopyAddonUrl(string url)
        {
            var package = new DataPackage();
            package.SetText(url);
            Clipboard.SetContent(package);
            AddonSummaryText.Text = "Manifest URL copied to clipboard.";
        }

        /// <summary>
        /// Show account.
        /// </summary>
        private void ShowAccount(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Profile");
            ShowPanel(AccountPanel, _isSignedIn ? "Profile" : "Login",
                _isSignedIn ? "Manage your signed-in Stremio account" : "Sign in and synchronize your configured add-ons");
        }

        /// <summary>
        /// Update account navigation.
        /// </summary>
        private void UpdateAccountNavigation(bool isSignedIn, string? email = null, string? id = null, int addonCount = 0, string? avatar = null)
        {
            _isSignedIn = isSignedIn;
            AccountNavLabel.Text = isSignedIn ? "Profile" : "Login";
            ProfileInitialBadge.Visibility = isSignedIn ? Visibility.Visible : Visibility.Collapsed;
            ProfileInitialText.Text = isSignedIn && !string.IsNullOrWhiteSpace(email) ? email[..1].ToUpperInvariant() : "";
            SignedOutAccountContent.Visibility = isSignedIn ? Visibility.Collapsed : Visibility.Visible;
            SignedInProfileContent.Visibility = isSignedIn ? Visibility.Visible : Visibility.Collapsed;
            ProfileEmailText.Text = isSignedIn && !string.IsNullOrWhiteSpace(email) ? email : "";
            ProfileIdText.Text = isSignedIn && !string.IsNullOrWhiteSpace(id) ? $"Account ID: {id}" : "Account ID: available after verification";
            ProfileAddonCountText.Text = isSignedIn ? $"Synced stream add-ons: {addonCount}" : "";
            if (isSignedIn && !string.IsNullOrWhiteSpace(email))
                PrototypeSettings.SaveProfileCache(new AccountProfileCache(email, id ?? "", avatar, addonCount));
        }

        /// <summary>
        /// Set account status.
        /// </summary>
        private void SetAccountStatus(string message, AccountStatus status)
        {
            AccountStatusText.Text = message;
            var (background, foreground) = status switch
            {
                AccountStatus.Success => ("#1A3B2A", "#A7F3C5"),
                AccountStatus.Error => ("#4A1D28", "#FFC1C7"),
                _ => ("#202431", "#A6A8B6")
            };
            AccountStatusBanner.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255,
                Convert.ToByte(background.Substring(1, 2), 16), Convert.ToByte(background.Substring(3, 2), 16), Convert.ToByte(background.Substring(5, 2), 16)));
            AccountStatusText.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255,
                Convert.ToByte(foreground.Substring(1, 2), 16), Convert.ToByte(foreground.Substring(3, 2), 16), Convert.ToByte(foreground.Substring(5, 2), 16)));
        }

        private enum AccountStatus { Neutral, Success, Error }

        /// <summary>
        /// Show diagnostics.
        /// </summary>
        private void ShowDiagnostics(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(DiagnosticsPanel, "Diagnostics", "Bounded in-memory event log");
            Shell?.FocusLeftRail();
            UpdateMemory();
            _memoryTimer.Start();
        }

        /// <summary>
        /// Show panel.
        /// </summary>
        private void ShowPanel(UIElement panel, string title, string subtitle)
        {
            var focusedElement = FocusManager.GetFocusedElement() as DependencyObject;
            var focusWasInContent = false;
            for (var ancestor = focusedElement; ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
            {
                if (ReferenceEquals(ancestor, ContentSurface)) { focusWasInContent = true; break; }
            }
            // Requests, animations, speech, and diagnostic polling belong to the
            // visible panel. Stop them before transferring focus to another panel.
            _request?.Cancel();
            _memoryTimer.Stop();
            BusyIndicator.IsActive = false;
            _posterRequest?.Cancel();
            if (!ReferenceEquals(panel, AddonsPanel)) _addonMetadataRequest?.Cancel();
            _focusedCard?.SetFocused(false);
            _focusedCard = null;
            if (!ReferenceEquals(panel, DiscoverPanel))
            {
                _voiceRequest?.Cancel();
                SearchKeyboardPanel.Visibility = Visibility.Collapsed;
                SetDiscoverResultsVisible(_discoverHasResults);
                InputPane.GetForCurrentView().TryHide();
            }
            foreach (var candidate in new UIElement[]
                     { HomePanel, DiscoverPanel, LibraryPanel, PlaybackLabPanel, AddonsPanel, ServerPanel, AccountPanel, SettingsPanel, DiagnosticsPanel })
            {
                candidate.Visibility = ReferenceEquals(candidate, panel) ? Visibility.Visible : Visibility.Collapsed;
            }
            PageTitle.Text = title;
            PageSubtitle.Text = subtitle;
            MainHeader.Visibility = Visibility.Visible;
            HeaderText.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Collapsed : Visibility.Visible;
            HeaderActions.Visibility = Visibility.Collapsed;
            HeaderSearchButton.Visibility = ReferenceEquals(panel, DiscoverPanel) ? Visibility.Collapsed : Visibility.Visible;
            HomeRefreshButton.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Visible : Visibility.Collapsed;

            // Explicitly bridge the top navigation and the active content region.
            // This makes D-pad Up/Down predictable even when responsive layouts move
            // controls into a different row or column.
            var firstControl = FocusManager.FindFirstFocusableElement(panel) as Control;
            if (focusWasInContent && firstControl is not null)
                firstControl.Focus(FocusState.Programmatic);
        }


        /// <summary>
        /// Begin request.
        /// </summary>
        private void BeginRequest(string status)
        {
            // One foreground catalog/account operation owns the shared progress UI.
            // Cancelling here also prevents stale results appearing after navigation.
            _request?.Cancel();
            _request = new CancellationTokenSource();
            BusyIndicator.IsActive = true;
            NetworkStatusText.Text = status;
        }

        /// <summary>
        /// End request.
        /// </summary>
        private void EndRequest() => BusyIndicator.IsActive = false;

        /// <summary>
        /// Update memory.
        /// </summary>
        private void UpdateMemory()
        {
            var used = MemoryManager.AppMemoryUsage / 1024d / 1024d;
            var limit = MemoryManager.AppMemoryUsageLimit / 1024d / 1024d;
            ReplaceItems(DiagnosticsList, Diagnostics.Select(entry => entry.Display));
            MemoryText.Text = $"Memory  {used:N1} MB / {limit:N1} MB  ({used / limit:P1})";
        }

        /// <summary>
        /// Try go back.
        /// </summary>
        internal bool TryGoBack()
        {
            if (SearchKeyboardPanel.Visibility == Visibility.Visible)
            {
                SearchKeyboardPanel.Visibility = Visibility.Collapsed;
                SetDiscoverResultsVisible(_discoverHasResults);
                KeyboardButton.Focus(FocusState.Programmatic);
                return true;
            }
            if (ServerPanel.Visibility == Visibility.Visible || PlaybackLabPanel.Visibility == Visibility.Visible ||
                DiagnosticsPanel.Visibility == Visibility.Visible)
            {
                var returnTarget = ServerPanel.Visibility == Visibility.Visible ? ServerButton :
                    PlaybackLabPanel.Visibility == Visibility.Visible ? PlaybackLabButton : DiagnosticsButton;
                ShowSettings(this, new RoutedEventArgs());
                returnTarget.Focus(FocusState.Programmatic);
            }
            else if (HomePanel.Visibility != Visibility.Visible)
            {
                ShowHome(this, new RoutedEventArgs());
                Shell?.FocusContent();
            }
            else return false;
            return true;
        }

        /// <summary>
        /// Show error asynchronously.
        /// </summary>
        private static async Task ShowErrorAsync(string title, string message)
        {
            try
            {
                await new ContentDialog
                {
                    Title = title,
                    Content = message,
                    CloseButtonText = "Back"
                }.ShowAsync();
            }
            catch (OperationCanceledException)
            {
                // The dialog was dismissed by navigation, suspension, or shutdown.
            }
        }
    }

    public sealed class AddonCardView
    {
        /// <summary>
        /// Create the display model for an installed provider card.
        /// </summary>
        public AddonCardView(string name, string version, string category, string description, string manifestUrl,
            bool removable, Uri? logoUri, string? statusText = null,
            string? statusBackground = null, string? statusForeground = null)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Unknown provider" : name;
            Version = version;
            Category = category;
            CategoryLine = string.IsNullOrWhiteSpace(version) ? category : $"{category}  ·  {version}";
            Description = string.IsNullOrWhiteSpace(description) ? "Provider details have not been supplied." : description;
            ManifestUrl = manifestUrl;
            RemoveVisibility = removable ? Visibility.Visible : Visibility.Collapsed;
            ShareVisibility = Visibility.Visible;
            StatusText = statusText ?? (removable ? "Installed" : "Built-in");
            StatusBackground = statusBackground ?? (removable ? "#173A2D" : "#12354A");
            StatusForeground = statusForeground ?? (removable ? "#9BE7BD" : "#8EDBFF");
            LogoSource = logoUri is null ? null : new BitmapImage(logoUri);
        }

        public string Name { get; }
        public string Version { get; }
        public string Category { get; }
        public string CategoryLine { get; }
        public string Description { get; }
        public string StatusText { get; }
        public string StatusBackground { get; }
        public string StatusForeground { get; }
        public string ManifestUrl { get; }
        public Visibility RemoveVisibility { get; }
        public Visibility ShareVisibility { get; }
        public BitmapImage? LogoSource { get; }
    }
}




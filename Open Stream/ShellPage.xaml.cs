using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Open_Stream
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ShellPage : Page
    {
        private string _section = "Home";
        private readonly SolidColorBrush _active = new(Color.FromArgb(255, 33, 71, 89));
        private readonly SolidColorBrush _inactive = new(Colors.Transparent);

        /// <summary>
        /// Initialize the application navigation shell.
        /// </summary>
        public ShellPage()
        {
            InitializeComponent();
            ContentFrame.Tag = this;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;

        }

        /// <summary>
        /// On loaded.
        /// </summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBack;
            if (ContentFrame.Content is null) ContentFrame.Navigate(typeof(MainPage));
            SelectSection(_section);
        }

        /// <summary>
        /// On unloaded.
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e) =>
            SystemNavigationManager.GetForCurrentView().BackRequested -= OnBack;

        /// <summary>
        /// Select section.
        /// </summary>
        internal void SelectSection(string section)
        {
            _section = section;
            foreach (var button in Destinations.Children.OfType<Button>())
                button.Background = Equals(button.Tag, section) ? _active : _inactive;
        }

        /// <summary>
        /// Focus left rail.
        /// </summary>
        internal void FocusLeftRail() =>
            Destinations.Children.OfType<Button>().First(b => Equals(b.Tag, _section)).Focus(FocusState.Keyboard);

        /// <summary>
        /// Focus content.
        /// </summary>
        internal void FocusContent()
        {
            if (ContentFrame.Content is DependencyObject page &&
                FocusManager.FindFirstFocusableElement(page) is Control first)
                first.Focus(FocusState.Keyboard);
        }

        /// <summary>
        /// Open section.
        /// </summary>
        private void OpenSection(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string section }) return;
            if (ContentFrame.Content is not MainPage && ContentFrame.CanGoBack)
                ContentFrame.GoBack();
            if (ContentFrame.Content is MainPage main)
            {
                FocusContent();
                main.OpenSection(section);
            }
        }

        /// <summary>
        /// Content navigated.
        /// </summary>
        private void ContentNavigated(object sender, NavigationEventArgs e)
        {
            bool player = e.SourcePageType == typeof(PlayerPage);
            Rail.Visibility = player ? Visibility.Collapsed : Visibility.Visible;
            ContentFrame.Margin = new Thickness(player ? 0 : 76, 0, 0, 0);
            Rail.Width = 76;
        }


        /// <summary>
        /// Rail got focus.
        /// </summary>
        private void RailGotFocus(object sender, RoutedEventArgs e) => Rail.Width = 240;

        /// <summary>
        /// Rail lost focus.
        /// </summary>
        private void RailLostFocus(object sender, RoutedEventArgs e)
        {
            if (!Destinations.Children.OfType<Button>().Any(b => b.FocusState != FocusState.Unfocused))
                Rail.Width = 76;
        }

        /// <summary>
        /// Rail key down.
        /// </summary>
        private void RailKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.GamepadY && ContentFrame.Content is MainPage main)
            {
                e.Handled = true;
                main.OpenSection("Search");
                return;
            }
            if (e.Key is VirtualKey.GamepadDPadRight or VirtualKey.Right)
            {
                FocusContent();
                e.Handled = true;
            }
        }

        /// <summary>
        /// Handle directional focus at the boundary between content and the navigation rail.
        /// </summary>
        private void ContentFocusBoundary(UIElement sender, NoFocusCandidateFoundEventArgs args)
        {
            if (args.Direction == FocusNavigationDirection.Left && Rail.Visibility == Visibility.Visible)
            {
                FocusLeftRail();
                args.Handled = true;
            }
        }

        /// <summary>
        /// Route system back requests through the current navigation context.
        /// </summary>
        private void OnBack(object? sender, BackRequestedEventArgs e)
        {
            if (e.Handled) return;
            if (ContentFrame.Content is MainPage main && main.TryGoBack()) e.Handled = true;
            else if (ContentFrame.Content is PlayerPage player && player.CloseOptions()) e.Handled = true;
            else if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
                e.Handled = true;
            }
            else if (Rail.Width == 76)
            {
                FocusLeftRail();
                e.Handled = true;
            }
        }
    }
}

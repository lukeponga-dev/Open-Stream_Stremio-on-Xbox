using System;
using System.ComponentModel;
using Windows.UI;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Open_Stream.Models;

public sealed class SeasonOption : INotifyPropertyChanged
{
    private bool _isSelected;
    public int Number { get; }
    public string Label { get; }
    public Brush PillBackground { get; private set; } = new SolidColorBrush(Color.FromArgb(217, 27, 39, 52));
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Create a season selector entry with its number and display label.
    /// </summary>
    public SeasonOption(int number, string label) { Number = number; Label = label; }

    /// <summary>
    /// Set selected.
    /// </summary>
    public void SetSelected(bool selected)
    {
        if (_isSelected == selected) return;
        _isSelected = selected;
        PillBackground = selected
            ? new SolidColorBrush(Color.FromArgb(255, 13, 148, 136))
            : new SolidColorBrush(Color.FromArgb(217, 27, 39, 52));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PillBackground)));
    }
}

public sealed class EpisodeOption
{
    /// <summary>
    /// Create an episode selector entry with artwork fallback and playback progress.
    /// </summary>
    public EpisodeOption(VideoItem video, Uri? fallbackThumbnail, double progress)
    {
        Video = video;
        Progress = progress;
        var thumbnail = Uri.TryCreate(video.Thumbnail, UriKind.Absolute, out var uri)
            ? uri : fallbackThumbnail;
        ThumbnailImage = thumbnail is null ? null : new BitmapImage(thumbnail);
    }

    public double Progress { get; }
    public Windows.UI.Xaml.Visibility ProgressVisibility => Progress > 0 ? Windows.UI.Xaml.Visibility.Visible : Windows.UI.Xaml.Visibility.Collapsed;
    public VideoItem Video { get; }
    public BitmapImage? ThumbnailImage { get; }
    public string EpisodeBadge => Video.EpisodeBadge;
    public string EpisodeRuntimeText => Video.EpisodeRuntimeText;
    public string EpisodeCardTitle => Video.EpisodeCardTitle;
    public string EpisodeOverview => Video.EpisodeOverview;
}

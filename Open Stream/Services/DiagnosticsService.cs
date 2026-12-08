using System.Collections.ObjectModel;
using System;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.Activation;
using Windows.Storage;
using Windows.System.Profile;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
namespace Open_Stream.Services;

public sealed class DiagnosticEntry
{
    public DateTimeOffset Time { get; init; } = DateTimeOffset.Now;
    public string Level { get; init; } = "INFO";
    public string Area { get; init; } = "app";
    public string Message { get; init; } = "";
    public string Display => $"{Time:HH:mm:ss.fff}  {Level,-5}  {Area,-12}  {Message}";
}

public sealed class DiagnosticsService
{
    private const int MaximumEntries = 300;
    public static DiagnosticsService Current { get; } = new();
    public ObservableCollection<DiagnosticEntry> Entries { get; } = new();

    /// <summary>
    /// Record an informational diagnostic message.
    /// </summary>
    public void Info(string area, string message) => Add("INFO", area, message);
    /// <summary>
    /// Record a warning diagnostic message.
    /// </summary>
    public void Warn(string area, string message) => Add("WARN", area, message);
    /// <summary>
    /// Record an error diagnostic message.
    /// </summary>
    public void Error(string area, string message) => Add("ERROR", area, message);

    /// <summary>
    /// Create and enqueue a diagnostic entry.
    /// </summary>
    private void Add(string level, string area, string message)
    {
        var entry = new DiagnosticEntry { Level = level, Area = area, Message = message };
        _ = AddAsync(entry);
    }

    /// <summary>
    /// Append a diagnostic entry asynchronously on the UI dispatcher.
    /// </summary>
    private async Task AddAsync(DiagnosticEntry entry)
    {
        try
        {
            var dispatcher = Windows.ApplicationModel.Core.CoreApplication.MainView.CoreWindow.Dispatcher;
            await dispatcher.RunAsync(
                Windows.UI.Core.CoreDispatcherPriority.Normal,
                () =>
                {
                    Entries.Insert(0, entry);
                    while (Entries.Count > MaximumEntries)
                    {
                        Entries.RemoveAt(Entries.Count - 1);
                    }
                });
        }
        catch (OperationCanceledException)
        {
            // Normal while the UI dispatcher is suspended or shutting down.
        }
        catch (ObjectDisposedException)
        {
            // Normal after the window has been torn down.
        }
    }
}

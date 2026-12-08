# Architecture

## UI composition

`App` initializes the UWP application. `ShellPage` hosts a left navigation rail and a `ContentFrame`. It initially navigates the frame to `MainPage`, collapses the rail for `PlayerPage`, and coordinates back navigation.

`MainPage` owns discovery, account/provider controls, library-facing workflows, and diagnostics. `DetailsPage` enriches title metadata, presents seasons and episodes when applicable, and requests stream candidates. `PlayerPage` prepares a selected stream and attaches media-player lifecycle events.

## Service layer

- `StremioAddonClient` reads add-on manifests and requests catalog, metadata, and stream resources.
- `StremioAccountClient` authenticates accounts, retrieves a user, restores sessions, and syncs add-on collections.
- `StremioStreamingServiceClient` tests a configured streaming service and prepares torrent playback URLs.
- `StreamResolver` classifies stream candidates so unsupported sources can be filtered before playback.
- `PrototypeSettings` manages application settings, local library data, and watch history.
- `DiagnosticsService` records informational, warning, and error entries.

## Local persistence

The code uses local settings/files for non-secret state such as watch progress. Account-session secrets are handled by `StremioAccountClient`, whose source documents Windows Credential Locker storage; it stores the account email separately in local settings.
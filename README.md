# Open Stream

**Entertainment, built for the big screen.**

Open Stream is a native media discovery and playback application for Windows and Xbox, developed by Kiwi Cloud. It brings compatible streaming providers together in a controller-first interface designed for the living room.

## Features

- Browse movie and television catalogs and discover content.
- Search titles, explore details and select seasons and episodes.
- Discover available streams from configured compatible add-ons.
- Progressive provider results with duplicate filtering and stream quality information.
- Native media playback, watch progress and Continue Watching.
- Sign in with your existing Stremio account and synchronise your configured add-ons.
- Xbox-friendly focus navigation and horizontal content rails.
- Playback server configuration and in-app diagnostics.

## Stremio account integration

Open Stream connects to your existing Stremio account. You can sign in using your Stremio account credentials directly within the app, without creating a separate Open Stream account.

1. Open Open Stream on Windows or Xbox.
2. Navigate to Profile and sign in with your Stremio account. If you are new, select **Sign up for Stremio** to create an account on the official registration website, then return to Open Stream to sign in.
3. Synchronise your Stremio add-ons to discover content and available streams from your configured providers.

Open Stream attempts to restore your saved account session when the app starts. You can also manually synchronise add-ons from the app.

Open Stream is an independent media client and is not an official Stremio application.

## Technology

| Component | Technology |
| --- | --- |
| Language | C# |
| Runtime | .NET 10 |
| UI | UWP / XAML |
| Platform SDK | Windows SDK 10.0.26100.0 |
| Packaging | MSIX / AppX |
| Architectures | x86, x64, ARM64 (configured) |
| Release configuration | Native AOT enabled |

## Getting started

1. Install Visual Studio with UWP development tools, .NET 10 SDK and Windows SDK 10.0.26100.0.
2. Open `Open Stream.slnx`.
3. Select Debug and x64.
4. Restore dependencies and build the solution.
5. Press F5 to deploy and debug locally.
6. Sign in to your Stremio account to synchronise add-ons, or configure compatible providers manually before requesting streams.

Use Visual Studio Developer PowerShell for command-line builds:

```powershell
msbuild "Open Stream.slnx" /restore /p:Configuration=Debug /p:Platform=x64
```

## Project structure

```text
Open Stream/
  Open Stream.slnx
  Open Stream/
    App.xaml
    ShellPage.xaml
    MainPage.xaml
    DetailsPage.xaml
    PlayerPage.xaml
    Controls/
    Models/
    Services/
    Styles/
    Assets/
    Package.appxmanifest
```

The shell manages navigation, MainPage handles discovery and library workflows, DetailsPage resolves episodes and streams, and PlayerPage handles playback. Services encapsulate provider requests, settings, account integration and diagnostics.

## Development status

Open Stream is under active development. Windows startup, WinRT collection interoperability and progressive stream rendering have received recent fixes. Full playback, Xbox hardware testing, Release Native AOT builds and Microsoft Store certification must be verified before claiming production readiness.

For startup troubleshooting, inspect `startup_crash.log` in the application's LocalState directory. Use Visual Studio MSBuild rather than assuming generic dotnet build supports the complete UWP toolchain.

## Content and providers

Open Stream is a media client, not a content hosting service. Availability depends on configured providers, network connectivity and supported playback formats. Users should only access content they are authorised to view.

## Publisher

Kiwi Cloud — developed by Luke Ponga.

## License

No license is specified in this repository. Contact the publisher regarding reuse or redistribution.

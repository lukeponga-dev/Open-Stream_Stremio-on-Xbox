# Overview

Open Stream is a controller-first media discovery and playback application for Windows and Xbox. It is written in C# with UWP/XAML and targets `net10.0-windows10.0.26100.0`.

The application can browse movie and television catalog data, search and inspect title details, select series episodes, request streams from configured compatible add-ons, and open supported streams in its native player. It also stores viewing progress and exposes diagnostics in the app.

## Repository map

- `Open Stream.slnx` — solution entry point.
- `Open Stream/` — application project.
- `Open Stream/App.xaml(.cs)` — app initialization.
- `ShellPage` — navigation rail and content frame.
- `MainPage` — discovery, profile, providers, library, and diagnostics workflows.
- `DetailsPage` — title/episode details and stream discovery.
- `PlayerPage` — media playback and progress handling.
- `Services/` — provider, account, settings, diagnostics, and playback helpers.
- `Controls/`, `Styles/`, and `Assets/` — reusable UI, styling, and app assets.

## Status boundaries

The README describes the project as under active development. It specifically says that full playback, Xbox hardware testing, Release Native AOT builds, and Store certification require verification before production-readiness claims.
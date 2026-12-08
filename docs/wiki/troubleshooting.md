# Troubleshooting

## Build does not work

Use a Visual Studio Developer PowerShell and build `Open Stream.slnx` with the SDK/tooling listed in [Setup and build](setup-build.md). The README warns that a generic `dotnet build` may not provide the full UWP toolchain.

## The app fails during startup

The README directs developers to inspect `startup_crash.log` in the application's LocalState directory. Reproduce under the Visual Studio debugger when possible, and check the in-app diagnostics records for the related error.

## Account/add-on synchronization fails

Confirm network connectivity and account credentials, then retry synchronization from the app. The startup path reports a failed account sync as a status message and recommends checking the connection before trying again.

## No streams appear

Verify that compatible providers are configured or synchronized, that the requested title/episode is supported by the provider manifest, and that the provider/network is reachable. The code logs provider requests through `DiagnosticsService`; use those entries to identify the failing provider or request.

## Playback fails

Check whether the selected source is supported by `StreamResolver`. For torrent sources, validate the configured streaming-service address; `StremioStreamingServiceClient.TestAsync` expects its `settings` endpoint to identify as a Stremio server. Review player and streaming-service diagnostics for the failing step.
# Setup and build

## Prerequisites

The repository README specifies:

- Visual Studio with UWP development tools.
- .NET 10 SDK.
- Windows SDK 10.0.26100.0.

The application project targets `net10.0-windows10.0.26100.0`. Packaging is configured for MSIX/AppX, and the README lists x86, x64, and ARM64 as configured architectures.

## Visual Studio workflow

1. Open `Open Stream.slnx`.
2. Select the `Debug` configuration and `x64` platform.
3. Restore dependencies and build.
4. Press F5 to deploy and debug locally.

## Command line

Use a Visual Studio Developer PowerShell:

```powershell
msbuild "Open Stream.slnx" /restore /p:Configuration=Debug /p:Platform=x64
```

The README advises using Visual Studio MSBuild rather than assuming a generic `dotnet build` covers the complete UWP toolchain.

## Before testing streams

Sign in and synchronize add-ons, or configure compatible providers manually. Stream availability still depends on those providers, the network, and supported source formats.
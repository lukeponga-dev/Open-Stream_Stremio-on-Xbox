# Contributing

There is no repository-specific contribution policy in the tracked documentation. The practices below are derived from the current project layout and build notes.

## Before changing code

- Keep UI behavior in the relevant page or reusable control, and move provider/account/playback logic into the appropriate service.
- Preserve the controller-first focus paths when modifying XAML controls or page navigation.
- Treat add-on, account, server, and stream data as external input; retain existing error and diagnostic handling.
- Do not make readiness, compatibility, or provider-availability claims unless they are verified.

## Verify changes

1. Build the solution using the documented Visual Studio/MSBuild path.
2. Exercise the changed UI workflow under the debugger.
3. For navigation changes, test keyboard and controller focus, back behavior, and return-from-player focus.
4. For provider/account/playback changes, inspect in-app diagnostics and test the relevant configured service.
5. Update this wiki and the root README if the user-visible behavior or setup requirements change.

## Scope and licensing

The root README says no license is specified in the repository. Seek direction from the publisher before reuse or redistribution.
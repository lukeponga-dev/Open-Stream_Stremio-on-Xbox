# Controller navigation

Open Stream uses a shell rail plus page-specific focus behavior for controller and keyboard navigation.

## Shell behavior

`ShellPage` hosts the navigation rail and content frame. Moving right from the rail with Right Arrow or Gamepad D-pad Right sends focus into the content. When no focus candidate is found moving left from content, the shell returns focus to the rail.

The shell collapses the navigation rail while `PlayerPage` is active. Its Back handling first gives `MainPage` and `PlayerPage` a chance to handle their current state, then uses the frame's back stack or focuses the rail as appropriate. Gamepad Y on the rail is handled when `MainPage` is active.

## Page behavior

`MainPage` records the last focused content control and restores it on return from details or playback when the control remains visible and enabled. It configures explicit XY-focus relationships for provider-management controls.

`DetailsPage` handles Gamepad B/Escape for back navigation and Gamepad shoulder buttons for its page-specific navigation. After leaving `PlayerPage`, it attempts to restore focus to the previously selected stream source; otherwise it uses the stream list or primary load-streams action.

When changing focus behavior, test both keyboard and controller paths, including back navigation and returning from the player.
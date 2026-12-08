# Changelog

All notable changes to XrShift. Versions follow [semantic versioning](https://semver.org); dates are when the version was published.

## 0.3.0

### New
- **Heads-up info** (Ctrl+Alt+I): a slim strip at the top of the view with the time, battery, what is playing, and processor and graphics load.
- **Reading mode** per screen: *Dark* turns white pages dark and keeps colours; *Crisp* sharpens small text and adds contrast.
- **Voice commands**: say "Shift" and a command (recenter, hide, show, move, bigger, smaller, info, game mode, home, settings). Offline, through Windows' own speech recognition. Off by default.
- **Game controller**: View + Menu together opens the quick menu in the glasses; d-pad to move, A to pick, B to close.
- **3D**: in the glasses' 3D mode (3840 x 1080) XrShift draws a picture per eye. Screens stand at their real distance, and a screen marked **3D video** shows side-by-side films in 3D.
- **First-run tour** in the glasses, and **Take the tour** in Settings.
- **Best settings guide** ([docs/GUIDE.md](docs/GUIDE.md)): screen sizes and distances for work, games and films, the glasses' own settings, and comfort tips.
- **XR Home**: a tab of its own with step-by-step setup, installed apps as round icons on a light panel, and a recording button for tuning hand tracking in your room.
- **VR mode** shows SteamVR games in the glasses through XrShift's own window, on either USB-C port, with an optional steady 60 frames a second.

### Better
- **Stationary mode** is easier:
  - Your screens appear in front of you the moment you switch.
  - Moving a screen is two presses of Ctrl+Alt+P: look at it, then look where you want it.
  - "All in front of me" turns the whole room to face you.
- Recentre works the same from the keys, the tray menu and the settings window in both modes.
- Hand tracking copes better with the dim camera picture: automatic exposure, plus a second, closer look when no hand is found.

### Fixed
- Stationary: resting your eyes near the edge of a big screen made the glasses re-centre their picture over and over (about once a second).
- XR Home no longer creates extra virtual monitors. Doing so froze the app for about 10 seconds and doubled the delay.
- XR Home's status in the settings window now updates after you leave it.

## 0.2.0

Midnight Aurora redesign: side menu, sizes in inches and distances in feet, Turn, Brightness, Follows me, Cinema preset, edge arrows, hand quick menu, Parsec extra monitors, a clean installer and uninstaller.

## 0.1.0

First public version: floating screens for XREAL One series glasses on Windows, Follow and Stationary modes, pinned windows and extra monitors.

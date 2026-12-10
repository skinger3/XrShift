# Changelog

All notable changes to XrShift. Versions follow [semantic versioning](https://semver.org); dates are when the version was published.

## 0.5.0

From the first run with the glasses in Stationary and UltraWide.

### Fixed
- Heads-up panels, messages and menus no longer slant and stretch when you look to the side in Stationary. They slide flat across the picture to where you look (along a 32:9 picture) and always stay whole.
- Size and Distance under Stationary options no longer change the size of the bars and messages. They only line up looking and pointing; screens and everything else keep one size, as on Windows' own desktop.
- A fist in XR Home no longer hides your screens, and leaving XR Home always brings them back. While screens are hidden the glasses say so and how to bring them back. An open palm also brings them back.
- Signs need a firmer hold (palm 1.2 s, fist 1 s), so a passing hand no longer recentres or hides by accident.
- Hand tracking: when the camera mixes up fingers for a picture or two (the pointer jumping to the little finger in a dim room), XrShift keeps the last good hand until the new one is seen a few times in a row. The tracker also re-finds hands more often instead of following a bad guess.
- A monitor that changes shape (Shape button) is refitted onto the held picture instead of overflowing it.
- The glasses changing size while a game runs no longer pulls XrShift back over the game.

### New
- **Connection check** on the Home page: which graphics chip the glasses' USB-C port is wired to ("Right port" or "Slower port", with which port to try), the picture and its refresh rate, and why (the glasses offer 120 Hz in 16:9, 60 Hz in UltraWide and 3D). If Windows leaves the glasses below what they offer, XrShift switches them up when it starts, keeping the size.
- **Smoother screens**: every screen now updates as often as the glasses refresh (120 times a second at 120 Hz) instead of at most 60. The Hz button on the Screen tab sets a screen to 60 Hz to spare the graphics card, for any screen. Extra monitors run at the glasses' rate too.
- **Automatic plain screen**: a game or video that goes full screen on the glasses gets them to itself, so widescreen gaming looks exactly as without XrShift. Your screens come back when it closes (Games > Automatic).
- Every shape of the glasses' picture (16:9, UltraWide 32:9, 21:9, 16:18) keeps its own layout.
- The Screen tab shows a monitor's Windows scale when it is above 100%, which is why text can look bigger in XrShift than on the glasses' own desktop.

### Faster
- Stationary at rest draws nothing new: when no screen changes and nothing is fixed to your view, the frame is not drawn or sent again, so the graphics card and Windows' compositor rest while you read.

## 0.4.0

### Stationary, rebuilt
- Stationary now works the way the glasses' own makers do it: the glasses hold one flat picture still in front of you and XrShift lays your screens out on it like windows on a monitor. Screens are flat, pixel-sharp, never stretched, and never move by themselves (the old "glide to where you look" is gone, and with it the jumping and recentring twice).
- **UltraWide 32:9**: switch it on in the glasses and you get two full-size screens side by side. XrShift notices the change, draws the whole 3840 x 1080 picture, and keeps a layout of its own for UltraWide.
- **Layouts**: One, Side by side, Three, Main + 2 and Grid, under the picture on the Screens page, with **Ctrl+Alt+T** in the glasses, or by voice ("Shift, side by side").
- **Focus** (**Ctrl+Alt+F**, "Shift, focus"): the screen you look at fills the view; again brings the others back. In Follow too.
- A new **arranger**: the glasses' picture drawn to scale with your screens on it. Drag to move (snaps to the middle, the edges and beside other screens), drag a corner or scroll to resize, double-click to fill, click a hidden screen to bring it back. It replaces the floor plan and 3D view in Stationary.
- Moving a screen with Ctrl+Alt+P now carries it smoothly where you look, in Stationary as in Follow.
- The HUD, menus and messages follow your gaze across the held picture.

### Follow
- **Anti-shake** (Screens > Follow options): tiny head movements are smoothed away so screens sit still; a real turn is followed at once. Off, Light, Medium (default) or Strong.

### Glasses and Windows
- The guide lists every setting in the glasses' own menu and what to choose with XrShift (Stabilizer on in Anchor, off in Follow; UltraWide; Screen Size and Distance; Screen Leveling; Text Enhancement; Laboratory memory).
- If Windows switches the glasses to Duplicate while XrShift runs, XrShift steps back and offers to switch to Extend, instead of covering the PC's own screen.
- XR Home no longer offers itself when XrShift starts: your screens come up as they were.

### Also new
- **Heads-up display**: panels in the corners of your view (clock with a seconds ring, processor/graphics/battery gauges, the glasses' mode and frame rate, what is playing, the voice assistant, a timer). Pick the parts on the new **HUD** page, with a preview.
- **Voice assistant**: answers in the HUD and out loud. New phrases: "status report", "what time is it", "battery", "system status", "what's playing", "pause", "play", "next track", "timer five minutes", "cancel timer", "commands".
- **Commands**: every key, phrase, hand sign and controller button in one list: the **Commands** page, and a box in the glasses (Ctrl+Alt+/, "Shift, commands", or the quick menu).
- **Hand reach** setting on the Hands page: how far the pointer moves for a small hand movement.

### Better
- Hand tracking finds hands far more often (the camera's picture noise is smoothed out instead of amplified), the pointer glides smoothly between camera pictures, and pinches are measured in 3D.
- Stationary mode always opens with your main screen in front of you, upright. A saved room with nothing ahead (every screen off to the side) is turned to face you.
- The Stationary page asks for the glasses' own menu values (Spatial Screen size in inches, distance in meters) instead of an angle. Screen distances show meters beside feet.

### Fixed
- A screen saved twice in a layout is read once.
- The build check on GitHub (newer Windows-only calls are now checked for the Windows version).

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

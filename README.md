# XrShift

**Floating screens for XR glasses on Windows.** Plug in your glasses and your laptop screen, extra monitors and any window you like (Teams, a browser, a film, a game) hang in the air around you, wherever you put them.

It's free and open source. New here? The **[best settings guide](docs/GUIDE.md)** shows how big and how far to set your screens for work, games and films.

It was built for **XREAL One Pro** glasses with the XREAL Eye camera, and it should work with any glasses in the One series. XrShift is an independent project; it isn't made or endorsed by XREAL.

![XrShift's home page: four ways to use your glasses](docs/images/home.png)

## Why it exists

XR glasses are a big private screen you can wear. Out of the box, though, Windows treats them as one more flat monitor stuck to your face. XrShift turns them into a desk's worth of screens that stay where you leave them. Your work tickets sit on the left, a video plays on the right and a game runs in front. You look at whichever one you need, and the text stays sharp enough to read all day.

## What you can do

**Choose how the screens behave.** The button on your glasses picks between two modes, and XrShift notices the change on its own. Each mode keeps its own screens and profiles.

- **Follow:** screens all around you, in every direction. Turn your head and they stay put; keep turning and you'll find the next one.
- **Stationary:** the glasses hold one flat picture still in front of you, rock-steady, and XrShift lays your screens out on it like windows on a monitor: sharp, flat, and they never move by themselves. Pick a layout (one screen, side by side, three, main + 2, grid), or drag screens around a picture of what the glasses show. Turn on the glasses' **UltraWide 32:9** and you get room for two full-size screens side by side; XrShift notices and keeps a layout just for it. In the glasses, **Ctrl+Alt+T** steps through the layouts and **Ctrl+Alt+F** lets one screen fill the view.

![Stationary in UltraWide: two full screens side by side on the glasses' 32:9 picture](docs/images/stationary.png)

**Arrange them like furniture.** Drag screens around a picture of the room from above, or around a picture of what's in front of you. Sizes are in inches and distances in feet, so "a 100-inch screen 10 feet away" means what it says. You can turn a screen to sit flat on a side wall, curve it, dim it, or make it a little heads-up screen that follows you. Presets lay everything out in one click: Row, Curve, 2 rows, Focus, and **Cinema** (one big curved screen, the rest out of the way).

![Screens laid out in front of you](docs/images/screens.png)

**Use real windows and real monitors.**

- **Pin a window:** any single window becomes a screen of its own, and it keeps updating even when it's hidden behind other windows.
- **Throw a window:** look at an empty spot and press **Ctrl+Alt+W**. The window you're working in lands right there as its own screen.
- **Add a monitor:** add real extra Windows desktops with a free, signed driver from Parsec. XrShift offers to set it up the first time.

**Easy on the eyes.** Give any screen a **reading mode**: *Dark* turns white pages dark and keeps the colours (the biggest help for long days of tickets and email), and *Crisp* sharpens small text. A **break reminder** nudges you to rest your eyes.

**A heads-up display.** Press **Ctrl+Alt+I** for a slim strip at the top of your view: the time, your laptop's battery, what's playing, and how busy the PC is.

**Talk to it, or use a controller.** Turn on **voice commands** and say "Shift, recenter", "Shift, hide" or "Shift, move". It uses Windows' own speech recognition, offline, on your PC. With an Xbox-style controller, press **View and Menu together** to open the quick menu in the glasses.

**3D films.** Mark a screen as **3D video** and switch the glasses to their 3D mode: each eye gets its own half of a side-by-side film, and your other screens stand at their real distance.

**A short tour.** The first time you put the glasses on, a few lines in the glasses show you the basics. Settings > Take the tour shows it again.

**Never lose a screen.** When a screen is out of view, a small arrow at the edge of the glasses points to it and shows its name. (Ctrl+Alt+A turns the arrows off.)

**See your keyboard.** An option for Follow mode: look down past your screens and they fade away so you can see your hands and desk. Look up and they're back. It only helps when the glasses' own dimming is set to clear; XrShift can't change the dimming.

![What the glasses show: the screen in front, arrows to the others](docs/images/glasses.png)

**Use your hands (Stationary mode).** Point and pinch, the way XR headsets work: raise your hand and a ray comes from it, with a ring where it lands. Pinch thumb and index finger to click (the ring fills as your fingers close), pinch and move to drag, pinch and hold for a right click, and pinch thumb and middle finger to scroll. Pinch a screen's edge to move it around the room, or pinch with both hands and pull apart to resize it. Point your index finger and move it up or down to scroll. A few hand signs do the rest: thumb up for the quick menu, an open palm held still to recentre, both palms for XR Home, and a fist to hide everything (another fist brings it back). If your room is dim, **Hands → Camera in a dim room → Strong** helps the camera see. It runs on your PC with Google's free MediaPipe hand tracker and the glasses' own camera; it's optional and set up from inside the app.

![Hand gestures page](docs/images/hands.png)

**Controls on every screen.** Look just below a screen and a bar of buttons appears there: Move, Closer, Farther, Smaller, Bigger, Turn, Shape (a pinned window becomes 16:9, 21:9 or 32:9), Hide, and a second row for watching things: play/pause, volume and brightness. Pinch a button, or just look at it (below). Look away and the bar goes. **Lock screens** in the quick menu keeps everything exactly where it is.

**Click with your head alone.** Turn on **Look to click** (Hands page, the quick menu, or **Ctrl+Alt+D**) and you don't need your hands at all: look at something and hold still. A cyan ring fills, then an orange one. Stay still and it clicks; move your head during the orange ring and it drags instead, until you hold still again. It's handy when your hands are full or the light is too poor for the camera. Turn it off while you read, or it will click wherever you rest your eyes.

**XR Home.** A home screen in the room, like the one on XR glasses' own devices: your open windows as big tiles on a panel in front of you. Point and pinch a tile (or look at it and press **Ctrl+Alt+Enter**) and that window comes into the room as a screen of its own. Your usual screens wait in their own profile, and "Leave Home" takes you back. Start it from the Home page or with Ctrl+Alt+Enter.

**Record what you see.** Press **Ctrl+Alt+R** (or **Settings → Record a clip**) and XrShift saves up to a minute of exactly what the glasses show as a video in your Videos folder. It's handy for showing someone what this is like, or for a bug report.

**Play games.**

- **Plain screen:** one click hands the glasses back to Windows as an ordinary monitor, with nothing in between, so games run at full speed. It's automatic: a game or video that goes full screen on the glasses gets them to itself (UltraWide included) and your screens come back when it closes.
- **VR mode (experimental):** play SteamVR games seated. The glasses become a headset that follows your head turns, and a gamepad does the rest. No Man's Sky is a good one to start with.

**Read without your glasses on.** If you normally wear glasses or contacts, the best fix is a pair of prescription lenses made for your XR glasses. Software can't change how your eyes focus. Until you have them, **Settings → Without your glasses** helps a lot: one slider sharpens text and boosts contrast, and one button makes every screen bigger.

## Install

1. Go to **[Releases](https://github.com/skinger3/XrShift/releases/latest)** and download `XrShift-<version>-win-x64.zip`.
2. Right-click the zip, choose **Extract All**, and open the folder.
3. Double-click **Install XrShift.cmd**. You don't need administrator rights, and you don't need to install anything else first.
4. Start **XrShift** from the Desktop icon or the Start menu.

Windows may show a blue "Windows protected your PC" box, because XrShift isn't signed by a paid certificate yet. Click **More info**, then **Run anyway**. The full source code is right here if you'd like to check it first.

**Then:** plug your glasses into a USB-C port that carries video, press **Win+P** and choose **Extend**. XrShift takes it from there, and a short guide walks you through the rest. To quit, close the XrShift window with **X**. Nothing keeps running afterwards.

You need Windows 10 or 11 (64-bit) and XREAL One series glasses.

## Uninstall

Open **Settings → Apps → Installed apps**, find **XrShift**, and choose **Uninstall**. This removes everything XrShift put on your PC:

- the app;
- its shortcuts;
- its settings and logs;
- the hand tracker;
- "start with Windows";
- its SteamVR registration.

If you added extra monitors, it also asks whether to remove the Parsec monitor driver. Keep it if another app uses it.

## Keys

These work from any program.

| Key | Does |
|---|---|
| Ctrl+Alt+S | Open XrShift |
| Ctrl+Alt+0 | Recentre: the way you face now becomes straight ahead |
| Ctrl+Alt+L | Look to point: off, jump, follow |
| Ctrl+Alt+M | Bring the mouse to where you're looking |
| Ctrl+Alt+P | Move the screen you're looking at: press, look where you want it, press again |
| Ctrl+Alt+T | Next layout (one screen, side by side, three, main + 2, grid) |
| Ctrl+Alt+F | Focus: the screen you look at fills the view; again brings the others back |
| Ctrl+Alt+I | Heads-up display on or off |
| Ctrl+Alt+/ | Every command, in the glasses (also on the app's Commands page) |
| Ctrl+Alt+PgUp / PgDn | Everything bigger or smaller |
| Ctrl+Alt+B | Hide all screens for a moment |
| Ctrl+Alt+A | Arrows to other screens on or off |
| Ctrl+Alt+W | Throw the window you're using to where you're looking |
| Ctrl+Alt+R | Record a clip of what the glasses show (again to stop) |
| Ctrl+Alt+Enter | XR Home: open it, pick the tile you look at, or bring the panel back |
| Ctrl+Alt+K | Hand gestures on or off |
| Ctrl+Alt+D | Look to click on or off |
| Ctrl+Alt+G | Plain screen |
| Ctrl+Alt+V | VR mode on or off |
| Ctrl+Alt+1 to 4 | Switch profile |
| Ctrl+Alt+Q | Quit |

## Privacy

- XrShift sends nothing over the internet. It talks to the glasses over their USB cable only.
- It reads the glasses' motion sensor and, in Stationary mode, their camera picture. The camera picture is used for hand tracking on your PC and is never saved.
- The only commands it sends to the glasses are "which mode are you in?" and "recentre".
- Voice commands use Windows' built-in speech recognition on your PC. They're off until you turn them on, and nothing you say leaves the PC.
- The heads-up strip reads what's playing from Windows' own media controls, on your PC.
- Setting up hand gestures downloads Google's open-source MediaPipe and its hand model. That's about 390 MB, kept in XrShift's own folder and removed when you uninstall.
- Settings and a log of the last run stay on your PC, in `%LOCALAPPDATA%\XrShift`.

## Good to know

- **Follow mode tracks turning, not moving.** If you lean or walk, the screens come with you. Over a long time "straight ahead" can drift a little; Ctrl+Alt+0 recentres.
- **In Stationary mode your screens share the one picture the glasses hold.** For more room, turn on the glasses' UltraWide mode, or use Follow mode, where screens can be all around you.
- **Follow mode has anti-shake.** Screens Follow options > Anti-shake smooths away tiny head movements so screens sit still; a real turn is followed at once.
- **Which USB-C port, and 60 or 120 Hz.** The Home page shows whether the glasses are on the laptop's strong graphics chip (the right port) and their refresh rate. The glasses offer 120 Hz in their normal picture and 60 Hz in UltraWide and 3D; your screens update that often too.
- **Each extra monitor costs a little.** Windows' compositor gets slightly slower with every extra desktop. Pinned windows cost almost nothing, so use them where you can.
- **Hand tracking needs decent light.** The camera sees in grey.
- **Tested on one laptop with one pair of glasses so far.** Reports from other setups are very welcome; please open an issue.

## Made with AI

XrShift was written by **Claude**, Anthropic's AI model, working as the developer. One person tested every version on their own laptop and glasses, decided what to build, and sent back logs and reports. The design, the code, the measurements and this README all came out of that back-and-forth. If something seems odd, it may well be. Please open an issue.

Several in-glasses ideas (look to click with its two rings, hand signs, the controls under each screen, the start card) came from [XReelOs](https://github.com/SpendinFR/XReelOs) by SpendinFR, an open-source (MIT) shell for the same glasses on Android. Thank you.

## For developers

You need the .NET 10 SDK. The SteamVR driver also needs Microsoft's C++ build tools.

```powershell
dotnet build XrShift.slnx
dotnet test XrShift.slnx
powershell -ExecutionPolicy Bypass -File scripts\install.ps1   # build and install for yourself
powershell -ExecutionPolicy Bypass -File scripts\release.ps1   # build the download zip
```

| Folder | What it is |
|---|---|
| `src/XrShift.Tracking` | Reads the glasses' motion sensor and works out where your head points, with prediction |
| `src/XrShift.Scene` | The maths of screens in space: layouts, profiles, presets, hand menu |
| `src/XrShift.App` | The app: Direct3D 11 renderer, window and screen capture, the settings window, hand tracking |
| `src/XrShift.SteamVR` | The SteamVR driver for VR mode (C++, Valve's OpenVR driver API) |
| `src/XrShift.Probe` | `xrprobe`, a command-line tool for checking and calibrating tracking |
| `tests` | Unit tests for tracking and scene |

What we know about how the glasses talk to a PC builds on open community work, in particular [kevindurb/xreal-linux](https://github.com/kevindurb/xreal-linux) and [nikryden/Screen-XREAL-1S](https://github.com/nikryden/Screen-XREAL-1S). Thanks also to [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (Direct3D for .NET), [MediaPipe](https://github.com/google-ai-edge/mediapipe) (hand tracking) and [Parsec's Virtual Display Driver](https://github.com/nomi-san/parsec-vdd) (extra monitors).

Keywords: XREAL One Pro Windows app, AR glasses multiple monitors, virtual screens, spatial desktop, 3DoF / 6DoF screen anchoring, floating windows, XR glasses productivity.

## License

MIT. See [LICENSE](LICENSE).

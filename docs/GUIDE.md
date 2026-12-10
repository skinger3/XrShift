# Getting the best out of XrShift

A practical guide to setting up your glasses and your screens for work, games and films. The numbers are for XREAL One Pro glasses (about 50 degrees of view across). Other glasses in the One series are close enough that the same advice holds.

## Two different "screen size" settings

There are two places to set a screen's size and distance, and they do different things:

- **XrShift's Screens page** sets the size and distance of each of *your* screens (the laptop screen, extra monitors, pinned windows). Size is in inches, distance in feet with meters beside it. All the sizes in this guide are these.
- **Your glasses' own menu** (double-click the glasses' button, then **Spatial Screen**) sets the size and distance of the one big picture the glasses show. On the One Pro it starts at **171 inches at 4 m**, which fills the whole view. Distance goes from 1 to 10 m. In Stationary mode XrShift lays your screens out on that picture, so making it bigger or smaller there makes all of them bigger or smaller together. If you change it, copy the two numbers to XrShift's **Stationary options** (Size and Distance) so that looking and pointing line up with what you see.

## Plugging in: which port, and why 60 or 120 Hz

XrShift's **Home** page shows how your glasses are connected, under **Your glasses now**:

- **Which graphics chip the USB-C port is wired to.** Many laptops have two: a strong one (NVIDIA or AMD) and a built-in one (Intel). One USB-C port goes to each. The glasses work on both, but on the built-in chip every picture has to be copied across, which costs smoothness and delay. XrShift says "Right port" or "Slower port". On many gaming laptops the right one is the port **without** the Thunderbolt mark.
- **The picture and its refresh rate.** The glasses set what they offer: **120 Hz** for their normal 16:9 picture, **60 Hz** in UltraWide and 3D. That's the glasses, not the port or XrShift. If Windows leaves them below what they offer, XrShift switches them up when it starts (never changing the size, so UltraWide stays UltraWide).
- **Your screens update as often as the glasses refresh:** 120 times a second at 120 Hz, so scrolling, video and the mouse look smooth. To spare the graphics card, a screen can be set to 60 Hz with the Hz button on the Screen tab.

So if things feel less smooth than your laptop's own screen: check that it says "Right port", and use the glasses' normal 16:9 picture rather than UltraWide when smoothness matters most (games, fast scrolling).

## The one idea that explains everything: angle, not inches

Your glasses always show the same picture: 1920 x 1080 pixels spread across about 50 degrees in front of you. A screen in XrShift looks sharp or soft depending on **how much of that view it fills**, not on its size in inches.

- A **65-inch screen at 6.5 feet (2 m)** and a **100-inch screen at 10 feet (3 m)** fill the same angle (about 40 degrees). In the glasses they look identical.
- A screen that fills the whole width of your view (about an **85-inch screen at 6.5 feet**, or the glasses' own 171 inches at 4 m) is drawn pixel for pixel: the sharpest it can be. You'd have to turn your head to read its corners, though.
- A screen that fills about **three quarters of your view (35 to 45 degrees)** is the sweet spot for reading. Text stays crisp, and you can see all four corners by moving only your eyes.

Distance only becomes real in the glasses' **3D mode**, where XrShift draws a picture per eye. There, a screen 6.5 feet away really feels 6.5 feet away.

## Quick picks

**Stationary** (the steadiest, best for work). The glasses hold one flat picture still in front of you and XrShift lays your screens out on it, like windows on a monitor. Pick a layout under the picture on the Screens page, or press **Ctrl+Alt+T** in the glasses:

| What you're doing | Layout | Glasses' picture |
|---|---|---|
| Work tickets, documents, email | **One** (the screen fills the picture: the sharpest it can be) | Normal 16:9 |
| Two work screens | **Side by side**: each one full size | **UltraWide 32:9** |
| Two screens without UltraWide | **Side by side** (each half the picture: fine for chat or a video, small for reading) | Normal 16:9 |
| Three screens | **Three**, or **Main + 2** (one big, two small on the right) | UltraWide 32:9 |
| Focus on one for a while | **Ctrl+Alt+F**: it fills the picture; again brings the others back | Either |

Drag a screen to move it (it snaps to the middle, the edges and beside the others), drag a corner or scroll to resize, double-click to fill the picture.

**Follow** (screens all around you, best for games, films and moving around). These are XrShift's own sizes: pick a screen on the Screens page and use **Size**, **Distance** and **Down / up** (the Sizes button has the common TV sizes). 6.5 ft is 2 m, 10 ft is 3 m.

| What you're doing | Screen | Where |
|---|---|---|
| Work, reading | **65 in at 6.5 ft** (about 40°) | Straight ahead, 5° below eye level |
| Films | **120 in at 10 ft**, or the **Cinema** preset | Straight ahead, a gentle curve (10 to 20°) |
| Games on a floating screen | **100 to 120 in at 10 ft** | Straight ahead |
| Fast games (shooters, racing) | **Plain screen** (Ctrl+Alt+G) | The glasses act as a normal monitor |

The presets along the bottom (Row, Curve, 2 rows, Focus, Cinema, Room) lay out everything in one click. If screens wobble with tiny head movements, set **Anti-shake** (Screens > Follow options) to Medium or Strong.

## Setting up for work

1. **Use Stationary mode.** Press the mode button on your glasses. The glasses hold the picture still in the room with their camera, so text doesn't wobble when you breathe, talk or lean. It's the calmest way to read for hours.
2. **Put your main screen slightly low.** About 5 degrees below eye level is where your eyes rest naturally, like a well-placed desk monitor. Looking up all day tires your neck.
3. **Bring screens to you, not the other way round.** Your main screen appears in front of you, upright, when you switch to Stationary. To move one: look at it, press **Ctrl+Alt+P**, look where you want it, and press **Ctrl+Alt+P** again. **Ctrl+Alt+0** brings the whole room back in front of you.
4. **Turn on Reading mode for text-heavy screens.** On the Screens page, pick a screen and click **Reading**:
   - **Dark** turns white pages dark and keeps the colours. It's the biggest help for eye strain with tickets, email and documents, because a big white page is a lot of light this close to your eyes.
   - **Crisp** sharpens small text and adds contrast.
5. **Make Windows' text a bit bigger.** For a monitor shown at about 40 degrees, Windows display scaling of **125%** (Settings > System > Display) makes small text comfortable. Pinned windows follow the scaling of the monitor they sit on.
6. **Prefer pinned windows to extra monitors.** Each extra Windows desktop slows the whole system's picture a little. We measured the delay from head movement to picture at 8 ms with none, about 20 ms with one and about 33 ms with three. A pinned window costs almost nothing.
7. **Turn on the comfort helpers** in Settings > In the glasses:
   - **Break reminder** every 30 minutes, for the 20-20-20 rule: every 20 minutes or so, look at something 20 feet away for 20 seconds.
   - **Heads-up display** (Ctrl+Alt+I), so the clock and your battery are always a glance away. Choose its parts on the **HUD** page.
   - On the Follow options page, **Dim others** makes the screen you're reading stand out.

## Setting up for games

1. **Plug into the right USB-C port.** On laptops with two graphics chips, one USB-C port is wired to the dedicated graphics card (NVIDIA or AMD) and another to the built-in Intel one. Use the dedicated card's port. On many gaming laptops that's the port **without** the Thunderbolt mark; your laptop's manual says which. The wrong port makes Windows copy every frame between the two chips.
2. **Fast games and widescreen games: Plain screen.** Start the game on the glasses' display (or move it there with **Win+Shift+arrow**). When it goes full screen, XrShift steps aside by itself and the glasses show it exactly as they do without XrShift, UltraWide included. Your screens come back when the game closes. You can also press **Ctrl+Alt+G**. To turn the automatic switch off, use **Games > Automatic**.
3. **Relaxed games on a floating screen:** pin the game's window (Screens > Pin a window) or show it on an extra monitor set to **120 Hz** (the 60/120 Hz button on the Screens page). Make it 100 to 120 inches at 10 feet.
4. **Cap the game's frame rate at 60 to 90.** If the game takes the whole graphics card, your screens stutter. XrShift tells you when this happens. A cap in the game's settings (or in the NVIDIA app) fixes it.
5. **Play with a controller.** Press **View and Menu together** to open XrShift's quick menu in the glasses: the d-pad moves along it, A picks, B closes. You can recentre, hide everything or switch profiles without touching the keyboard.
6. **VR mode** (Ctrl+Alt+V) turns the glasses into a seated SteamVR headset. Switch the glasses to Follow mode first. **Steady 60 fps** on the Games page halves the work for the graphics card.
7. **Darken the glasses.** Set the glasses' own dimming to its darkest setting for games and films: colours look richer and the room disappears.

## Films and 3D

1. Click the **Cinema** preset: one big curved screen in front, everything else out of the way.
2. A **gentle curve (10 to 20 degrees)** keeps the edges of a big screen in focus and at the same distance from your eyes.
3. **3D films (side-by-side):**
   1. Play the film full screen on a monitor, or in a window you've pinned.
   2. On the Screens page, select that screen and click **3D video**. The screen takes the right shape.
   3. Switch the glasses to their **3D mode** in their own menu (the desktop becomes 3840 x 1080). XrShift notices it and draws a picture per eye, so the film has depth and your screens stand at their real distance.
   4. Switch the glasses back to 2D when you're done.

   If your glasses show a flat ultrawide picture at 3840 x 1080 instead of 3D, turn off **Settings > 3D when wide**.

## Settings on the glasses themselves

Double-click the button on the glasses to open their menu; **+** and **-** move, a single click picks. Here is every setting in the XREAL One series menu and what to choose with XrShift. XrShift never changes these itself: it only reads which mode the glasses are in and, when you ask, recentres their picture.

| Glasses setting | With XrShift |
|---|---|
| **Mode button** (single click: Follow or Anchor) | **Anchor** is XrShift's Stationary: steadiest, best for work. **Follow** for games, films and moving around. XrShift notices the change by itself and keeps separate screens for each |
| Spatial Screen > **Stabilizer** | The glasses turn it on by themselves in Anchor (Stationary), and it only works there: the picture is rock-steady and XrShift's screens sit on it. Follow has XrShift's own **Anti-shake** instead (Screens > Follow options) |
| Spatial Screen > **UltraWide** (16:18, 21:9, 32:9) | **32:9** in Stationary gives room for two full screens side by side. XrShift notices it, draws the whole 3840 x 1080 picture, and keeps a layout of its own for it. 21:9 and 16:18 work too, each with its own layout. Screens keep the same size in every shape, just as Windows' own desktop does. Windows must be on **Extend**, or UltraWide shows nothing new |
| Spatial Screen > **Screen Size** and **Screen Distance** | Any size you like (One Pro starts at 171 in at 4 m): in Stationary all your screens grow or shrink with the picture. XrShift's own Size and Distance under Stationary options don't resize anything; copy the glasses' two numbers there only so looking and pointing land where you see. To resize one screen, drag its corner or use Size on the Screen tab |
| Text looks bigger with XrShift than on the glasses' own desktop | That screen runs at a Windows scale above 100% (the Screen tab shows it, e.g. "Windows 125%"). Lower it in Windows Settings > Display, or use an extra monitor, which runs at 100% |
| Spatial Screen > **Screen Leveling** | Use it if the held picture looks tilted in Anchor mode |
| Spatial Screen > **Spatial Anchor** (with the Eye camera) | Fine either way; with it, the picture also stays put when you lean or walk |
| Spatial Screen > **3D Mode** | For 3D films and games. XrShift draws a picture per eye (Settings > 3D when wide) |
| Spatial Screen > **Side View** | Shrinks the picture to a corner. XrShift keeps drawing; switch back when done |
| Spatial Screen > **Auto Transparency** | Personal taste: it changes the dimming with the light around you |
| Spatial Screen > **IPD Adjustment** | Set it once so the picture is sharp edge to edge |
| Display > **Color Temperature**, **Text Enhancement**, **Increase Brightness** | Text Enhancement on helps small text. XrShift's own Reading mode (per screen) adds dark pages and sharper text on top |
| Dimming (the glasses' dimming button) | **Clear** when you need your keyboard and desk; **darkest** for films and games |
| Other > **Laboratory** > UltraWide memory | Turn it on to start in UltraWide every time; XrShift picks up the right layout |
| Windows display mode (**Win+P**) | **Extend**, never Duplicate. If Windows switches to Duplicate by itself (it can, when the glasses change mode), XrShift pauses and offers to switch back |

## Comfort and fit

- **Sharp edge to edge?** If the edges of the picture blur, the glasses sit too high or too low on your nose. Try another nose pad. A good fit matters more than any setting.
- **Prescription:** software can't change how your eyes focus. If you wear glasses or contacts, prescription inserts for your XR glasses are worth it. Until then, Settings > Without your glasses helps.
- **Screens trail behind when you turn?** Raise **Glasses delay** (Settings > Steadiness). **They overshoot or jitter when you stop?** Lower it.
- **Screens move a little with your head?** Adjust **View angle** until they stay put.
- **Screens tilt or rise as you turn away?** Adjust **Level**.
- **"Straight ahead" drifted** after a long session in Follow mode: press **Ctrl+Alt+0**.

## Controls at a glance

**Every command in one place:** press **Ctrl+Alt+/** to see them in the glasses, or open the **Commands** page in the app.

**Keys** (from any program): Ctrl+Alt+0 recentre, Ctrl+Alt+P move a screen, Ctrl+Alt+T next layout, Ctrl+Alt+F focus one screen, Ctrl+Alt+I heads-up display, Ctrl+Alt+/ all commands, Ctrl+Alt+B hide all, Ctrl+Alt+G plain screen, Ctrl+Alt+S settings, Ctrl+Alt+Q quit.

**Voice** (HUD page > Listen for "Shift", offline): say **"Shift"**, then the command. It answers in the HUD and out loud.

| Say | Does |
|---|---|
| recenter / center / front | Brings the screens in front of you |
| hide / show | Hides or shows all screens |
| move / here | Moves the screen you're looking at (like Ctrl+Alt+P) |
| side by side / one screen / three screens | Lays the screens out |
| next layout / focus | The next layout; one screen fills the view (again to undo) |
| bigger / smaller | Everything bigger or smaller |
| heads up | Heads-up display on or off |
| commands / close | Shows or hides the list of commands |
| status report | The time, battery and how the PC is doing, spoken |
| what time is it / battery / system status | Just that one |
| what's playing / pause / play / next track | Media in any app |
| timer five minutes / cancel timer | A countdown in the HUD (1 to 90 minutes) |
| game mode | Plain screen on or off |
| home / settings / next profile / record | XR Home, the settings window, the next profile, record a clip |

**Controller:** View + Menu together opens the quick menu.

**Hands** (Stationary mode, with the Eye camera): point and pinch to click, thumb up for the quick menu, an open palm held still to recentre, and a fist held for a second to hide everything. While screens are hidden the glasses say so, and an open palm, another fist, Ctrl+Alt+B or "Shift, show" brings them back. In XR Home your hand is busy pointing, so a palm or fist there does nothing, and leaving XR Home always brings your screens back.

# Contributing to XrShift

Thanks for helping. XrShift is small, and every report from a new setup makes it better.

## Reporting a problem

Please [open an issue](https://github.com/skinger3/XrShift/issues/new/choose) and include:

- your glasses (model and firmware, if you know it) and which mode they were in (Follow or Stationary);
- your laptop or PC, and which graphics card the glasses were plugged into;
- what you did, what you expected, and what happened;
- the log of the last run: `%LOCALAPPDATA%\XrShift\last-run.txt`. It holds timings and settings, never window titles or screen contents. Have a look before attaching it.

## Building

You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). The SteamVR driver (VR mode) also needs Microsoft's C++ build tools; everything else builds without them.

```powershell
dotnet build XrShift.slnx
dotnet test XrShift.slnx
```

To try a change without glasses, run a short window that changes nothing on your PC, with settings kept in a scratch folder:

```powershell
$env:XRSHIFT_CONFIG = "$env:TEMP\xrshift-test"
dotnet run --project src\XrShift.App -- --window --seconds 20 --keep-monitors --keep-modes
```

`--shot FILE.png` saves a still of the scene; `--settings-shot FILE.png --page screen` saves a picture of the settings window.

## Code

- **C# on .NET 10.** The build uses the SDK's recommended analyzers; a pull request should build with no warnings.
- **Maths that can be tested belongs in `XrShift.Scene` or `XrShift.Tracking`, with tests.** `XrShift.App` is the Windows and graphics side.
- **Comments say why, in plain words.** Measurements and dates are welcome: they explain a choice better than adjectives.
- **Interface text is for people who aren't technical.** Short, plain, and it says what will happen.

## Pull requests

Keep each pull request to one change. Say how you tested it, ideally with real glasses. If it changes what people see, update the README or [docs/GUIDE.md](docs/GUIDE.md).

# POLProcessCycler

Cycle through selected Final Fantasy XI windows with a controller or global keyboard shortcuts. Choose two to eight characters and save the order you want to use across sessions.

## Install on Windows x64

1. Install the [64-bit .NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
2. Download the **win-x64.zip** asset from [Releases](https://github.com/hoagiep64/POLProcessCycler/releases). The automatic GitHub source archives are for developers.
3. Close any earlier copy, extract the entire ZIP into a new folder and run PolProcessCycler.exe. Keep SDL2.dll alongside it.

## Start cycling

Log in to your characters, click **Refresh**, and check the windows you want to include. Enable controller input or keyboard hotkeys, then click **Start**.

| Input | Forward | Back |
| --- | --- | --- |
| DualSense defaults | Share / Create | PS |
| Keyboard defaults, when enabled | Ctrl + Alt + F1 | Ctrl + Alt + F2 |

Use **Bind** to change a controller button. If another app intercepts PS, try another button. After changing bindings or refreshing devices, click **Start** again.

New installations sort by window title. Enter comma-separated names under **Preferred character order** and click **Save order**, or drag a character name or grip to the blue line. Dropping saves immediately. Move up and Move down also work. Press Esc or release outside the list to cancel a drag. Use the checkbox to include or exclude a character. Offline names retain their positions. Unlisted names follow alphabetically.

Minimize to the taskbar by default, or enable **Minimize to tray** and double-click the tray icon to return. Closing the window exits the app.

## Troubleshooting

- If switching fails after Alt+Tab, close open menus and check that POLProcessCycler and the game run at the same privilege level. Start with both running normally.
- **Retry blocked focus (Alt)** allows one simulated Alt tap during controller recovery. Turn it off if it highlights a browser menu.
- The status time measures the interval from starting a switch to confirming foreground focus. It excludes controller polling and game rendering.
- Settings are in `%LOCALAPPDATA%\POLCycler\settings.json`. To reset them, close the app and rename that file.

## Build and test

Install the .NET 10 SDK. Open POLProcessCycler.slnx or run these commands from the repository root.

```powershell
dotnet build POLProcessCycler.slnx -c Release
dotnet run --project tests/OrderTests.csproj -c Release
dotnet publish src/PolProcessCycler.csproj -c Release -r win-x64 --self-contained false -o artifacts/POLCycler
```

The test project is a console runner. It checks ordering, preferences and simulated focus transitions. Test live switching on Windows with the controller, keyboard and browser before publishing.

For a release, copy README.md and LICENSE into artifacts/POLCycler and compress that folder. Attach the ZIP to a release tagged with the project version.

## Licensing

[MIT](LICENSE) for POLProcessCycler. The build copies the bundled [SDL2 2.32.10 x64 runtime](https://www.libsdl.org/release/SDL2-2.32.10-win32-x64.zip) and its [license](vendor/SDL2/SDL-LICENSE.txt) from vendor/SDL2.

## Rapid travel in v2.1.6

- Tap Forward or Back for one character. Rapid taps that arrive together are combined by direction. For example, three Forward presses advance three slots, even when the intermediate windows do not all appear.
- For four or more selected characters, use **Bind** beside **Jump 3** to assign a spare controller button. With six characters this swaps slots 1 and 4, 2 and 5, or 3 and 6. **Clear** removes this binding.
- Enable **Hold to cycle** to take one step immediately, then repeat after 300 ms and every 135 ms while held. Release to stop repeating. A switch already requested can still finish.
- Both options start off. Binding stops cycling. Click **Start** afterward. Controller polling requests an 8 ms interval. Actual timing depends on Windows and the game.

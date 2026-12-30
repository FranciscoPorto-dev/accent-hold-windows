# Accent Hold for Windows

This is the Windows port of my [Accent Hold](https://github.com/FranciscoPorto-dev/accent-hold) project. I originally built it to bring the macOS-style press-and-hold accent picker to Linux on [niri](https://github.com/YaLTeR/niri), a Wayland compositor.

The Windows version keeps the same accent order and keyboard controls. I rewrote it in C# using Windows Forms and the Win32 API so it runs as a standalone tray app.

Hold **e** for 380 ms, then press **2** to type **é**. A quick tap types **e** immediately.

<p align="center">
  <img src="assets/picker.png" alt="The Windows picker showing è é ê ë ē ė ę with é highlighted in blue">
</p>

## Download and run

[Download AccentHold.exe for Windows x64](https://github.com/FranciscoPorto-dev/accent-hold-windows/releases/latest/download/AccentHold.exe) · [Release notes and source code](https://github.com/FranciscoPorto-dev/accent-hold-windows/releases/latest)

Save `AccentHold.exe` in a folder you want to keep and double-click it. The app is portable and requires 64-bit Windows 10 (1703 or later) or Windows 11 with .NET Framework 4.7.2 or newer.

Look for the teal **AH** icon in the notification area. Right-click it to pause, resume, or exit. Double-click it to toggle pause.

**Start at sign-in.** Press **Win+R**, enter `shell:startup`, and place a shortcut to the executable there. To uninstall, exit from the tray and delete the shortcut, executable, and any `AccentHold.exe.previous` backup.

## Updates

**Upgrading from v1.0.0?** That version has no updater. Choose **Exit** from the tray, [download the latest executable](https://github.com/FranciscoPorto-dev/accent-hold-windows/releases/latest/download/AccentHold.exe), replace the old file in the same folder, and open it again. Keep the same filename so your shortcuts still work.

Starting with v1.1.0, Accent Hold checks GitHub Releases shortly after launch and once a day. Right-click **AH** and choose **Check for updates** to check immediately. When an update is available, choose **Install** and confirm to download it and restart. You can keep using the current version until you approve the update.

The app compares the download with the size and SHA-256 digest reported by GitHub and checks that the program name and version match. The executable is unsigned. Updates require write access to the app folder. The previous executable is saved as `AccentHold.exe.previous`. To roll back, exit the app and restore that file to its original name.

## Type an accent

Hold **a, c, e, i, l, n, o, s, u, y** or **z**. You can release the letter once the picker appears. Shift and Caps Lock determine the case when the letter is pressed.

| Action | Keys or mouse |
| --- | --- |
| Pick immediately | Number shown under the accent, including numpad, or click |
| Move the highlight | Left, Right, Tab or Shift+Tab |
| Confirm the highlight | Enter |
| Keep the original letter | Esc, click elsewhere, or continue typing |

The picker appears above the caret, or below it near the top edge of the screen. If Windows and the focused app provide no caret position, it appears near the bottom of the active monitor.

## Games

Accent Hold leaves movement keys, key repeats, and number keys alone in recognized games. It checks the focused window, so you can switch to another app and use accents while the game stays open.

The picker skips Roblox Player even in windowed mode. You can still type accents in Roblox Studio. It also skips Unity and Unreal game windows and programs in common game library folders, including Steam, Xbox, Epic, and GOG.

Fullscreen and borderless fullscreen windows without a native Windows text caret are skipped too. This can include fullscreen browsers and terminals.

For a windowed game that still triggers the picker, add its executable name to `ACCENT_EXCLUDE` or double-click the tray icon to pause.

## Settings

Set these environment variables before launching the app. Exit any running instance first.

| Variable | Default | Effect |
| --- | --- | --- |
| `ACCENT_HOLD_MS` | `380` | Hold duration in milliseconds, from 100 to 5000 |
| `ACCENT_CAPS_LAYER` | `0` | Set to `1` to use Caps Lock with W/A/S/D as arrow keys. Turn off Caps Lock first. |
| `ACCENT_EXCLUDE` | `cs2.exe;dota2.exe;osu!.exe;Minecraft.Windows.exe;hl2.exe` | Semicolon-separated executable names where the picker and Caps layer are disabled. Replaces the default list of names. Automatic game detection stays active. |
| `ACCENT_UPDATE_CHECK` | `1` | Set to `0` to disable automatic GitHub checks. Manual checks remain available. |

For example, to increase the delay to 450 ms, run these commands from the executable's folder in PowerShell.

```powershell
$env:ACCENT_HOLD_MS = '450'
.\AccentHold.exe
```

## Compatibility and privacy

While enabled, the app uses Windows low-level keyboard and mouse hooks. It keeps temporary state for held keys and selection, and does not log or transmit keystrokes. Pausing removes both hooks.

The first letter passes through to the focused app. Choosing an accent sends Backspace and a Unicode character together using [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput). The clipboard stays untouched. The picker cancels when the focused window or control changes, or a reported native caret moves.

Use the picker in editable text. Some programs share a single window across fields or hide their caret, so the picker cannot always detect a changed insertion point. Elevated apps, games, custom editors, and input methods may block or interpret simulated input differently. Pause the app when you need normal letter repeat or add the program to the exclusion list.

## Build from source

Download and extract **Source code (zip)** from the [latest release](https://github.com/FranciscoPorto-dev/accent-hold-windows/releases/latest). Open Windows PowerShell in the folder containing `build.ps1` and run the following commands. The build uses the .NET Framework compiler included with Windows.

```powershell
.\build.ps1
.\bin\AccentHold.exe
```

## Tests

Exit the built copy before rebuilding. From the repository root in Windows PowerShell, run either command.

```powershell
.\build.ps1 -Test
.\build.ps1 -Integration
```

`-Test` exercises the picker logic without hooks. `-Integration` also briefly opens a Windows test editor and installs hooks. It simulates holds in the controller and exercises the real popup, focus checks, mouse selection, and Unicode replacement. Leave the test editor focused while it runs, with Caps Lock off and a Latin keyboard layout active.

From WSL, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./build.ps1 -Integration` for the full check.

## License

[MIT](LICENSE)

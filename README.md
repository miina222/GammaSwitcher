# Gamma Switcher

Double-click **GammaSwitcher.exe**, then click one of the three pink preset cards. The app always targets your current Windows main monitor.
Windows 10/11 x64, an NVIDIA-connected display, and .NET Framework 4.8 are required. No installation or administrator access is needed on a normal Windows desktop.

| Preset | Brightness | Contrast | Gamma | Global shortcut |
| --- | --- | --- | --- | --- |
| NM | 50% | 50% | 1.0 | Ctrl + Alt + 1 |
| DT | 60% | 50% | 1.5 | Ctrl + Alt + 2 |
| 3MOD | 70% | 50% | 2.0 | Ctrl + Alt + 3 |

- **Ctrl + Alt + G** cycles NM, DT, 3MOD, then NM.
- **Ctrl + Alt + 0** restores the original colors on all displays changed by the app.
- **Minimize** keeps the app and global shortcuts running. Right-click a preset card, the window background, or its tray icon for extra controls; double-click the tray icon to reopen the window.
- Closing the window or choosing **Exit** restores the original colors while **Restore colors on exit** is checked in the right-click menu. Uncheck that menu option to leave the last preset applied after exiting.
- **Windows startup** launches directly into the tray and applies **NM (50% brightness, 50% contrast, gamma 1.0)** to the main monitor, regardless of the previous preset. If NVIDIA or the monitor is not ready, the app stays hidden and retries. **Launch at Windows sign-in** in the right-click menu controls automatic startup.
- **Opening the executable yourself** shows the pink window and leaves your current colors in place. If the tray app is already running, it reopens the existing window. Your own preset choice takes precedence over a still-pending startup reset.
- The app follows the Windows main monitor automatically, including after display changes. If the main monitor is unavailable on the NVIDIA GPU, it never switches to a secondary monitor. A shortcut conflict is reported with a tray notification; buttons and the tray menu still work.

The app applies all three RGB channels through NVIDIA's native 1024-sample target gamma correction interface, and updates the corresponding per-user NVIDIA desktop color settings. Digital vibrance, hue, monitor backlight brightness, resolution, and refresh rate are untouched. A Control Panel window that is already open can display cached slider values; reopen it to read the saved values.

Keep the app in a writable folder. `settings.xml`, `GammaSwitcher.log`, and the temporary original-color backup `original-colors.xml` are kept next to the executable. The backup is saved before the first change. If the app or Windows closes unexpectedly, reopen the app and choose **Restore original colors** from the right-click menu. Keep this file until you are happy with your colors. A disconnected display's backup is retained until it can be restored. After a Windows startup launch, NM is the new restore-on-exit baseline, replacing an earlier main-monitor backup. Restoration uses NVIDIA's saved desktop color values; it does not capture another application's independent calibration LUT.

The native NVIDIA gamma interface is undocumented and may change with a driver update. An unsupported driver produces an error in the app. Games with exclusive display control, Windows color management, HDR/reference modes, and other color utilities can affect the visible result or override settings. The app does not force changes repeatedly, inject into games, or change NVIDIA reference/HDR mode. If the image does not change, check those modes in NVIDIA Control Panel and Windows.

## Validation

Tested with two connected NVIDIA displays. The native driver accepted NM, DT, and 3MOD on the primary display; all saved color values matched, and the original settings were restored and checked. Mathematical tests cover native structure layout, every ramp sample, the neutral NM curve, preset mappings, RGB balance, monotonicity, and invalid input. The compact pink window and keyboard shortcut behavior were also checked. Main-monitor selection is tested with the primary display listed second, missing, and with only a secondary display available. Startup/manual argument handling and the quoted startup command are tested. The actual registered startup command is tested from a non-NM state, with hidden startup, NM readback, manual reopening, and NM restore-on-exit verified without rebooting Windows. The visual appearance in a particular game still depends on that game's display mode and the active color pipeline.

## Windows startup

When enabled, automatic launch uses the current user's Windows Run entry named `GammaSwitcher`. It runs this executable with `--startup` after you sign in, keeps the window hidden in the tray, and resets the main monitor to NM. The previous preset and the restore-on-exit preference do not prevent this startup reset. Windows can delay startup apps during sign-in. No administrator access, service, or scheduled task is required. Keep this app folder in place while startup is enabled. If you move it, run the app from its new location and enable **Launch at Windows sign-in** there to update the path.

To stop automatic launch, uncheck **Launch at Windows sign-in** in the right-click menu, or disable GammaSwitcher under Windows Settings, Apps, Startup. Extracting the portable ZIP on another PC does not register it automatically; enable the menu option on that PC if desired.

## Build from source

All source is in `source/`. On Windows with .NET Framework 4.x installed, run `source/build.ps1` in PowerShell. It uses the Windows C# compiler, Windows Forms, and the installed NVIDIA driver. There are no NuGet dependencies or downloaded runtime components. The manifest requests ordinary user privileges.

Optional diagnostic commands (they write a report file):

```powershell
.\GammaSwitcher.exe --self-test C:\path\to\self-test.txt
.\GammaSwitcher.exe --diagnostics C:\path\to\diagnostics.txt
.\GammaSwitcher.exe --startup-status C:\path\to\startup.txt
```

The developer-only `--smoke-test` command briefly applies all presets to the primary display, verifies saved values, and restores the original colors in a `finally` block. It creates a recovery backup first, and refuses to run while a previous recovery backup exists. Do not use it while the interactive app is running.

## License and credits

GPL-3.0-or-later; see `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt`. The NVIDIA target gamma calculation, interface declarations, and registry identification method were adapted from Pete Batard's [nvBrightness](https://github.com/pbatard/nvBrightness). This is an independent utility, unaffiliated with NVIDIA.

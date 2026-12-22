# MiddleClickMove

[简体中文](README.md) · English

[![Windows build](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml)
[![Latest release](https://img.shields.io/github/v/release/morty6688/MiddleClickMove)](https://github.com/morty6688/MiddleClickMove/releases/latest)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-orange.svg)](https://github.com/the-shop/mitnc)

**[Download for Windows x64](https://github.com/morty6688/MiddleClickMove/releases/latest/download/MiddleClickMove.exe)** · [SHA-256 checksum](https://github.com/morty6688/MiddleClickMove/releases/latest/download/SHA256SUMS.txt)

Middle-click an empty part of a window’s title bar to move it to the next monitor on Windows 11 x64. With two monitors, each click switches sides. With more monitors, windows cycle from left to right, then top to bottom for monitors in the same column.

## Getting started

Download the EXE above or [build it from source](#build-from-source).

1. If you use DisplayFusion, quit it or disable its middle-click window movement feature to avoid moving the window twice.
2. Run `MiddleClickMove.exe`. Look for the two arrows in the system tray. Only one instance runs at a time.
3. Right-click the tray icon to pause or resume (`暂停中键跨屏`), launch at sign-in (`开机启动`), or exit (`退出`). Choose **About** (`关于`) to see the running version and open the GitHub repository. Launch at sign-in is off by default.

To move elevated windows such as X-Mouse Button Control (XMBC), right-click the tray icon, choose **Restart as administrator** (`以管理员身份重新启动`), and approve the Windows UAC prompt. If you cancel, the original instance keeps running. This restart option applies only to the current session and leaves startup settings unchanged. To return to normal mode, exit and relaunch normally.

### Launch at sign-in

Open **Launch at sign-in** (`开机启动`) from the tray menu. A native check mark indicates the current selection in the submenu. Changes take effect at the next sign-in. If you see `开机启动 · 已绑定其他路径`, the startup entry points to another copy of the EXE. To switch paths, disable startup from the original copy first.

- **Off** (`关闭`, default) removes the startup entry. Removing an elevated task may require UAC approval.
- **Normal** (`普通权限`) starts the current EXE through `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\MiddleClickMove`. Turn this off before moving the EXE.
- **Administrator** (`管理员权限`) requires an administrator account. A highest-privilege scheduled task starts the current EXE directly at interactive sign-in. No copy or shortcut is created. Setup may require UAC approval. Subsequent sign-ins do not. UAC stays enabled and no password is stored.

Only one startup mode is active at a time. Avoid duplicate startup shortcuts or external launchers. To elevate immediately, use **Restart as administrator** separately.

**Installation and updates.** Place the [release EXE](https://github.com/morty6688/MiddleClickMove/releases/latest) in a fixed directory writable only by administrators before enabling elevated startup. The task follows the full path without checking release tags or hashes. Anyone able to replace the file can change what runs elevated at sign-in. Avoid using a download or development directory.

Exit the old instance and overwrite the same file with a trusted update. Before moving, renaming, or uninstalling, turn off startup from the original location. A copy in another directory will not overwrite those settings.

## How windows move

Both title bar detection and layout use native behavior first, then general checks, then app-specific fixes.

- A top-level `HTCAPTION` hit triggers a move. For `HTCLIENT`, the child window under the pointer can also report `HTCAPTION`. Proximity to the top edge alone never triggers a move. With only one monitor, all middle clicks pass through.
- When you middle-click a background title bar, Windows gets the click to activate the window before it moves. MiddleClickMove never pins it on top or requests focus again after the move. The application may also handle the middle click on its title bar.
- Middle clicks on either taskbar pass through to Windows. MiddleClickMove does not monitor later foreground changes or reorder other windows.
- Windows and the app handle scaling first. MiddleClickMove then checks the bounds and moves the window back into the work area if needed. A DPI change or re-maximization requests a repaint, which cannot guarantee that controls are rearranged.
- Maximized windows are restored, moved to the target monitor, and maximized again.
- Resizable normal windows keep their relative position and visible width and height as fractions of each monitor's work area. A centered window at 75% width and 75% height stays centered at those proportions. Calculations exclude the taskbar and invisible DWM borders. Minimum sizes and pixel rounding can affect the result.
- For normal windows without a standard resizable frame, MiddleClickMove changes only the position by default and leaves scaling to Windows or the app. See the [FAQ](#faq) if controls are clipped.
- Moves run sequentially on a worker thread. There is no idle polling. Elevated, exclusive fullscreen, or unresponsive windows may not move.

### App compatibility

Title bar detection and layout are independent. For normal windows without a standard resizable frame, a DPI change starts a bounds check lasting about 450 ms. MiddleClickMove first repositions windows that extend beyond the work area. Only the miHoYo Launcher is scaled down proportionally if it still does not fit. It shares Starward’s frame refresh, which runs only when hidden margins become visible.

| App | Title bar detection | Layout after moving |
| --- | --- | --- |
| Weixin | App-specific, use the empty space at the top center | Corrects one small size drift within 450 ms of a DPI change for resizable normal windows |
| Eudic | App-specific, use the empty space at the top center | General |
| Futu Niuniu | App-specific, use the gaps on either side of the centered logo, away from search and trading controls | Shrinks the width by two pixels and restores it after re-maximizing to refresh blank areas |
| Xiaomi PC Manager | General child-window check | General bounds check and repositioning |
| miHoYo Launcher (HYP) | App-specific, click the empty space at the top center, clear of the navigation area and window buttons | Repositions first, then scales down proportionally and refreshes the frame if needed |
| Starward | Default detection | If a DPI change exposes the hidden frame margins, asks Starward to refresh the frame to remove white edges |
| Honkai Impact 3rd (mab), March7th Assistant | App-specific, click the top center of the main window, clear of buttons on either end | Maximizes only if the window still cannot fit after general correction |
| Zenless Zone Zero (OneDragon) | App-specific, click the gap between the app name on the left and the version information on the right | Maximizes only if the window still cannot fit after general correction |
| Readest | In the library, middle-click the middle of the search field or the gap before the menu on its right. In the reader, middle-click the book title at the top. Only the clicked window moves. | General |
| Steam | Native | Align a maximized window with the current work area if its bounds are wrong after a monitor move or a restore from minimized |
| X-Mouse Button Control (XMBC) | Native | General, tested with both apps running as administrator and System (Enhanced) scaling enabled for XMBC |

**Automatic adjustment on open.** While running and unpaused, MiddleClickMove briefly checks the main windows of the miHoYo Launcher, mab, OneDragon and March7th Assistant when shown. It repositions out-of-bounds windows on the same monitor, then tries proportional scaling if necessary. If a game assistant’s minimum size still exceeds the work area, it maximizes on that monitor. Windows that already fit stay unchanged. Run MiddleClickMove as administrator for elevated apps.

App-specific hit regions scale with DPI and apply only when a known main window reports a client-area hit. Custom layouts can change with app versions and window width. Use a visible gap clear of controls.

## FAQ

### Why are controls clipped or surrounded by blank space after a move?

If a window moves but controls on the right or bottom disappear, especially between monitors with different scale factors, try **System (Enhanced)** scaling for the affected app only. MiddleClickMove does not change Windows compatibility settings automatically.

For example, to try this with X-Mouse Button Control (XMBC), note the original setting first.

1. Right-click **`XMouseButtonControl.exe`** and open **Properties → Compatibility → Change high DPI settings**. For other apps, use their own executable. Leave `MiddleClickMove.exe` at its default settings.
2. Select **Override high DPI scaling behavior**, choose **System (Enhanced)** under **Scaling performed by**, then click **OK** and **Apply**.
3. Quit XMBC from the system tray, restart it, and open its settings. Middle-click the title bar to move the window back and forth. Check the gear icons on the right and the buttons along the bottom.

With this setting enabled, all 67 visible controls in XMBC 2.20.5 stayed within the window during three round trips between monitors at 300% and 200% scaling. Results vary by app. Fonts and icons may change in size or sharpness.

**To undo the change**, clear the checkbox or restore the previous option, then fully quit and restart the affected app.

If the window does not move, move the pointer continuously for about three seconds, then middle-click the title bar again. The app checks the pointer position once per second. If it detects two position changes without receiving any mouse events, it automatically reinstalls the mouse hook. Recovery preserves the pause setting and does not replay missed clicks. If the problem persists, check whether the app is paused, where you clicked on the title bar, and [administrator permissions](#getting-started).

### Mouse hook diagnostics

The mouse hook and recovery timer run on a dedicated thread. The main thread handles the tray and window show events. A background thread writes to `%LOCALAPPDATA%\MiddleClickMove\hook.log`. The next write after 1 MiB rotates the log, keeping one backup as `hook.log.1`. Elevated instances write only with the same user's standard desktop privileges. Entries may be lost if the shell is unavailable or the file is unwritable. Window moves continue independently.

| Event | Meaning |
|---|---|
| `slow-callback` | A mouse callback took at least 50 ms. `localMs` measures local handling. `totalMs` also includes time waiting for downstream hooks. |
| `hit-test-failed` | A title bar query failed. The entry includes elapsed time and the Windows error code. 1460 means timeout and 0 means no specific error was reported. |
| `watchdog-delayed` | At least 1.5 seconds elapsed between checks. A stalled thread or system sleep can cause this. |
| `hook-reinstalled` | The pointer moved without callbacks and the hook was reinstalled. This alone cannot confirm a timeout. |
| `install-failed`, `recovery-failed` | Initial registration or reinstallation failed. The entry includes the Windows error code. |

For middle clicks with a known target, diagnostics include its process ID and name when available. Default logging omits normal clicks, window titles and pointer coordinates.

## Build from source

Run `.\build.ps1` in PowerShell from the project directory. The script uses the 64-bit .NET Framework 4.x C# compiler included with Windows and writes `bin\MiddleClickMove.exe`. Exit any running copy of the build before rebuilding. No DisplayFusion, AutoHotkey, or NuGet packages are required.

## Automated builds and releases

Pushes to `main`, pull requests targeting `main`, and manual runs of **Windows build** produce a `MiddleClickMove-win-x64` artifact. Pushing a `v*` tag also publishes the EXE and checksum as a GitHub Release. Add release notes in `releases/<tag>.md` before tagging, or the workflow will use commit summaries.

## Manual testing

Try moving maximized, normal, and oversized windows in both directions between monitors with different scaling settings. Check a centered window at 75% of the work area width and height on both monitors. Repeat quickly and check the maximize button and each edge. Check Futu Niuniu for blank areas on the right and bottom, and Steam for overlap with the taskbar. Move Chrome from the secondary monitor over Codex on the primary monitor. Switch between Chrome, Codex, and a third application and verify that the selected window is visible in front each time. Verify that browser tab middle clicks, pause, resume, and exit still work.

## License

This project is licensed under the [MITNC-1.0](LICENSE).

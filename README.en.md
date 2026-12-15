# MiddleClickMove

[简体中文](README.md) · English

[![Windows build](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml)
[![Latest release](https://img.shields.io/github/v/release/morty6688/MiddleClickMove)](https://github.com/morty6688/MiddleClickMove/releases/latest)

**[Download for Windows x64](https://github.com/morty6688/MiddleClickMove/releases/latest/download/MiddleClickMove.exe)** · [SHA-256 checksum](https://github.com/morty6688/MiddleClickMove/releases/latest/download/SHA256SUMS.txt)

Middle-click an empty part of a window’s title bar to move it to the next monitor on Windows 11 x64. With two monitors, each click switches sides. With more monitors, windows cycle from left to right, then top to bottom for monitors in the same column.

## Getting started

Download the EXE above or [build it from source](#build-from-source).

1. If you use DisplayFusion, quit it or disable its middle-click window movement feature to avoid moving the window twice.
2. Run `MiddleClickMove.exe`. Look for the two arrows in the system tray. Only one instance runs at a time.
3. Right-click the tray icon to pause or resume (`暂停中键跨屏`), launch at sign-in (`开机启动`), or exit (`退出`). Launch at sign-in is off by default.

The startup option sets the `MiddleClickMove` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Turn it off before moving the EXE. To uninstall, disable startup, exit the app, and delete the EXE.

## How windows move

- Windows must identify the clicked area as a title bar (`HTCAPTION`). Other middle clicks pass through to the application. With only one monitor, all middle clicks pass through.
- Maximized windows are restored, moved, and maximized again. A two-pixel resize forces Futu Niuniu to redraw after a DPI change. If Steam’s maximized window misses the work area, the app adjusts its size and position separately to keep the title bar clear of the taskbar.
- Normal windows keep their outer dimensions in physical pixels and their relative position where possible. If a window has to shrink, it keeps the smaller size on the return trip. Application minimum sizes may limit resizing.
- Moves run sequentially on a worker thread. There is no idle polling. Elevated, exclusive fullscreen, or unresponsive windows may not move.

## Build from source

Run `.\build.ps1` in PowerShell from the project directory. The script uses the 64-bit .NET Framework 4.x C# compiler included with Windows and writes `bin\MiddleClickMove.exe`. Exit any running copy of the build before rebuilding. No DisplayFusion, AutoHotkey, or NuGet packages are required.

## Automated builds and releases

Pushes to `main`, pull requests targeting `main`, and manual runs of **Windows build** produce a `MiddleClickMove-win-x64` artifact. Pushing a `v*` tag also publishes the EXE and checksum as a GitHub Release. Add release notes in `releases/<tag>.md` before tagging, or the workflow will use commit summaries.

## Manual testing

Try moving maximized, normal, and oversized windows in both directions between monitors with different scaling settings. Repeat quickly and check the maximize button and each edge. Check Futu Niuniu for blank areas on the right and bottom, and Steam for overlap with the taskbar. Verify that browser tab middle clicks, pause, resume, and exit still work.

## License

This project is licensed under the [MIT License](LICENSE).

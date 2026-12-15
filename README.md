# MiddleClickMove

简体中文 · [English](README.en.md)

[![Windows 构建](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/morty6688/MiddleClickMove/actions/workflows/build.yml)
[![最新版本](https://img.shields.io/github/v/release/morty6688/MiddleClickMove)](https://github.com/morty6688/MiddleClickMove/releases/latest)

**[下载 Windows x64 EXE](https://github.com/morty6688/MiddleClickMove/releases/latest/download/MiddleClickMove.exe)** · [SHA-256 校验文件](https://github.com/morty6688/MiddleClickMove/releases/latest/download/SHA256SUMS.txt)

在 Windows 11 x64 上，用鼠标中键点击窗口标题栏空白处，将窗口移到下一块显示器。双屏时往返移动，多屏时按工作区从左到右、同列从上到下循环。

## 使用

直接下载上方 EXE 即可使用。若下载的是源码，请先按[构建说明](#构建)生成 EXE。

1. 如果正在使用 DisplayFusion，请先退出它或关闭它的标题栏中键移动功能，避免同一次点击移动两次。
2. 双击 `MiddleClickMove.exe`。程序在系统托盘显示双箭头图标，重复启动会自动退出。
3. 右键托盘图标可暂停、恢复、设置开机启动或退出。默认不开机启动。卸载前先取消开机启动，再退出并删除文件。

开机启动只写入当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\MiddleClickMove`。移动 EXE 前请先取消开机启动。

## 移动规则

- 通过 Windows 的标题栏命中测试识别中键。普通客户区、标签页等由应用自行处理。自绘标题栏需要应用返回 `HTCAPTION`。只有一块显示器时中键照常传递。
- 最大化窗口会先还原，移到目标工作区后再最大化。富途牛牛额外触发一次两像素宽度变化，让 Qt 刷新窗口内容。Steam 最大化后若边界偏移，程序分两步调整尺寸和位置，防止顶部被任务栏遮挡。
- 普通窗口优先保持外框物理像素尺寸和相对位置。工作区较小时缩小，返回大屏时沿用缩小后的尺寸。应用的最小尺寸限制可能影响结果。
- 跨屏操作在工作线程中依次执行，空闲时没有定时扫描。不同权限级别的窗口、独占全屏和无响应程序可能无法移动。

## 构建

在项目目录运行 `.\build.ps1`。使用 Windows 自带的 .NET Framework 4.x 64 位 C# 编译器，输出单个 `bin\MiddleClickMove.exe`。重新编译前请先通过托盘退出旧版本。无需安装 DisplayFusion、AHK 或 NuGet 依赖。

## 自动构建与发布

推送到 `main`、向 `main` 提交 PR 或手动运行 Windows build 工作流时，GitHub Actions 会编译并提供 `MiddleClickMove-win-x64` 构建产物。推送 `v*` 标签还会发布包含 EXE 和校验文件的 GitHub Release。发布前可在 `releases/<标签>.md` 撰写版本说明，缺省时使用提交摘要。

## 手动验收

在不同缩放的两块屏幕上分别测试最大化、普通和超大普通窗口。连续中键往返后检查最大化按钮和窗口四边。富途需检查右侧和底部内容是否完整，Steam 需检查是否跨过屏幕边界。再验证浏览器标签页中键、暂停、恢复和退出。

## 许可证

本项目采用 [MIT 许可证](LICENSE)。

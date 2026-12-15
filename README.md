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

要移动 XMBC 等高权限窗口，右键托盘图标，选择「以管理员身份重新启动」，再确认 Windows 的 UAC 提示。取消授权时原实例继续运行。管理员模式只对本次运行生效，不会改变开机启动设置。要恢复普通模式，请退出后正常启动。

开机启动只写入当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\MiddleClickMove`。移动 EXE 前请先取消开机启动。

## 移动规则

- 通过 Windows 的标题栏命中测试识别中键。普通客户区、标签页等由应用自行处理。自绘标题栏需要应用返回 `HTCAPTION`。只有一块显示器时中键照常传递。
- 中键点击后台窗口的标题栏时，先让 Windows 激活该窗口，再跨屏移动。程序不会设置「始终置顶」，移动结束后也不会再次抢焦点。应用自身的标题栏中键操作可能同时触发。
- 主副屏任务栏上的中键操作直接交给系统。程序不会监听跨屏后的前台切换或重排其他窗口。
- 最大化窗口会先还原，移到目标工作区后再最大化。富途牛牛额外触发一次两像素宽度变化，让 Qt 刷新窗口内容。Steam 最大化后若边界偏移，程序分两步调整尺寸和位置，防止顶部被任务栏遮挡。
- 可调整大小的普通窗口按两块屏幕扣除任务栏后的工作区换算可见宽度、高度和相对位置。例如，居中且宽、高各占 75% 的窗口跨屏后仍居中，宽、高仍各占 75%。计算时排除 DWM 不可见边框，应用的最小尺寸和像素取整可能影响结果。
- 对于没有标准可调整边框的普通窗口，程序只移动位置，让应用或 Windows 处理缩放。遇到控件裁切时，请参阅[常见问题](#常见问题)。
- 跨屏操作在工作线程中依次执行，空闲时没有定时扫描。不同权限级别的窗口、独占全屏和无响应程序可能无法移动。

## 常见问题

### 跨屏后按钮被裁切或窗口内出现大片空白怎么办？

如果窗口能移到另一块屏幕，但右侧或底部的控件显示不全，尤其是两块屏幕的缩放比例不同时，可以只对出现问题的应用尝试 Windows 的**系统（增强）**缩放。MiddleClickMove 不会自动修改兼容性设置。

以 X-Mouse Button Control（XMBC）为例，修改前先记下原来的设置。

1. 右键单击 **`XMouseButtonControl.exe`**，打开「属性」→「兼容性」→「更改高 DPI 设置」。其他应用请选择其自身的 EXE，保留 `MiddleClickMove.exe` 的默认设置。
2. 勾选「替代高 DPI 缩放行为」，在「缩放执行者」中选择「系统（增强）」，确定并应用。
3. 从系统托盘完全退出 XMBC，重新启动并打开设置窗口。用中键点击标题栏往返移动，检查右侧齿轮和底部按钮是否完整。

在 XMBC 2.20.5 上，启用该设置后，窗口在 300% 和 200% 缩放的屏幕之间往返 3 次，67 个可见控件均未越界。其他应用的效果可能不同，字体、图标大小和清晰度也可能变化。

**恢复原设置**时，回到同一位置，取消勾选或还原原先的选项，再完全退出并重启该应用。

如果中键点击后窗口完全不动，请先检查标题栏点击位置和[运行权限](#使用)。

## 构建

在项目目录运行 `.\build.ps1`。使用 Windows 自带的 .NET Framework 4.x 64 位 C# 编译器，输出单个 `bin\MiddleClickMove.exe`。重新编译前请先通过托盘退出旧版本。无需安装 DisplayFusion、AHK 或 NuGet 依赖。

## 自动构建与发布

推送到 `main`、向 `main` 提交 PR 或手动运行 Windows build 工作流时，GitHub Actions 会编译并提供 `MiddleClickMove-win-x64` 构建产物。推送 `v*` 标签还会发布包含 EXE 和校验文件的 GitHub Release。发布前可在 `releases/<标签>.md` 撰写版本说明，缺省时使用提交摘要。

## 手动验收

在不同缩放的两块屏幕上分别测试最大化、普通和超大普通窗口。将普通窗口居中并调到工作区宽、高的 75%，检查双向移动后的占比和位置。连续中键往返后检查最大化按钮和窗口四边。富途需检查右侧和底部内容是否完整，Steam 需检查是否跨过屏幕边界。从副屏把 Chrome 移到主屏覆盖 Codex，再在 Codex、Chrome 和第三个应用之间切换，确认每次选中的窗口都显示在前面。再验证浏览器标签页中键、暂停、恢复和退出。

## 许可证

本项目采用 [MIT 许可证](LICENSE)。

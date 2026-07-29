# PinGlass

> 把 PNG、JPG 等图片贴在 Windows 屏幕任意位置。摆好位置与透明效果，右键一锁，图片保持置顶，鼠标操作全部穿透。

[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?logo=windows&logoColor=white)](https://github.com/dhujsi/PinGlass/releases/latest)
[![Release](https://img.shields.io/github/v/release/dhujsi/PinGlass?display_name=tag)](https://github.com/dhujsi/PinGlass/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

PinGlass 是一个仅约 30 KB 的 Windows 屏幕图片贴纸工具。它适合把角色立绘、备忘图、参考图、装饰素材或直播挂件固定在桌面上；锁定后不抢焦点，也不会挡住点击、拖拽和滚轮操作。

![PinGlass 实际效果：图片固定在桌面右下角](assets/pinglass-demo.png)

## 功能亮点

- **自由摆放**：直接拖动图片改变位置，拖动蓝色边缘或四角调整大小。
- **真正穿透**：右键图片即可锁定，同时开启鼠标穿透与禁止抢焦点。
- **始终置顶**：图片固定在其他窗口上方，不受窗口切换影响。
- **透明度调节**：整体透明度可在 5%～100% 之间调节。
- **亮度转透明度**：支持“越亮越透明”去白底，以及“越暗越透明”去黑底。
- **托盘管理**：锁定后从任务栏通知区域的小图标解锁、更换图片或退出。
- **自动恢复**：记住上次图片、位置、大小、锁定状态和透明设置。
- **完全离线**：不联网、不上传图片、不收集数据。
- **单文件运行**：无需安装，没有额外 DLL，直接运行 `PinGlass.exe`。

## 下载

前往 [Releases](https://github.com/dhujsi/PinGlass/releases/latest) 下载最新版 `PinGlass.exe`。

运行环境：Windows 10 或 Windows 11，系统自带 .NET Framework 4.8。程序无需管理员权限。

> Windows SmartScreen 可能提示“未知发布者”，这是因为个人开源构建没有商业代码签名证书。你可以直接审阅本仓库源码并自行构建。

## 使用方法

1. 运行 `PinGlass.exe` 并选择图片。
2. 拖动图片移动；拖动蓝色边框或四角缩放。
3. 打开托盘菜单的“图片显示设置”，按需要调整整体透明度或亮度转透明度。
4. 在图片上点右键完成锁定。
5. 锁定后，点击、拖拽、滚轮等鼠标操作会直接交给图片下方的窗口。
6. 需要修改或退出时，右键任务栏通知区域中的 PinGlass 图标。

托盘图标双击也可以快速切换锁定/解锁状态。在编辑模式下，还可以把新图片文件直接拖到贴图上进行更换。

## 支持的格式

PNG、JPG/JPEG、BMP、GIF（首帧）、TIFF 和 ICO。PNG 原有的 Alpha 透明度会被保留。

## 亮度转透明度

“越亮越透明”适合带白色背景的线稿、贴纸和截图；“越暗越透明”适合带黑色背景的光效或素材。转换强度为 100% 时，纯白或纯黑像素会完全透明，中间亮度会平滑过渡，不是生硬的颜色抠图。

## 设置保存位置

程序会把设置保存在：

```text
%LocalAppData%\PinGlass\settings.ini
```

其中只包含图片路径、窗口位置/大小和显示选项，不包含图片内容。

## 从源码构建

仓库不依赖 Visual Studio 或 .NET SDK。在 Windows PowerShell 中运行：

```powershell
.\build.ps1
```

脚本直接调用 Windows 自带的 .NET Framework C# 编译器，产物位于 `dist\PinGlass.exe`。

运行内置自测：

```powershell
$process = Start-Process .\dist\PinGlass.exe -ArgumentList '--self-test' -Wait -PassThru
$process.ExitCode
```

退出码 `0` 表示以下测试全部通过：

- 亮/暗两种亮度转透明度算法
- Windows 分层透明窗口渲染
- 锁定后的鼠标穿透与不抢焦点样式
- 解锁后的交互恢复

## 项目结构

```text
PinGlass.cs              单文件 C# 源码
build.ps1                零依赖构建脚本
dist/PinGlass.exe        已构建的单文件程序
assets/pinglass-demo.png 实际效果图
```

## 许可证

PinGlass 使用 [MIT License](LICENSE) 开源。

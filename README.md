# AutoScreenShot

[English](README_EN.md) · [下载 AutoScreenShot.zip](https://github.com/liamgdtwl/AutoScreenShot/releases/latest/download/AutoScreenShot.zip) · [全部版本](https://github.com/liamgdtwl/AutoScreenShot/releases)

![主界面](docs/screenshots/main.png)

Windows 桌面自动截图工具，使用 WPF、Windows Forms 和 MahApps.Metro。

## 在另一台电脑上运行

当前项目面向 **Windows x64**，目标框架为 .NET 8。目标电脑需要：

- Windows 10 或更高版本，x64 处理器
- **.NET 8 Windows Desktop Runtime x64**。它包含运行 WPF/Windows Forms 桌面应用所需的 .NET Runtime；只安装普通 .NET Runtime 或 ASP.NET Core Runtime 不够。

下载时选择 [.NET 8 下载页](https://dotnet.microsoft.com/download/dotnet/8.0) 中的 **Desktop Runtime → Windows → x64**。不需要安装 .NET SDK、Visual Studio 或开发工作负载。

解压发布压缩包后，运行 `AutoScreenShot.exe`。请保留并一起传输同目录的 DLL、`.deps.json` 和 `.runtimeconfig.json` 文件；此轻量版本不是独立单文件，不能只拷贝 EXE。

## 使用

选择显示器、输出文件夹和图片格式，点击「立即截图」测试。设置间隔后点击「开始任务」，再次点击「结束任务」。默认间隔为 5 分钟。点击「保存设置」保留配置。

**请使用专用文件夹。** 启用自动清理后，程序会递归删除输出目录及子目录里超过保留期的 JPG、JPEG、PNG、BMP 文件，包括其他程序保存的图片。

## 构建

Windows x64 安装 .NET 8 SDK 和 PowerShell 7 后，在源码根目录运行：

```powershell
pwsh -File ./release.ps1 -Version 1.0.0
```

输出为 `artifacts/AutoScreenShot.zip`。推送形如 `v1.0.0` 的新版本标签会触发 GitHub Actions 构建并发布。

## 功能

- 立即截图或按间隔自动截取选定显示器。
- 保存为 JPG、PNG 或 BMP，可设置 JPG 质量和灰度；PNG 可选 256 色调色板。
- 文件名格式支持 `%Y` 年、`%M` 月、`%D` 日、`%H` 时、`%N` 分、`%S` 秒；反斜杠可创建子目录。
- “打开文件夹”每次读取已保存的配置，按当前时间计算截图目录。子目录不存在时打开输出根目录，不扫描历史截图。
- 支持最小化到系统托盘、开机启动、登录后自动截图和锁屏/无操作暂停。
- 可按保留天数清理截图目录中的旧图片。

## 设置文件

设置保存在 `%LOCALAPPDATA%\AutoScreenShot\settings.json`。这是 JSON 纯文本文件，可用记事本编辑。旧位置 `%LOCALAPPDATA%\AutoScreenshot` 中的设置会在首次启动时迁移。

## 运行环境支持状态

本项目目前仍以 .NET 8 为目标。微软已于 **2026-11-10** 结束 .NET 8 支持，因此该运行时不再获得常规安全更新。[微软 .NET 支持生命周期](https://dotnet.microsoft.com/platform/support/policy)。建议后续将项目升级到受支持的 .NET LTS 版本，再发布给更多电脑使用。

截图使用 Windows 自带屏幕捕获和图像编码 API。应用图标为 `Assets/AutoScreenShot.ico`；ImageMagick 仅用于准备图标资源，不是运行依赖。

## 许可证

[MIT](LICENSE) · [第三方声明](THIRD-PARTY-NOTICES.txt)

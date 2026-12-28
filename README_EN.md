# AutoScreenShot

[中文](README.md) · [Download AutoScreenShot.zip](https://github.com/liamgdtwl/AutoScreenShot/releases/latest/download/AutoScreenShot.zip) · [Releases](https://github.com/liamgdtwl/AutoScreenShot/releases)

Capture a selected display on demand or at regular intervals. The Windows desktop app has a Simplified Chinese interface.

![Main window](docs/screenshots/main.png)

## Run

On Windows 10 or later (x64), install the [.NET 8 Windows Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0). .NET 8 has reached end of support. Extract the entire ZIP and run `AutoScreenShot.exe` alongside its DLLs and JSON files.

1. Select a monitor and a dedicated output folder. Click **立即截图** to test.
2. Choose JPG, PNG or BMP. Options include JPEG quality, grayscale and indexed PNG. Use `%Y-%M-%D\%H-%N-%S` to group files by date.
3. Set an interval (default 5 minutes). Click **开始任务** to start or **结束任务** to stop. Click **保存设置** to save preferences.

The app supports tray mode, launch at login and pausing while locked or idle. Settings are stored in `%LOCALAPPDATA%\AutoScreenShot\settings.json`.

**Use a dedicated folder.** Optional cleanup deletes all JPG, JPEG, PNG and BMP files older than the retention period in the output folder and its subfolders, including unrelated images.

## Build

On Windows x64 with the .NET 8 SDK and PowerShell 7, run `pwsh -File ./release.ps1 -Version 1.0.0` from the repository root. The package is written to `artifacts/AutoScreenShot.zip`. Pushing a new version tag such as `v1.0.0` triggers GitHub Actions.

## License

[MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.txt)

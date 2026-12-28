using Microsoft.Win32;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AutoScreenShot;

public partial class MainWindow : MahApps.Metro.Controls.MetroWindow
{
    private readonly string _settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoScreenShot", "settings.json");
    private readonly string _legacySettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoScreenshot", "settings.json");
    private readonly Forms.NotifyIcon _tray;
    private readonly System.Drawing.Icon _appIcon;
    private CancellationTokenSource? _captureCts;
    private AppSettings _settings = new();
    private bool _allowClose;
    private bool _busy;
    private bool _capturePaused;
    private DateTime? _nextCaptureAt;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MainWindow()
    {
        InitializeComponent();
        var iconResource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/AutoScreenShot.ico"))
            ?? throw new FileNotFoundException("应用图标资源不存在。");
        using (iconResource.Stream) _appIcon = new System.Drawing.Icon(iconResource.Stream);
        _tray = new Forms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "AutoScreenShot",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        _tray.ContextMenuStrip.Items.Add("显示窗口", null, (_, _) => ShowFromTray());
        _tray.ContextMenuStrip.Items.Add("立即截图", null, async (_, _) => await CaptureNowAsync());
        _tray.ContextMenuStrip.Items.Add("退出", null, (_, _) => ExitApplication());
        _tray.DoubleClick += (_, _) => ShowFromTray();
        RefreshMonitors();
        LoadSettings();
        _statusTimer.Tick += (_, _) => UpdateCaptureStatus();
        _statusTimer.Start();
        Closing += MainWindow_Closing;
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
        Loaded += async (_, _) =>
        {
            if (_settings.MinimizeOnLaunch) Hide();
            if (_settings.StartOnLaunch) await StartCaptureAsync();
        };
    }

    private void RefreshMonitors()
    {
        var choices = Forms.Screen.AllScreens.Select((s, i) => new MonitorChoice(
            $"显示器 {i + 1} ({s.Bounds.Width} × {s.Bounds.Height}){(s.Primary ? " - 主显示器" : "")}", s.DeviceName, s.Primary)).ToList();
        MonitorBox.ItemsSource = choices;
        MonitorBox.SelectedItem = choices.FirstOrDefault(m => m.DeviceName == _settings.MonitorDeviceName) ?? choices.FirstOrDefault(m => m.Primary) ?? choices.FirstOrDefault();
    }

    private void LoadSettings()
    {
        try
        {
            var source = File.Exists(_settingsFile) ? _settingsFile : _legacySettingsFile;
            if (File.Exists(source))
            {
                var json = File.ReadAllText(source);
                _settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                if (_settings.FilenameFormat is "%Y-%M-%D\\%Y-%M-%D-%H-%N-%S" or "%Y-%M-%D %H.%N.%S")
                    _settings.FilenameFormat = "%Y-%M-%D-%H-%N-%S";
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                if (!root.TryGetProperty(nameof(AppSettings.CleanupRetention), out _) &&
                    root.TryGetProperty("CleanupMonths", out var oldMonths) && oldMonths.TryGetInt32(out var months))
                {
                    var days = Math.Clamp(months * 30, 1, 36500);
                    _settings.CleanupRetention = days is 1 or 3 or 7 or 30 ? days.ToString() : "custom";
                    _settings.CleanupCustomDays = days;
                }
            }
        }
        catch { _settings = new AppSettings(); }
        OutputPathBox.Text = _settings.OutputPath;
        FilenameFormatBox.Text = _settings.FilenameFormat;
        HoursBox.Text = (_settings.IntervalSeconds / 3600).ToString();
        MinutesBox.Text = ((_settings.IntervalSeconds % 3600) / 60).ToString();
        SecondsBox.Text = (_settings.IntervalSeconds % 60).ToString();
        AlignToClockBox.IsChecked = _settings.AlignToClock;
        ImageFormatBox.SelectedIndex = _settings.ImageFormat.ToUpperInvariant() switch { "PNG" => 1, "BMP" => 2, _ => 0 };
        Png256ColorBox.IsChecked = _settings.Png256Color;
        UpdatePngOptionAvailability();
        QualityBox.Text = _settings.Quality.ToString();
        GrayscaleBox.IsChecked = _settings.Grayscale;
        PauseOnLockBox.IsChecked = _settings.PauseOnLock;
        StartOnLaunchBox.IsChecked = _settings.StartOnLaunch;
        MinimizeOnLaunchBox.IsChecked = _settings.MinimizeOnLaunch;
        StartupBox.IsChecked = _settings.StartWithWindows;
        try { SetStartup(_settings.StartWithWindows); }
        catch (Exception ex) { StatusText.Text = $"无法设置开机启动：{ex.Message}"; }
        if (MonitorBox.ItemsSource is IEnumerable<MonitorChoice> monitors)
            MonitorBox.SelectedItem = monitors.FirstOrDefault(m => m.DeviceName == _settings.MonitorDeviceName) ?? monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
        CleanupBox.IsChecked = _settings.Cleanup;
        CleanupRetentionBox.SelectedValue = _settings.CleanupRetention;
        CleanupCustomDaysBox.Text = _settings.CleanupCustomDays.ToString();
        UpdateCleanupControls();
        SoundBox.IsChecked = _settings.PlaySound;
        UpdateFilenamePreview();
    }

    private void FilenameFormatBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateFilenamePreview();

    private void UpdateFilenamePreview()
    {
        if (FilenamePreviewText == null || FilenameFormatBox == null) return;
        var format = string.IsNullOrWhiteSpace(FilenameFormatBox.Text) ? "%Y-%M-%D-%H-%N-%S" : FilenameFormatBox.Text;
        FilenamePreviewText.Text = ExpandFilename(format, DateTime.Now);
    }

    private AppSettings ReadSettings()
    {
        var hours = int.TryParse(HoursBox.Text, out var h) ? Math.Clamp(h, 0, 999) : 0;
        var minutes = int.TryParse(MinutesBox.Text, out var m) ? Math.Clamp(m, 0, 59) : 0;
        var seconds = int.TryParse(SecondsBox.Text, out var s) ? Math.Clamp(s, 0, 59) : 0;
        var format = (ImageFormatBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "JPG";
        return new AppSettings
        {
            OutputPath = OutputPathBox.Text.Trim(), FilenameFormat = string.IsNullOrWhiteSpace(FilenameFormatBox.Text) ? "%Y-%M-%D-%H-%N-%S" : FilenameFormatBox.Text,
            IntervalSeconds = Math.Max(1, hours * 3600 + minutes * 60 + seconds), AlignToClock = AlignToClockBox.IsChecked == true, ImageFormat = format,
            Quality = int.TryParse(QualityBox.Text, out var q) ? Math.Clamp(q, 1, 100) : 90,
            Grayscale = GrayscaleBox.IsChecked == true, Png256Color = Png256ColorBox.IsChecked == true, PauseOnLock = PauseOnLockBox.IsChecked == true,
            StartOnLaunch = StartOnLaunchBox.IsChecked == true, MinimizeOnLaunch = MinimizeOnLaunchBox.IsChecked == true,
            StartWithWindows = StartupBox.IsChecked == true, MonitorDeviceName = (MonitorBox.SelectedItem as MonitorChoice)?.DeviceName ?? "",
            Cleanup = CleanupBox.IsChecked == true,
            CleanupRetention = CleanupRetentionBox.SelectedValue?.ToString() ?? "30",
            CleanupCustomDays = int.TryParse(CleanupCustomDaysBox.Text, out var customDays) ? Math.Clamp(customDays, 1, 36500) : 30,
            PlaySound = SoundBox.IsChecked == true
        };
    }

    private void SaveSettings()
    {
        _settings = ReadSettings();
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsFile)!);
        File.WriteAllText(_settingsFile, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
        SetStartup(_settings.StartWithWindows);
    }

    private async Task StartCaptureAsync()
    {
        if (_captureCts != null) return;
        try
        {
            SaveSettings();
            if (string.IsNullOrWhiteSpace(_settings.OutputPath)) throw new InvalidOperationException("请先设置输出路径。");
            Directory.CreateDirectory(_settings.OutputPath);
            _captureCts = new CancellationTokenSource();
            StartStopButton.IsChecked = true;
            _capturePaused = false;
            _nextCaptureAt = _settings.AlignToClock
                ? GetNextCaptureTime(DateTime.Now, _settings.IntervalSeconds)
                : DateTime.Now.AddSeconds(_settings.IntervalSeconds);
            UpdateCaptureStatus();
            _ = Task.Run(() => CaptureLoopAsync(_captureCts.Token));
            await Task.CompletedTask;
        }
        catch (Exception ex) { _captureCts?.Dispose(); _captureCts = null; StartStopButton.IsChecked = false; ShowError(ex.Message); }
    }

    private async Task CaptureLoopAsync(CancellationToken token)
    {
        var firstCapture = true;
        while (!token.IsCancellationRequested)
        {
            if (!firstCapture && _nextCaptureAt is DateTime next)
            {
                var delay = next - DateTime.Now;
                if (delay > TimeSpan.Zero)
                {
                    try { await Task.Delay(delay, token); }
                    catch (OperationCanceledException) { break; }
                }
            }
            try
            {
                await CaptureCoreAsync(token);
                if (_settings.Cleanup) CleanupOldScreenshots();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Dispatcher.Invoke(() => StatusText.Text = $"截图失败：{ex.Message}"); }
            firstCapture = false;
            _nextCaptureAt = _settings.AlignToClock
                ? GetNextCaptureTime(DateTime.Now, _settings.IntervalSeconds)
                : DateTime.Now.AddSeconds(_settings.IntervalSeconds);
            Dispatcher.Invoke(UpdateCaptureStatus);
        }
    }

    private static DateTime GetNextCaptureTime(DateTime now, int intervalSeconds)
    {
        var interval = Math.Max(1, intervalSeconds);
        var secondsToday = (now - now.Date).TotalSeconds;
        var nextSeconds = (Math.Floor(secondsToday / interval) + 1) * interval;
        return now.Date.AddDays(Math.Floor(nextSeconds / 86400)).AddSeconds(nextSeconds % 86400);
    }

    private void UpdateCaptureStatus()
    {
        if (_captureCts == null || _nextCaptureAt == null) return;
        var remaining = _nextCaptureAt.Value - DateTime.Now;
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        var countdown = $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        StatusText.Text = _capturePaused
            ? $"已暂停（锁屏或无操作）；恢复后下次截图倒计时：{countdown}"
            : $"自动截图运行中；下次截图倒计时：{countdown}";
    }

    private async Task CaptureNowAsync()
    {
        if (_busy) return;
        try
        {
            SaveSettings();
            Directory.CreateDirectory(_settings.OutputPath);
            await CaptureCoreAsync(CancellationToken.None);
            if (_settings.Cleanup) CleanupOldScreenshots();
        }
        catch (Exception ex) { ShowError($"截图失败：{ex.Message}"); }
    }

    private async Task CaptureCoreAsync(CancellationToken token)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (_settings.PauseOnLock && (IsWorkstationLocked() || IsUserAway()))
            {
                _capturePaused = true;
                return;
            }
            _capturePaused = false;
            var screen = Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == _settings.MonitorDeviceName)
                         ?? Forms.Screen.AllScreens.FirstOrDefault(s => s.Primary)
                         ?? throw new InvalidOperationException("没有可用的显示器。");
            var bounds = screen.Bounds;
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            token.ThrowIfCancellationRequested();
            if (_settings.Grayscale) ApplyGrayscale(bitmap);
            var path = GetScreenshotPath(_settings, DateTime.Now, out var extension);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            try
            {
                if (extension == ".jpg")
                {
                    var encoder = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
                    using var parameters = new EncoderParameters(1);
                    parameters.Param[0] = new EncoderParameter(Encoder.Quality, _settings.Quality);
                    bitmap.Save(temp, encoder, parameters);
                }
                else if (extension == ".png" && _settings.Png256Color) SaveIndexedPng(bitmap, temp);
                else bitmap.Save(temp, extension == ".png" ? ImageFormat.Png : ImageFormat.Bmp);
                if (File.Exists(path)) path = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "_" + DateTime.Now.ToString("fff") + extension);
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            if (_settings.PlaySound) System.Media.SystemSounds.Asterisk.Play();
            Dispatcher.Invoke(() => StatusText.Text = $"已保存：{Path.GetFileName(path)}");
            await Task.CompletedTask;
        }
        finally { _busy = false; }
    }

    private static string GetScreenshotPath(AppSettings settings, DateTime now, out string extension)
    {
        extension = settings.ImageFormat.ToUpperInvariant() switch { "PNG" => ".png", "BMP" => ".bmp", _ => ".jpg" };
        var root = Path.GetFullPath(settings.OutputPath);
        if (!Path.EndsInDirectorySeparator(root)) root += Path.DirectorySeparatorChar;
        var relative = ExpandFilename(settings.FilenameFormat, now);
        var path = Path.GetFullPath(Path.Combine(root, relative + extension));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("文件名格式不能包含输出目录之外的路径。");
        return path;
    }

    private static string ExpandFilename(string template, DateTime now)
    {
        var values = new Dictionary<char, string> { ['Y'] = now.ToString("yyyy"), ['M'] = now.ToString("MM"), ['D'] = now.ToString("dd"), ['H'] = now.ToString("HH"), ['N'] = now.ToString("mm"), ['S'] = now.ToString("ss") };
        var result = new System.Text.StringBuilder();
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] == '%' && i + 1 < template.Length && values.TryGetValue(template[i + 1], out var value)) { result.Append(value); i++; }
            else result.Append(template[i]);
        }
        var segments = result.ToString().Replace('/', Path.DirectorySeparatorChar).Split(Path.DirectorySeparatorChar);
        for (var i = 0; i < segments.Length; i++)
            foreach (var c in Path.GetInvalidFileNameChars().Where(c => c != Path.DirectorySeparatorChar && c != Path.AltDirectorySeparatorChar))
                segments[i] = segments[i].Replace(c, '_');
        return string.Join(Path.DirectorySeparatorChar, segments).TrimEnd(Path.DirectorySeparatorChar);
    }

    private static void ApplyGrayscale(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[Math.Abs(data.Stride)];
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var i = x * 3; var gray = (byte)((row[i] * 29 + row[i + 1] * 150 + row[i + 2] * 77) >> 8);
                    row[i] = row[i + 1] = row[i + 2] = gray;
                }
                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
            }
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static void SaveIndexedPng(Bitmap bitmap, string path)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        BitmapSource source;
        try
        {
            var stride = Math.Abs(data.Stride);
            var pixels = new byte[stride * bitmap.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgr24, null, pixels, stride);
        }
        finally { bitmap.UnlockBits(data); }

        var palette = new BitmapPalette(source, 256);
        var indexed = new FormatConvertedBitmap(source, PixelFormats.Indexed8, palette, 0);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(indexed));
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(output);
    }

    private void ImageFormatBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdatePngOptionAvailability();
    private void UpdatePngOptionAvailability()
    {
        if (Png256ColorBox != null)
            Png256ColorBox.IsEnabled = (ImageFormatBox.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Equals("PNG", StringComparison.OrdinalIgnoreCase) == true;
    }

    private int GetCleanupDays() => _settings.CleanupRetention == "custom"
        ? Math.Clamp(_settings.CleanupCustomDays, 1, 36500)
        : int.TryParse(_settings.CleanupRetention, out var days) ? Math.Clamp(days, 1, 36500) : 30;

    private void CleanupBox_Changed(object sender, RoutedEventArgs e) => UpdateCleanupControls();
    private void CleanupRetentionBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateCleanupControls();
    private void UpdateCleanupControls()
    {
        if (CleanupRetentionBox == null || CleanupCustomDaysBox == null || CleanupCustomDaysUnit == null || CleanupBox == null) return;
        var enabled = CleanupBox.IsChecked == true;
        var custom = CleanupRetentionBox.SelectedValue?.ToString() == "custom";
        CleanupRetentionBox.IsEnabled = enabled;
        CleanupCustomDaysBox.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        CleanupCustomDaysUnit.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        CleanupCustomDaysBox.IsEnabled = enabled && custom;
    }

    private void CleanupOldScreenshots()
    {
        var cutoff = DateTime.Now.AddDays(-GetCleanupDays());
        foreach (var file in Directory.EnumerateFiles(_settings.OutputPath, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png" or ".bmp" && File.GetLastWriteTime(file) < cutoff)
                try { File.Delete(file); } catch { }
        }
    }

    private static bool IsWorkstationLocked()
    {
        var desktop = OpenInputDesktop(0, false, 0x0100);
        if (desktop == IntPtr.Zero) return true;
        CloseDesktop(desktop); return false;
    }
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { public uint Size; public uint Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
    private static bool IsUserAway()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return !GetLastInputInfo(ref info) || unchecked(GetTickCount() - info.Time) >= 5 * 60 * 1000;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseDesktop(IntPtr desktop);

    private void CleanupOldScreenshotsSafe() { try { CleanupOldScreenshots(); } catch { } }
    private void SetStartup(bool enabled)
    {
        const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, true) ?? Registry.CurrentUser.CreateSubKey(keyPath);
        var startupLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "AutoScreenShot.lnk");
        if (!enabled)
        {
            if (File.Exists(startupLink)) File.Delete(startupLink);
            key.DeleteValue("AutoScreenShot", false);
            key.DeleteValue("AutoScreenshot", false);
            return;
        }

        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("无法确定程序路径。");
        var arguments = "";
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            arguments = $"\"{System.Reflection.Assembly.GetEntryAssembly()!.Location}\"";
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("无法创建 Windows 启动快捷方式。");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(startupLink);
        shortcut.TargetPath = executable;
        shortcut.Arguments = arguments;
        shortcut.WorkingDirectory = Path.GetDirectoryName(System.Reflection.Assembly.GetEntryAssembly()!.Location)!;
        shortcut.Description = "AutoScreenShot 开机启动";
        shortcut.Save();
        key.DeleteValue("AutoScreenshot", false);
        key.DeleteValue("AutoScreenShot", false);
    }

    private void ShowFromTray() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void ExitApplication() { _allowClose = true; _captureCts?.Cancel(); _tray.Visible = false; _tray.Dispose(); Close(); }
    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose && (_captureCts != null || _busy))
        {
            e.Cancel = true;
            Hide();
            _tray.ShowBalloonTip(3000, "AutoScreenShot", "当前有任务正在执行，窗口已最小化到系统托盘。", Forms.ToolTipIcon.Info);
            return;
        }

        _captureCts?.Cancel();
        _tray.Visible = false;
        _tray.Dispose();
    }
    private void ShowError(string message) { StatusText.Text = message; System.Windows.MessageBox.Show(this, message, "AutoScreenShot", MessageBoxButton.OK, MessageBoxImage.Warning); }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SaveSettings();
            StatusText.Inlines.Clear();
            StatusText.Inlines.Add(new Run("设置已保存，位置："));
            var pathLink = new Hyperlink(new Run(_settingsFile)) { Foreground = System.Windows.Media.Brushes.LightSkyBlue };
            pathLink.Click += StatusPathHyperlink_Click;
            StatusText.Inlines.Add(pathLink);
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }
    private void StatusPathHyperlink_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_settingsFile}\"") { UseShellExecute = true }); }
        catch (Exception ex) { ShowError($"无法打开配置文件位置：{ex.Message}"); }
    }
    private async void StartStop_Click(object sender, RoutedEventArgs e)
    {
        if (StartStopButton.IsChecked == true) await StartCaptureAsync();
        else StopCapture();
    }
    private void StopCapture()
    {
        _captureCts?.Cancel();
        _captureCts?.Dispose();
        _captureCts = null;
        _capturePaused = false;
        _nextCaptureAt = null;
        StartStopButton.IsChecked = false;
        StatusText.Text = "自动截图已停止";
    }
    private async void CaptureNow_Click(object sender, RoutedEventArgs e) => await CaptureNowAsync();
    private void Browse_Click(object sender, RoutedEventArgs e) { using var dialog = new Forms.FolderBrowserDialog { SelectedPath = OutputPathBox.Text, Description = "选择截图保存目录" }; if (dialog.ShowDialog() == Forms.DialogResult.OK) OutputPathBox.Text = dialog.SelectedPath; }
    private static string ResolveOutputFolder(string settingsFile, AppSettings fallback, DateTime now)
    {
        var settings = File.Exists(settingsFile)
            ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(settingsFile)) ?? fallback
            : fallback;
        var folder = Path.GetDirectoryName(GetScreenshotPath(settings, now, out _))!;
        return Directory.Exists(folder) ? folder : Path.GetFullPath(settings.OutputPath);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = ResolveOutputFolder(_settingsFile, _settings, DateTime.Now);
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }
}

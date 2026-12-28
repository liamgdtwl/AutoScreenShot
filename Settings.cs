using System.IO;

namespace AutoScreenShot;

public sealed class AppSettings
{
    public string OutputPath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "AutoScreenShot");
    public string FilenameFormat { get; set; } = "%Y-%M-%D-%H-%N-%S";
    public int IntervalSeconds { get; set; } = 300;
    public bool AlignToClock { get; set; } = true;
    public string ImageFormat { get; set; } = "JPG";
    public int Quality { get; set; } = 90;
    public bool Grayscale { get; set; }
    public bool Png256Color { get; set; }
    public bool PauseOnLock { get; set; }
    public bool StartOnLaunch { get; set; }
    public bool MinimizeOnLaunch { get; set; }
    public bool StartWithWindows { get; set; }
    public string MonitorDeviceName { get; set; } = "";
    public bool Cleanup { get; set; }
    public string CleanupRetention { get; set; } = "30";
    public int CleanupCustomDays { get; set; } = 30;
    public bool PlaySound { get; set; }
    public bool MinimizeOnClose { get; set; } = true;
}

public sealed record MonitorChoice(string Name, string DeviceName, bool Primary)
{
    public override string ToString() => Name;
}

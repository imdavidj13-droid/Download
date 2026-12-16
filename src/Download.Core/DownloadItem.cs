namespace Download.Core;
public sealed record MediaSelection(int Index,int Height,long Rate,bool AudioOnly);
public enum DownloadPriority { Low, Normal, High }
public enum TransferState { Downloading, Paused, Completed, Queued, Stopped, Failed }
public sealed record DownloadItem(string Name, string Category, string Size, int Progress, string Speed, string Remaining, TransferState State, string Source)
{
    public string QueueName {get;init;}="Default";
    public int? LimitKiB {get;init;}
    public DateTimeOffset? CompletedAt {get;init;}
    public MediaSelection? Media {get;init;}
    public Guid Id {get;init;} = Guid.NewGuid();
    public DownloadPriority Priority {get;init;} = DownloadPriority.Normal;
    public DateTimeOffset AddedAt {get;init;} = DateTimeOffset.UtcNow;
    public DateTimeOffset? NotBefore {get;init;}
    public bool StartRequested {get;init;}
    public long Bytes {get;init;}
    public string? Destination {get;init;}
    public string? Error {get;init;}
}
public static class SampleDownloads
{
    public static IReadOnlyList<DownloadItem> Create() =>
    [
        new("Twitter_Video_1080p.mp4", "Videos", "51.9 MB", 68, "4.2 MB/s", "6 s", TransferState.Downloading, "https://example.com/video.mp4"),
        new("Windows_11.iso", "Software", "5.73 GB", 24, "12.1 MB/s", "6 m 9 s", TransferState.Downloading, "https://example.com/windows.iso"),
        new("Design_Assets.zip", "Archives", "357 MB", 52, "—", "—", TransferState.Paused, "https://example.com/assets.zip"),
        new("Meeting_Recording.mp4", "Videos", "842 MB", 100, "—", "—", TransferState.Completed, ""),
        new("Invoice_December.pdf", "Documents", "245 KB", 100, "—", "—", TransferState.Completed, ""),
        new("Winter_Landscape.jpg", "Images", "1.26 MB", 100, "—", "—", TransferState.Completed, ""),
        new("Game_Setup.exe", "Software", "3.00 GB", 100, "—", "—", TransferState.Completed, ""),
        new("Time_Lapse.mp4", "Videos", "7.01 MB", 100, "—", "—", TransferState.Completed, ""),
        new("Album.flac", "Music", "82 MB", 100, "—", "—", TransferState.Completed, "")
    ];
}

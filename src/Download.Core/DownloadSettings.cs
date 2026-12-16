using System.Text.Json;
namespace Download.Core;
public sealed record DownloadSettings
{
    public int SchemaVersion {get;init;} = 1;
    public string Destination {get;init;} = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
    public string CategoryRules {get;init;}="";
    public Dictionary<string,string> CategoryDestinations {get;init;}=new();
    public bool SkipBrowserConfirmation {get;init;}
    public string QueueRules {get;init;}="";
    public int RetentionDays {get;init;}
    public bool Sound {get;init;}=true;
    public bool SkipDuplicates {get;init;}
    public bool AutoRecover {get;init;}=true;
    public int GlobalKiB {get;init;}
    public Dictionary<string,int> SiteLimits {get;init;}=new();
    public string ProxyUrl {get;init;}="";
    public bool AudioDefault {get;init;}
    public bool CopyAudio {get;init;}=true;
    public string FfmpegPath {get;init;} = "";
    public int PreferredHeight {get;init;} = 0;
    public bool BrowserIntegration {get;init;} = true;
    public bool StartWithWindows {get;init;} = false;
    public bool StartMinimized {get;init;} = true;
    public bool CloseToTray {get;init;} = true;
    public bool NotifyCompleted {get;init;} = true;
    public bool NotifyErrors {get;init;} = true;
    public bool ShowProgressOnStart {get;init;} = false;
    public bool StartImmediately {get;init;} = true;
    public int MaxActive {get;init;} = 3;
    public int ConnectionsPerFile {get;init;} = 8;
    public int IdleTimeoutSeconds {get;init;} = 45;
    public int RetryCount {get;init;} = 2;
    public int SpeedLimitKiB {get;init;} = 0;
    public bool ResumePartial {get;init;} = true;
    public bool UseSystemProxy {get;init;} = true;
    public bool RouteCategories {get;init;} = false;
    public bool ShowSidebar {get;init;} = true;
    public bool ShowInspector {get;init;} = true;
    public bool Cards {get;init;} = false;
    public string FolderForCategory(string category)
    {
        var remembered=CategoryDestinations.FirstOrDefault(pair=>pair.Key.Equals(category,StringComparison.OrdinalIgnoreCase)).Value;
        var rule=DownloadRules.Categories(CategoryRules).FirstOrDefault(r=>r.Name.Equals(category,StringComparison.OrdinalIgnoreCase));
        return remembered??rule?.Folder??(RouteCategories?Path.Combine(Destination,category):Destination);
    }
    public DownloadSettings RememberCategory(string category,string folder)
    {
        var destinations=new Dictionary<string,string>(CategoryDestinations,StringComparer.OrdinalIgnoreCase){[category]=Path.GetFullPath(folder)};
        if(!Path.IsPathFullyQualified(folder))throw new FormatException("Choose an absolute destination folder.");
        return (this with{CategoryDestinations=destinations}).Validate();
    }
    public DownloadSettings Validate()
    {
        if(CategoryRules==null||QueueRules==null||RetentionDays is <0 or >3650)throw new FormatException("Invalid rules or retention period.");
        DownloadRules.Categories(CategoryRules);
        if(CategoryDestinations==null||CategoryDestinations.Count>128||
           CategoryDestinations.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=CategoryDestinations.Count||
           CategoryDestinations.Any(pair=>!System.Text.RegularExpressions.Regex.IsMatch(pair.Key,@"^[\p{L}\p{N}][\p{L}\p{N} _-]{0,39}$")||
               string.IsNullOrWhiteSpace(pair.Value)||!Path.IsPathFullyQualified(pair.Value)))
            throw new FormatException("Invalid remembered category destination.");
        DownloadRules.Queues(QueueRules);
        if(GlobalKiB is <0 or >1000000 || SiteLimits==null || SiteLimits.Any(p=>Uri.CheckHostName(p.Key)==UriHostNameType.Unknown||p.Value is <1 or >32))
            throw new FormatException("Invalid bandwidth or website connection limit.");
        if(ProxyUrl!=""&&(!Uri.TryCreate(ProxyUrl,UriKind.Absolute,out var proxy)||proxy.Scheme is not ("http" or "https" or "socks5")||proxy.UserInfo!=""||proxy.PathAndQuery!="/"||proxy.Fragment!=""))
            throw new FormatException("Enter a proxy address without credentials or path.");
        if(PreferredHeight is <0 or >8640 || FfmpegPath is null ||
           (FfmpegPath.Length>0 && (!Path.IsPathFullyQualified(FfmpegPath) || FfmpegPath.StartsWith(@"\\") ||
            !Path.GetFileName(FfmpegPath).Equals("ffmpeg.exe",StringComparison.OrdinalIgnoreCase))))
            throw new FormatException("Choose a local absolute path to ffmpeg.exe or leave it blank.");
        if(SchemaVersion!=1 || string.IsNullOrWhiteSpace(Destination) || !Path.IsPathFullyQualified(Destination) ||
           MaxActive is <1 or >16 || ConnectionsPerFile is <1 or >32 || IdleTimeoutSeconds is <5 or >600 || RetryCount is <0 or >10 || SpeedLimitKiB is <0 or >1000000)
            throw new FormatException("Invalid settings. Use an absolute folder path and values within the displayed ranges.");
        return this;
    }
}
public sealed class SettingsStore
{
    public string Location {get;}
    public DownloadSettings Current {get;private set;}
    public string? LoadWarning {get;private set;}
    public SettingsStore(string folder)
    {
        Location=Path.Combine(folder,"settings.json");
        try { Current=File.Exists(Location)?Parse(File.ReadAllText(Location)):new DownloadSettings(); }
        catch(Exception) { Current=new(); LoadWarning="Saved settings could not be read; defaults are active."; }
    }
    public static DownloadSettings Parse(string json)
    {
        if(json.Length>65536)throw new FormatException("Settings file too large.");
        return (JsonSerializer.Deserialize<DownloadSettings>(json,new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})??throw new FormatException("Invalid settings.")).Validate();
    }
    public static string Serialize(DownloadSettings value)=>JsonSerializer.Serialize(value.Validate(),new JsonSerializerOptions{WriteIndented=true});
    public void Save(DownloadSettings value)
    {
        var json=Serialize(value);
        if(json.Length>65536)throw new FormatException("Settings file too large.");
        Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
        File.WriteAllText(Location+".tmp",json);
        File.Move(Location+".tmp",Location,true);
        Current=value; LoadWarning=null;
    }
}

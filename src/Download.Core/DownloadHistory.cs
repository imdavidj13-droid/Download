using System.Text.Json;
namespace Download.Core;
public sealed class DownloadHistory
{
    public string Location {get;}
    public string? Warning {get;private set;}
    public DownloadHistory(string folder)=>Location=Path.Combine(folder,"history-v1.json");
    sealed record HistoryDocument(int Version,List<DownloadItem> Items);
    public List<DownloadItem> Load()
    {
        try
        {
            if(!File.Exists(Location))return new();
            var document=JsonSerializer.Deserialize<HistoryDocument>(File.ReadAllText(Location));
            if(document is null||document.Version!=1||document.Items is null)throw new FormatException("Unsupported download history.");
            if(document.Items.Any(i=>i is null||i.Id==Guid.Empty||string.IsNullOrEmpty(i.Name)||!Enum.IsDefined(i.State)||i.Progress is <0 or >100||i.Bytes<0)||
               document.Items.Select(i=>i.Id).Distinct().Count()!=document.Items.Count)throw new FormatException("Invalid download history.");
            return document.Items;
        }
        catch(Exception)
        {
            Warning="Download history could not be read. The original has been retained.";
            // Do not overwrite damaged history automatically.
            return new();
        }
    }
    public void Save(IEnumerable<DownloadItem> items)
    {
        if(Warning is not null)throw new IOException(Warning);
        Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
        var json=JsonSerializer.Serialize(new HistoryDocument(1,items.ToList()),new JsonSerializerOptions{WriteIndented=true});
        using(var stream=new FileStream(Location+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
        {
            var bytes=System.Text.Encoding.UTF8.GetBytes(json);
            stream.Write(bytes);stream.Flush(true);
        }
        File.Move(Location+".tmp",Location,true);
    }
}

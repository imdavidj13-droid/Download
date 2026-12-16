using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace Download.Core;
public sealed class DownloadHistory
{
    public string Location {get;}
    public string LegacyLocation {get;}
    public string? Warning {get;private set;}
    bool initialized;
    public DownloadHistory(string folder)
    {
        Location=Path.Combine(folder,"history.db");
        LegacyLocation=Path.Combine(folder,"history-v1.json");
    }
    sealed record HistoryDocument(int Version,List<DownloadItem> Items);
    static void Validate(List<DownloadItem> items)
    {
        if(items.Any(i=>i is null||i.Id==Guid.Empty||string.IsNullOrEmpty(i.Name)||!Enum.IsDefined(i.State)||i.Progress is <0 or >100||i.Bytes<0)||
           items.Select(i=>i.Id).Distinct().Count()!=items.Count)throw new FormatException("Invalid download history.");
    }
    SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
        var connection=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Location,Pooling=false,DefaultTimeout=5}.ToString());
        connection.Open();
        using var secure=connection.CreateCommand();
        secure.CommandText="PRAGMA secure_delete=ON";
        secure.ExecuteNonQuery();
        return connection;
    }
    static void Execute(SqliteConnection c,SqliteTransaction t,string sql)
    {
        using var cmd=c.CreateCommand();cmd.Transaction=t;cmd.CommandText=sql;cmd.ExecuteNonQuery();
    }
    void Initialize(SqliteConnection c)
    {
        if(initialized)return;
        using var t=c.BeginTransaction();
        using var version=c.CreateCommand();version.Transaction=t;version.CommandText="PRAGMA user_version";
        var v=Convert.ToInt32(version.ExecuteScalar());
        if(v==0)
        {
            Execute(c,t,"CREATE TABLE IF NOT EXISTS downloads (id TEXT PRIMARY KEY NOT NULL, position INTEGER NOT NULL, payload TEXT NOT NULL)");
            if(File.Exists(LegacyLocation))
            {
                var old=JsonSerializer.Deserialize<HistoryDocument>(LocalSecrets.Open(File.ReadAllText(LegacyLocation)));
                if(old is null||old.Version!=1||old.Items is null)throw new FormatException("Unsupported legacy history.");
                Validate(old.Items);
                Write(c,t,old.Items);
            }
            Execute(c,t,"PRAGMA user_version=1");
        }
        else if(v!=1)throw new FormatException("Unsupported database version.");
        t.Commit();
        if(OperatingSystem.IsWindows()&&File.Exists(LegacyLocation))
        {
            var raw=File.ReadAllText(LegacyLocation);
            if(!raw.StartsWith("dpapi:"))
            {
                File.WriteAllText(LegacyLocation+".tmp",LocalSecrets.Seal(raw));
                File.Move(LegacyLocation+".tmp",LegacyLocation,true);
            }
        }
        initialized=true;
    }
    static void Write(SqliteConnection c,SqliteTransaction t,List<DownloadItem> items)
    {
        Execute(c,t,"DELETE FROM downloads");
        using var cmd=c.CreateCommand();cmd.Transaction=t;
        cmd.CommandText="INSERT INTO downloads (id,position,payload) VALUES ($id,$position,$payload)";
        var id=cmd.Parameters.Add("$id",SqliteType.Text);
        var position=cmd.Parameters.Add("$position",SqliteType.Integer);
        var payload=cmd.Parameters.Add("$payload",SqliteType.Text);
        for(int i=0;i<items.Count;i++)
        {
            id.Value=items[i].Id.ToString("D");position.Value=i;payload.Value=LocalSecrets.Seal(JsonSerializer.Serialize(items[i]));
            cmd.ExecuteNonQuery();
        }
    }
    public List<DownloadItem> Load()
    {
        try
        {
            using var c=Open();Initialize(c);
            using var cmd=c.CreateCommand();cmd.CommandText="SELECT id,payload FROM downloads ORDER BY position";
            using var reader=cmd.ExecuteReader();
            bool migrate=false;
            var list=new List<DownloadItem>();
            while(reader.Read())
            {
                migrate|=OperatingSystem.IsWindows()&&!reader.GetString(1).StartsWith("dpapi:");
                var item=JsonSerializer.Deserialize<DownloadItem>(LocalSecrets.Open(reader.GetString(1)))??throw new FormatException("Empty record.");
                if(item.Id.ToString("D")!=reader.GetString(0))throw new FormatException("Record identity mismatch.");
                list.Add(item);
            }
            Validate(list);
            reader.Close();
            if(migrate)
            {
                using var transaction=c.BeginTransaction();
                Write(c,transaction,list);transaction.Commit();
            }
            return list;
        }
        catch(Exception)
        {
            Warning="Download history could not be read. Database and legacy records have been retained.";
            return new();
        }
    }
    public void Save(IEnumerable<DownloadItem> items)
    {
        if(Warning is not null)throw new IOException(Warning);
        var snapshot=items.ToList();Validate(snapshot);
        using var c=Open();Initialize(c);
        using var t=c.BeginTransaction();
        Write(c,t,snapshot);t.Commit();
    }
}

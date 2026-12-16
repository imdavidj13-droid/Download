using System.Globalization;
using System.Text.RegularExpressions;
namespace Download.Core;

public sealed record CategoryRule(string Name,string[] Types,string Folder);
public sealed record QueueWindow(string Name,TimeOnly Start,TimeOnly End,int Slots)
{
    public bool Includes(TimeOnly now)=>Start==End||now.IsBetween(Start,End);
}

public static class DownloadRules
{
    static IEnumerable<string[]> Lines(string input,int count)
    {
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var row in input.Split(['\n','\r'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            var fields=row.Split('|',StringSplitOptions.TrimEntries);
            if(fields.Length!=count||!Regex.IsMatch(fields[0],@"^[\p{L}\p{N}][\p{L}\p{N} _-]{0,39}$")||!names.Add(fields[0]))
                throw new FormatException("Check the rule name and number of fields: "+fields[0]);
            yield return fields;
        }
    }
    public static CategoryRule[] Categories(string input)
    {
        var used=new HashSet<string>();
        return Lines(input,3).Select(f=>{
            var types=f[1].ToLowerInvariant().Split(',',StringSplitOptions.TrimEntries);
            if(types.Any(t=>!Regex.IsMatch(t,"^[a-z0-9]{1,16}$")||!used.Add(t))||!Path.IsPathFullyQualified(f[2]))
                throw new FormatException("Use unique file extensions and an absolute destination.");
            return new CategoryRule(f[0],types,Path.GetFullPath(f[2]));
        }).ToArray();
    }
    public static QueueWindow[] Queues(string input)
    {
        TimeOnly Parse(string v)=>TimeOnly.ParseExact(v,"HH:mm",CultureInfo.InvariantCulture);
        return Lines(input,4).Select(f=>{
            if(!int.TryParse(f[3],out var slots)||slots is <1 or >16||f[0].Equals("Default",StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Choose a unique queue name and 1–16 slots.");
            return new QueueWindow(f[0],Parse(f[1]),Parse(f[2]),slots);
        }).ToArray();
    }
}

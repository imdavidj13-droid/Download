using Download.Core;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using System.Text.Json;

namespace Download.Desktop;
public sealed class ThemeManager
{
    readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Download");
    public ThemeDefinition Current { get; private set; }
    public bool SystemMode=>File.Exists(Path.Combine(data,"system.theme"));
    public string Json=>File.Exists(Path.Combine(data,"theme.json"))?File.ReadAllText(Path.Combine(data,"theme.json")):BuiltInText(Current.Base);
    string Shelf=>Path.Combine(data,"themes");
    public string[] Saved()=>Directory.Exists(Shelf)?Directory.GetFiles(Shelf,"theme-*.json"):[];
    public static string SystemBase()=>Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is int value&&value==0?"dark":"light";
    public void FollowSystem()
    {
        Apply(BuiltInText(SystemBase()));
        File.WriteAllText(Path.Combine(data,"system.theme"),"1");
    }
    public void Import(string text)
    {
        var item=Parse(text);
        Directory.CreateDirectory(Shelf);
        File.WriteAllText(Path.Combine(Shelf,"theme-"+item.Id+".json"),text);
        Apply(text);
    }
    public ThemeManager()
    {
        Current = BuiltIn("dark");
        try
        {
            if(SystemMode){FollowSystem();return;}
            var saved = Path.Combine(data,"theme.json");
            if(File.Exists(saved)) Current = Parse(File.ReadAllText(saved));
        }
        catch { Current = BuiltIn("dark"); }
    }
    string BuiltInText(string basis) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"themes","builtin",basis+".json"));
    ThemeDefinition BuiltIn(string basis) => ThemeDefinition.Read(BuiltInText(basis));
    public ThemeDefinition Parse(string text)
    {
        if(text.Length > 65536) throw new FormatException("Theme too large.");
        using var doc = JsonDocument.Parse(text);
        var basis = doc.RootElement.GetProperty("base").GetString();
        if(basis is not ("dark" or "light")) throw new FormatException("Invalid base.");
        return ThemeDefinition.Read(text,BuiltIn(basis));
    }
    public void Select(string basis)
    {
        if(basis is not ("dark" or "light")) throw new ArgumentException("Invalid base.");
        Apply(BuiltInText(basis));
    }
    public void Apply(string text)
    {
        var next = Parse(text);
        Directory.CreateDirectory(data);
        var target = Path.Combine(data,"theme.json");
        File.WriteAllText(target+".tmp",text);
        File.Move(target+".tmp",target,true);
        File.Delete(Path.Combine(data,"system.theme"));
        Current = next;
    }
    public SolidColorBrush Brush(string token)=>ColorBrush(Current.Palette[token]);
    public static SolidColorBrush ColorBrush(string hex)
    {
        return new SolidColorBrush(Color.FromArgb(255,Convert.ToByte(hex.Substring(1,2),16),Convert.ToByte(hex.Substring(3,2),16),Convert.ToByte(hex.Substring(5,2),16)));
    }
}

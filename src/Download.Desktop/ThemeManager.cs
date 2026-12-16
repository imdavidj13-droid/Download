using Download.Core;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using System.Text.Json;

namespace Download.Desktop;
public sealed class ThemeManager
{
    readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Download");
    public ThemeDefinition Current { get; private set; }
    public ThemeManager()
    {
        Current = BuiltIn("dark");
        try
        {
            var saved = Path.Combine(data,"theme.json");
            if(File.Exists(saved)) Current = Parse(File.ReadAllText(saved));
        }
        catch { Current = BuiltIn("dark"); }
    }
    string BuiltInText(string basis) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"themes","builtin",basis+".json"));
    ThemeDefinition BuiltIn(string basis) => ThemeDefinition.Read(BuiltInText(basis));
    ThemeDefinition Parse(string text)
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
        Current = next;
    }
    public SolidColorBrush Brush(string token)
    {
        var hex = Current.Palette[token];
        return new SolidColorBrush(Color.FromArgb(255,Convert.ToByte(hex.Substring(1,2),16),Convert.ToByte(hex.Substring(3,2),16),Convert.ToByte(hex.Substring(5,2),16)));
    }
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Download.Core;

public sealed record ThemeDefinition(string Id, string Name, string Base, IReadOnlyDictionary<string, string> Palette, string Density, int CornerRadius, int FontSize, bool SidebarVisible, bool InspectorVisible, string DefaultView)
{
    public string Typeface {get;init;}="Segoe UI";
    public int Spacing {get;init;}=8;
    public static ThemeDefinition Read(string json, ThemeDefinition? inherited = null)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 10 });
        var root = doc.RootElement;
        CheckKeys(root, "schemaVersion", "id", "name", "base", "palette", "metrics", "shell");
        if (root.GetProperty("schemaVersion").GetInt32() != 1) throw new FormatException("Unsupported theme version.");
        var id = root.GetProperty("id").GetString() ?? "";
        var name = root.GetProperty("name").GetString() ?? "";
        var basis = root.GetProperty("base").GetString() ?? "";
        if (!Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9.-]{0,63}\z") || name.Length is < 1 or > 80 || basis is not ("dark" or "light"))
            throw new FormatException("Invalid theme identity.");
        if (inherited is not null && inherited.Base != basis) throw new FormatException("Incorrect base theme.");
        string[] tokens = ["window","surface","raised","border","text","mutedText","accent","onAccent","selection","success","warning","error","progressTrack"];
        var palette = inherited?.Palette.ToDictionary(p => p.Key, p => p.Value) ?? new Dictionary<string,string>();
        if (root.TryGetProperty("palette", out var p))
        {
            CheckKeys(p, tokens);
            foreach (var item in p.EnumerateObject())
            {
                var color = item.Value.GetString() ?? "";
                if (!Regex.IsMatch(color, @"\A#[0-9a-fA-F]{6}\z")) throw new FormatException("Invalid colour.");
                palette[item.Name] = color;
            }
        }
        if (tokens.Any(t => !palette.ContainsKey(t))) throw new FormatException("Missing palette tokens.");
        var density = inherited?.Density ?? "compact";
        var radius = inherited?.CornerRadius ?? 6;
        var typeface=inherited?.Typeface??"Segoe UI";
        int spacing=inherited?.Spacing??8;
        var font = inherited?.FontSize ?? 14;
        if (root.TryGetProperty("metrics", out var m))
        {
            CheckKeys(m, "density","cornerRadius","fontSize","fontFamily","spacing");
            if(m.TryGetProperty("fontFamily",out var family))typeface=family.GetString()??"";
            if(m.TryGetProperty("spacing",out var gap))spacing=gap.GetInt32();
            if(spacing is <2 or >20||!Regex.IsMatch(typeface,@"\A[\p{L}\p{N} -]{1,64}\z"))throw new FormatException("Invalid font or spacing.");
            if(m.TryGetProperty("density", out var d)) density = d.GetString() ?? "";
            if(m.TryGetProperty("cornerRadius", out var r)) radius = r.GetInt32();
            if(m.TryGetProperty("fontSize", out var f)) font = f.GetInt32();
        }
        if (density is not ("compact" or "comfortable") || radius is < 0 or > 12 || font is < 12 or > 20) throw new FormatException("Invalid metrics.");
        var sidebar = inherited?.SidebarVisible ?? true;
        var inspector = inherited?.InspectorVisible ?? true;
        var view = inherited?.DefaultView ?? "table";
        if (root.TryGetProperty("shell", out var s))
        {
            CheckKeys(s, "sidebarVisible","inspectorVisible","defaultView");
            if(s.TryGetProperty("sidebarVisible", out var a)) sidebar = a.GetBoolean();
            if(s.TryGetProperty("inspectorVisible", out var b)) inspector = b.GetBoolean();
            if(s.TryGetProperty("defaultView", out var v)) view = v.GetString() ?? "";
        }
        if (view is not ("table" or "cards")) throw new FormatException("Invalid view.");
        return new(id, name, basis, palette, density, radius, font, sidebar, inspector, view){Typeface=typeface,Spacing=spacing};
    }
    static void CheckKeys(JsonElement obj, params string[] allowed)
    {
        var seen = new HashSet<string>();
        foreach(var property in obj.EnumerateObject())
            if(!allowed.Contains(property.Name) || !seen.Add(property.Name)) throw new FormatException("Unknown or duplicate theme key.");
    }
}

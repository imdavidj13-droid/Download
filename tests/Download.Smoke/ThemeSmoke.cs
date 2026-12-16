using Download.Core;
static class ThemeSmoke
{
    public static void Run()
    {
        foreach(var basis in new[]{"dark","light"})
        {
            string path=Path.Combine("themes","builtin",basis+".json");
            if(!File.Exists(path))path=Path.Combine("..","..",path);
            var parent=ThemeDefinition.Read(File.ReadAllText(path));
            string json="""{"schemaVersion":1,"id":"test","name":"Test","base":"BASE","metrics":{"fontFamily":"Segoe UI","spacing":10},"shell":{"sidebarVisible":false}}""".Replace("BASE",basis);
            var value=ThemeDefinition.Read(json,parent);
            if(value.SidebarVisible||value.Spacing!=10||value.Palette["accent"]!=parent.Palette["accent"])throw new Exception("Theme inheritance failed.");
            try{ThemeDefinition.Read(json.Replace("Segoe UI","https://invalid.example/font"),parent);throw new Exception("Invalid font accepted.");}
            catch(FormatException){}
        }
        Console.WriteLine("Theme inheritance and validation passed.");
    }
}

using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Download.Desktop;

public sealed partial class MainWindow
{
    ContentDialog Modal(string title,string icon,UIElement content,string primary)
    {
        var dialog=new ContentDialog{Title=Headline(title,icon),Content=content,XamlRoot=root.XamlRoot,
            PrimaryButtonText=primary,CloseButtonText="Cancel",DefaultButton=ContentDialogButton.Primary,
            RequestedTheme=Dark?ElementTheme.Dark:ElementTheme.Light,Background=B("surface"),Foreground=B("text")};
        dialog.Resources["ContentDialogBackground"]=B("surface");
        dialog.Resources["ContentDialogTopOverlay"]=B("surface");
        dialog.Resources["ContentDialogCommandSpaceBackground"]=B("window");
        dialog.Resources["AccentFillColorDefaultBrush"]=B("accent");
        dialog.Resources["TextOnAccentFillColorPrimaryBrush"]=B("onAccent");
        return dialog;
    }
    bool Dark=>theme.Current.Base=="dark";
    SolidColorBrush Tone(string color)=>color.StartsWith('#')?ThemeManager.ColorBrush(color):B(color);
    SolidColorBrush Wash(string token,byte opacity)
    {
        var c=Tone(token).Color;c.A=opacity;
        return new SolidColorBrush(c);
    }
    TextBlock T(string text,string token="text",double? size=null,ushort weight=400)=>new()
    {
        Text=text,FontFamily=new FontFamily(theme.Current.Typeface),FontSize=size??theme.Current.FontSize,
        FontWeight=new Windows.UI.Text.FontWeight{Weight=weight},Foreground=Tone(token),
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis
    };
    FontIcon Glyph(string icon,string color="text",double size=16)=>new()
    {
        Glyph=icon,FontSize=size,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        Foreground=Tone(color),VerticalAlignment=VerticalAlignment.Center
    };
    static Grid Columns(params double[] widths)
    {
        var grid=new Grid();
        foreach(var w in widths)grid.ColumnDefinitions.Add(new(){Width=w<0?new GridLength(-w,GridUnitType.Star):w==0?GridLength.Auto:new GridLength(w)});
        return grid;
    }
    static void Put(Grid parent,FrameworkElement view,int column=0,int row=0)
    {
        Grid.SetColumn(view,column);Grid.SetRow(view,row);parent.Children.Add(view);
    }
    static StackPanel Horizontal(double spacing=8)=>new(){Orientation=Orientation.Horizontal,Spacing=spacing,VerticalAlignment=VerticalAlignment.Center};
    StackPanel Pair(string icon,string label,string token="text",double size=14,string? iconTone=null)
    {
        var pair=Horizontal();
        pair.Children.Add(Glyph(icon,iconTone??token,size+1));pair.Children.Add(T(label,token,size,500));
        return pair;
    }
    StackPanel Headline(string text,string icon)=>Pair(icon,text,"text",19,"accent");
    SolidColorBrush MixButtonTone(string fill,string toward,double amount)
    {
        var a=Tone(fill).Color;var b=Tone(toward).Color;
        byte Mix(byte x,byte y)=>(byte)Math.Round(x+(y-x)*amount);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255,Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B)));
    }
    void ApplyButtonStates(Button button,string? fill)
    {
        bool accent=fill=="accent";
        var foreground=B(accent?"onAccent":"text");
        var background=fill??"window";
        // The default template switches its presenter to theme resources on
        // hover/press. Setting Background alone does not theme those states.
        button.Foreground=foreground;
        button.Resources["ButtonBackgroundPointerOver"]=accent?MixButtonTone("accent","window",Dark ? .08 : .10):
            MixButtonTone(background,"text",Dark ? .09 : .06);
        button.Resources["ButtonBackgroundPressed"]=accent?MixButtonTone("accent","window",Dark ? .16 : .18):
            MixButtonTone(background,"text",Dark ? .15 : .12);
        button.Resources["ButtonBackgroundDisabled"]=B("raised");
        foreach(var state in new[]{"PointerOver","Pressed"})
        {
            button.Resources["ButtonForeground"+state]=foreground;
            button.Resources["ButtonBorderBrush"+state]=Wash("window",0);
        }
        button.Resources["ButtonForegroundDisabled"]=B("mutedText");
        button.Resources["ButtonBorderBrushDisabled"]=Wash("window",0);
    }
    Button Tap(UIElement content,string title,Action run,string? fill=null,double padding=8)
    {
        var b=new Button{Content=content,MinWidth=0,MinHeight=0,Padding=new Thickness(padding,6,padding,6),
            BorderThickness=new Thickness(0),CornerRadius=new CornerRadius(theme.Current.CornerRadius),
            Background=fill==null?Wash("window",0):Tone(fill),Foreground=B("text"),
            HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
        ApplyButtonStates(b,fill);
        AutomationProperties.SetName(b,title);ToolTipService.SetToolTip(b,title);b.Click+=(_,_)=>run();
        return b;
    }
    Button Action(string text,Action run,bool primary=false)=>Tap(T(text,primary?"onAccent":"text",14,600),text,run,primary?"accent":"raised",14);
    Border Line()=>new(){Height=1,Background=B("border"),Margin=new Thickness(4,6,4,6)};
    Border Divider()=>new(){Width=1,Height=24,Background=B("border"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,4,0)};
    LinearGradientBrush Blend(string a,string b)
    {
        var brush=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
        brush.GradientStops.Add(new GradientStop{Color=Tone(a).Color,Offset=0});
        brush.GradientStops.Add(new GradientStop{Color=Tone(b).Color,Offset=1});
        return brush;
    }
    FrameworkElement Brand()
    {
        var block=Horizontal(10);
        var shape=new Microsoft.UI.Xaml.Shapes.Polygon
        {
            Points=new PointCollection{new Point(7,6),new Point(37,22),new Point(7,38)},
            Stroke=Blend("#CE55F5","#7952FF"),StrokeThickness=10,StrokeLineJoin=PenLineJoin.Round,
            Width=44,Height=44,VerticalAlignment=VerticalAlignment.Center
        };
        var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        copy.Children.Add(T("Lumen","text",24,700));copy.Children.Add(T("Advanced Download Manager","mutedText",10.5));
        block.Children.Add(shape);block.Children.Add(copy);
        return block;
    }
    static string Symbol(string key)=>key switch
    {
        "Videos"=>"\uE714","Music"=>"\uE8D6","Documents"=>"\uE8A5","Images"=>"\uEB9F",
        "Software"=>"\uE74C","Archives"=>"\uF012","Other"=>"\uE712",
        "Downloading"=>"\uE896","Paused"=>"\uE769","Completed"=>"\uE73E","Failed"=>"\uE711",
        "Queued"=>"\uE81C","Stopped"=>"\uE71A","All downloads"=>"\uE80A",_=>"\uE8B7"
    };
    string Hue(string key)=>key switch
    {
        "Completed"=>"success","Failed"=>"error","Paused"=>"warning","Downloading"=>Dark?"#62B1FF":"#1962BB",
        "Videos"=>Dark?"#B192FF":"#7145CB","Images" or "Archives"=>"warning",
        "Documents" or "Software"=>Dark?"#56BEFF":"#216BAD","Music"=>Dark?"#E670F6":"#AE278C",_=>"mutedText"
    };
    FrameworkElement TypeIcon(DownloadItem item,double size=34)
    {
        var tones=item.Category switch
        {
            "Videos"=>("#A66BF6","#486AF2"),"Music"=>("#E466CE","#8047C7"),"Images"=>("#5CCEB3","#3A72DB"),
            "Archives"=>("#F1B755","#C27B2D"),"Software"=>("#64C0EC","#31549D"),
            "Documents" when item.Name.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)=>("#FE826B","#C1364B"),
            _=>("#839DD3","#465479")
        };
        return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.19),
            Background=Blend(tones.Item1,tones.Item2),Child=Glyph(Symbol(item.Category),"#FFFFFF",size*.56),
            VerticalAlignment=VerticalAlignment.Center};
    }
}

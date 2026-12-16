using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Download.Desktop;

public sealed partial class MainWindow
{
    string? thumbnailPath;
    BitmapImage? thumbnail;
    async Task LoadThumbnail(string path,Image image)
    {
        if(path==thumbnailPath&&thumbnail!=null){image.Source=thumbnail;return;}
        try
        {
            var file=await StorageFile.GetFileFromPathAsync(path);
            using var source=await file.GetThumbnailAsync(ThumbnailMode.SingleItem,520);
            if(source==null||source.Type!=ThumbnailType.Image)return;
            var bitmap=new BitmapImage();
            await bitmap.SetSourceAsync(source);
            if(selected?.Destination!=path)return;
            thumbnail=bitmap;thumbnailPath=path;image.Source=bitmap;
        }
        catch(Exception){/* Keep the file type visual if the shell has no preview provider. */}
    }
    void RefreshInspector()
    {
        details.Children.Clear();
        if(selected is not {} item)
        {
            details.Children.Add(Headline("File details","\uE946"));
            details.Children.Add(T("Select a download to inspect it.","mutedText",13));
            return;
        }
        var header=Columns(52,-1);header.Margin=new Thickness(0,5,0,9);
        Put(header,TypeIcon(item,40));
        var titles=new StackPanel{Spacing=4,VerticalAlignment=VerticalAlignment.Center};
        var name=T(item.Name,"text",roomy?17:15,600);ToolTipService.SetToolTip(name,item.Name);
        titles.Children.Add(name);
        var format=Path.GetExtension(item.Name).TrimStart('.').ToUpperInvariant();
        titles.Children.Add(T(item.Category+(format.Length==0?"":"  ·  "+format),"mutedText",12));
        Put(header,titles,1);details.Children.Add(header);
        bool local=item.State==TransferState.Completed&&item.Destination!=null&&File.Exists(item.Destination);
        var artwork=new Grid{Height=roomy?200:155,CornerRadius=new CornerRadius(11),Background=Blend("raised","selection")};
        var empty=new StackPanel{Spacing=12,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        empty.Children.Add(TypeIcon(item,54));
        empty.Children.Add(T(local?"Preview file":item.State==TransferState.Downloading?"Downloading  ·  "+item.Progress+"%":item.State.ToString(),"text",13,600));
        Put(artwork,empty);
        if(local)
        {
            var image=new Image{Stretch=Stretch.UniformToFill};Put(artwork,image);
            _=LoadThumbnail(item.Destination!,image);
            var preview=Tap(Glyph("\uE8A7","#FFFFFF",16),"Preview file",()=>_=PreviewFile(item.Destination!),null,9);
            preview.Background=Wash("#101223",175);preview.CornerRadius=new CornerRadius(18);
            preview.HorizontalAlignment=HorizontalAlignment.Right;preview.VerticalAlignment=VerticalAlignment.Bottom;
            preview.Margin=new Thickness(9);
            Put(artwork,preview);
        }
        if(item.Media is {Height:>0,AudioOnly:false} media)
        {
            var tag=new Border{Background=B("warning"),Child=T(media.Height>=2160?"4K":media.Height+"p","window",12,700),
                HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(10),Padding=new Thickness(8,4,8,4),CornerRadius=new CornerRadius(6)};
            Put(artwork,tag);
        }
        details.Children.Add(artwork);
        void Field(string glyph,string label,string value,Button? action=null)
        {
            var line=Columns(24,74,-1,0);line.MinHeight=roomy?35:32;line.BorderBrush=B("border");line.BorderThickness=new Thickness(0,0,0,1);
            Put(line,Glyph(glyph,"mutedText",14));Put(line,T(label,"text",roomy?14:12.5),1);
            var text=T(value,action!=null?Hue("Downloading"):"mutedText",roomy?14:12.5);
            ToolTipService.SetToolTip(text,value);Put(line,text,2);
            if(action!=null)Put(line,action,3);
            details.Children.Add(line);
        }
        Field("\uE7B8","Size",item.Size);
        if(Uri.TryCreate(item.Source,UriKind.Absolute,out var source))
            Field("\uE71B","URL",source.Host,Tap(Glyph("\uE8C8","mutedText",14),"Copy full URL",()=>{
                var package=new DataPackage();package.SetText(item.Source);Clipboard.SetContent(package);
            },null,5));
        if(item.Destination is {} path&&Path.GetDirectoryName(path) is string folder)
            Field("\uE8B7","Save to",folder,Tap(Glyph("\uED25","mutedText",14),"Open folder",async ()=>{
                try{await Windows.System.Launcher.LaunchFolderAsync(await StorageFolder.GetFolderFromPathAsync(folder));}
                catch(Exception){await Notice("Folder unavailable","The destination folder is not available yet.");}
            },null,5));
        Field("\uE81C","Queue",item.QueueName+" · "+item.Priority);
        Field("\uE823","Added",item.AddedAt.ToLocalTime().ToString("dd MMM yyyy, HH:mm"));
        if(item.NotBefore is {} when)Field("\uE787","Starts",when.ToLocalTime().ToString("g"));
        Field("\uE916",item.Media==null?"Time left":"Parts",item.Remaining);
        Field("\uE896","Speed",item.Speed);
        var state=Columns(24,74,-1);Put(state,Glyph("\uE9D9","mutedText",14));Put(state,T("Status","text",12.5),1);Put(state,Badge(item),2);
        details.Children.Add(state);
        if(item.Error is {} error)
        {
            var warning=T(error,"error",12.5);warning.TextWrapping=TextWrapping.Wrap;details.Children.Add(warning);
        }
        var buttons=Columns(-1,-1,-1);buttons.ColumnSpacing=6;buttons.Margin=new Thickness(0,10,0,0);
        void Control(int col,string icon,string label,Action command,string tone="text")
        {
            var b=Tap(Pair(icon,label,tone,12),label,command,"raised",4);
            b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Height=roomy?41:36;Put(buttons,b,col);
        }
        if(local)Control(0,"\uE8A7","Preview",()=>_=PreviewFile(item.Destination!));
        else if(item.State==TransferState.Downloading)Control(0,"\uE769","Pause",()=>ChangeTransferState(item.Id,TransferState.Paused));
        else Control(0,"\uE768","Resume",()=>ChangeTransferState(item.Id,TransferState.Downloading));
        if(item.State is TransferState.Stopped or TransferState.Completed)Control(1,"\uE946","Details",()=>ShowProgress(item.Id));
        else Control(1,"\uE71A","Stop",()=>ChangeTransferState(item.Id,TransferState.Stopped));
        Control(2,"\uE74D","Delete",()=>{marked.Clear();_=DeleteJobs();},"error");
        details.Children.Add(buttons);
    }
}

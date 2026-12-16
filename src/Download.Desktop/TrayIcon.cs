using System.Runtime.InteropServices;
namespace Download.Desktop;

// Native notification-area icon; no extra UI framework or background service.
internal sealed class TrayIcon : IDisposable
{
    const uint CallbackMessage=0x8000+77, Id=1;
    const uint NifMessage=1, NifIcon=2, NifTip=4, NifInfo=16;
    readonly nint hwnd;
    readonly SubclassProc callback;
    readonly uint taskbarCreated;
    readonly Action<int> command;
    bool disposed;
    public bool Available {get;private set;}
    public TrayIcon(nint hwnd,Action<int> command)
    {
        this.hwnd=hwnd;this.command=command;callback=WndProc;
        taskbarCreated=RegisterWindowMessage("TaskbarCreated");
        if(!SetWindowSubclass(hwnd,callback,Id,0))return;
        Add();
    }
    NotifyData Data(uint flags)=>new(){Size=(uint)Marshal.SizeOf<NotifyData>(),Hwnd=hwnd,Id=Id,Flags=flags,Callback=CallbackMessage,Icon=LoadIcon(0,(nint)32512),Tip="Lumen",Info="",InfoTitle=""};
    void Add(){var data=Data(NifMessage|NifIcon|NifTip);Available=Shell_NotifyIcon(0,ref data);}
    public void SetStatus(string text)
    {
        if(!Available)return;
        var data=Data(NifTip);data.Tip=Short(text,127);Shell_NotifyIcon(1,ref data);
    }
    public void Notify(string title,string message,bool error=false,bool sound=true)
    {
        if(!Available)return;
        var data=Data(NifInfo);data.InfoTitle=Short(title,63);data.Info=Short(message,255);data.InfoFlags=(error?3u:1u)|0x80u|(sound?0u:0x10u);
        Shell_NotifyIcon(1,ref data);
    }
    static string Short(string text,int max)=>text.Length<=max?text:text[..max];
    nint WndProc(nint h,uint msg,nuint w,nint l,nuint id,nuint data)
    {
        try
        {
            if(disposed)return DefSubclassProc(h,msg,w,l);
            if(msg==taskbarCreated){Add();if(!Available)command(1);}
            else if(msg==CallbackMessage&&w==Id)
            {
                switch((int)l)
                {
                    case 0x202: command(1);return 0;
                    case 0x205: case 0x7B: Menu();return 0;
                    case 0x405: command(1);return 0; // notification clicked
                }
            }
        }
        catch { /* Never propagate managed exceptions through the native callback. */ }
        return DefSubclassProc(h,msg,w,l);
    }
    void Menu()
    {
        var menu=CreatePopupMenu();if(menu==0)return;
        try
        {
            AppendMenu(menu,0,1,"Open Lumen");
            AppendMenu(menu,0,2,"Add download");
            AppendMenu(menu,0x800,0,null);
            AppendMenu(menu,0,3,"Pause all");
            AppendMenu(menu,0,4,"Resume paused");
            AppendMenu(menu,0,5,"Settings");
            AppendMenu(menu,0x800,0,null);
            AppendMenu(menu,0,6,"Exit Lumen");
            GetCursorPos(out var point);SetForegroundWindow(hwnd);
            var choice=TrackPopupMenu(menu,0x100|0x2,point.X,point.Y,0,hwnd,0);
            PostMessage(hwnd,0,0,0);
            if(choice!=0)command((int)choice);
        }
        finally{DestroyMenu(menu);}
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        var data=Data(0);Shell_NotifyIcon(2,ref data);
        RemoveWindowSubclass(hwnd,callback,Id);Available=false;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct NotifyData
    {
        public uint Size;public nint Hwnd;public uint Id,Flags,Callback;public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Tip;
        public uint State,StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)]public string InfoTitle;
        public uint InfoFlags;public Guid Guid;public nint BalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)]struct Point{public int X,Y;}
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate nint SubclassProc(nint h,uint msg,nuint w,nint l,nuint id,nuint data);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="Shell_NotifyIconW")]static extern bool Shell_NotifyIcon(uint message,ref NotifyData data);
    [DllImport("comctl32.dll")]static extern bool SetWindowSubclass(nint h,SubclassProc p,nuint id,nuint data);
    [DllImport("comctl32.dll")]static extern bool RemoveWindowSubclass(nint h,SubclassProc p,nuint id);
    [DllImport("comctl32.dll")]static extern nint DefSubclassProc(nint h,uint msg,nuint w,nint l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll",EntryPoint="LoadIconW")]static extern nint LoadIcon(nint instance,nint name);
    [DllImport("user32.dll")]static extern nint CreatePopupMenu();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool AppendMenu(nint menu,uint flags,nuint id,string? text);
    [DllImport("user32.dll")]static extern uint TrackPopupMenu(nint menu,uint flags,int x,int y,int reserved,nint hwnd,nint rect);
    [DllImport("user32.dll")]static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll",EntryPoint="PostMessageW")]static extern bool PostMessage(nint hwnd,uint msg,nuint w,nint l);
}

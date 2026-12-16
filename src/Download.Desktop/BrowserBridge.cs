using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Download.Core;
using Microsoft.UI.Xaml.Controls;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe,out uint pid);
    static bool TrustedClient(NamedPipeServerStream pipe)
    {
        if(!GetNamedPipeClientProcessId(pipe.SafePipeHandle,out var pid))return false;
        using var peer=System.Diagnostics.Process.GetProcessById(checked((int)pid));
        return string.Equals(peer.MainModule?.FileName,Path.Combine(AppContext.BaseDirectory,"browser-host","Lumen.BrowserHost.exe"),StringComparison.OrdinalIgnoreCase);
    }
    CancellationTokenSource? browserLifetime;
    bool browserPrompt;
    DateTimeOffset lastBrowserContact=DateTimeOffset.MinValue;
    void InitializeBrowserBridge()
    {
        browserLifetime=new();
        var sid=WindowsIdentity.GetCurrent().User?.Value??throw new InvalidOperationException("No user identity.");
        var name=BrowserProtocol.PipeName+"."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid)))[..24];
        _=Task.Run(()=>ListenBrowser(name,browserLifetime.Token));
        Closed+=(_,_)=>browserLifetime.Cancel();
    }
    async Task ListenBrowser(string name,CancellationToken token)
    {
        while(!token.IsCancellationRequested)
        {
            try
            {
                using var pipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                if(!TrustedClient(pipe))continue;
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                var request=await BrowserProtocol.Read<BrowserRequest>(pipe,deadline.Token);
                BrowserReply reply;
                if(!BrowserProtocol.Valid(request))reply=new(false,"Invalid request.");
                else
                {
                    if(request!.Action=="inspect")deadline.CancelAfter(TimeSpan.FromSeconds(25));
                    if(request.Action=="intercept")deadline.CancelAfter(TimeSpan.FromSeconds(90));
                    var response=new TaskCompletionSource<BrowserReply>(TaskCreationOptions.RunContinuationsAsynchronously);
                    if(!DispatcherQueue.TryEnqueue(async ()=>{if(deadline.IsCancellationRequested)return;try{response.TrySetResult(await ReceiveBrowser(request!,deadline.Token));}catch{response.TrySetResult(new(false,"Desktop unavailable."));}}))
                        reply=new(false,"Desktop unavailable.");
                    else reply=await response.Task.WaitAsync(deadline.Token);
                }
                await BrowserProtocol.Write(pipe,reply,deadline.Token);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){break;}
            catch{try{await Task.Delay(150,token);}catch(OperationCanceledException){break;}}
        }
    }
    async Task<BrowserReply> ReceiveBrowser(BrowserRequest request,CancellationToken token)
    {
        if(closing||exitInProgress||!preferences.Current.BrowserIntegration)return new(false,"Browser integration is disabled.");
        lastBrowserContact=DateTimeOffset.UtcNow;
        if(!hidden)Refresh();
        if(request.Action=="ping")return new(true,"Connected to Lumen.");
        if(request.Action=="inspect")
        {
            try
            {
                var qualities=await Download.Engine.MediaManifest.Inspect(new Uri(request.Url!),preferences.Current,token);
                return new(qualities.Length>0,qualities.Length>0?"Available qualities":"No supported clear on-demand tracks.",qualities);
            }
            catch{return new(false,"This stream could not be read by Lumen.");}
        }
        if(browserPrompt)return new(false,"Another browser request is awaiting confirmation.");
        browserPrompt=true;
        if(request.Action=="intercept")
        {
            try
            {
                ShowMain();
                bool accepted=await AddUrl(request.Url,false,request.Filename,token);
                return new(accepted,accepted?"Queued in Lumen.":"Continue in browser.");
            }
            finally{browserPrompt=false;}
        }
        _=ConfirmBrowserDownload(request.Url!,request.Stream,request.Quality);
        return new(true,"Request sent. Confirm the download in Lumen.");
    }
    async Task ConfirmBrowserDownload(string url,bool stream,BrowserQuality? quality)
    {
        try{ShowMain();await AddUrl(url,stream,browserQuality:quality);}
        catch{/* An existing modal dialog may prevent opening; no transfer is started. */}
        finally{browserPrompt=false;}
    }
    string BrowserStatus()=>!preferences.Current.BrowserIntegration?"Browser integration: disabled":
        DateTimeOffset.UtcNow-lastBrowserContact<TimeSpan.FromMinutes(2)?"Browser integration: recently connected":"Browser integration: waiting for extension";
}

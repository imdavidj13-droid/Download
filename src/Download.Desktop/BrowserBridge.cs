using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Download.Core;
using Microsoft.UI.Xaml.Controls;
namespace Download.Desktop;
public sealed partial class MainWindow
{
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
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                var request=await BrowserProtocol.Read<BrowserRequest>(pipe,deadline.Token);
                BrowserReply reply;
                if(!BrowserProtocol.Valid(request))reply=new(false,"Invalid request.");
                else
                {
                    var response=new TaskCompletionSource<BrowserReply>(TaskCreationOptions.RunContinuationsAsynchronously);
                    if(!DispatcherQueue.TryEnqueue(()=>{if(deadline.IsCancellationRequested)return;try{response.TrySetResult(ReceiveBrowser(request!));}catch{response.TrySetResult(new(false,"Desktop unavailable."));}}))
                        reply=new(false,"Desktop unavailable.");
                    else reply=await response.Task.WaitAsync(deadline.Token);
                }
                await BrowserProtocol.Write(pipe,reply,deadline.Token);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){break;}
            catch{try{await Task.Delay(150,token);}catch(OperationCanceledException){break;}}
        }
    }
    BrowserReply ReceiveBrowser(BrowserRequest request)
    {
        if(closing||exitInProgress||!preferences.Current.BrowserIntegration)return new(false,"Browser integration is disabled.");
        lastBrowserContact=DateTimeOffset.UtcNow;
        if(!hidden)Refresh();
        if(request.Action=="ping")return new(true,"Connected to Lumen.");
        if(browserPrompt)return new(false,"Another browser request is awaiting confirmation.");
        browserPrompt=true;
        _=ConfirmBrowserDownload(request.Url!,request.Stream);
        return new(true,"Request sent. Confirm the download in Lumen.");
    }
    async Task ConfirmBrowserDownload(string url,bool stream)
    {
        try{ShowMain();await AddUrl(url,stream);}
        catch{/* An existing modal dialog may prevent opening; no transfer is started. */}
        finally{browserPrompt=false;}
    }
    string BrowserStatus()=>!preferences.Current.BrowserIntegration?"Browser integration: disabled":
        DateTimeOffset.UtcNow-lastBrowserContact<TimeSpan.FromMinutes(2)?"Browser integration: recently connected":"Browser integration: waiting for extension";
}

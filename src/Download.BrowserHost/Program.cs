using System.IO.Pipes;
using System.Text.Json;
using Download.Core;
using System.Security.Cryptography;
using System.Text;
using System.Security.Principal;
var input=Console.OpenStandardInput();var output=Console.OpenStandardOutput();
using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
try
{
    const string chrome="chrome-extension://cheepcdbikjiohcclkphgaideomgdpfc/";
    const string firefox="lumen@download.local";
    var install=Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!.FullName;
    bool chromium=args.Length>0&&args[0]==chrome;
    bool gecko=args.Length>=2 && args[1]==firefox &&
        string.Equals(Path.GetFullPath(args[0]),Path.Combine(install,"firefox-host.json"),StringComparison.OrdinalIgnoreCase);
    if(!chromium&&!gecko)throw new InvalidOperationException("Unregistered extension.");
    var request=await BrowserProtocol.Read<BrowserRequest>(input,timeout.Token);
    if(!BrowserProtocol.Valid(request))throw new FormatException("Unsupported browser request.");
    if(request!.Action is "inspect" or "download")timeout.CancelAfter(TimeSpan.FromSeconds(30));
    if(request.Action=="intercept")timeout.CancelAfter(TimeSpan.FromSeconds(105));
    var sid=WindowsIdentity.GetCurrent().User?.Value??throw new InvalidOperationException("No user identity.");
    var pipeName=BrowserProtocol.PipeName+"."+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid)))[..24];
    using var pipe=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
    await pipe.ConnectAsync(3000,timeout.Token);
    await BrowserProtocol.Write(pipe,request,timeout.Token);
    var reply=await BrowserProtocol.Read<BrowserReply>(pipe,timeout.Token);
    await BrowserProtocol.Write(output,reply??new BrowserReply(false,"Empty desktop response."),timeout.Token);
}
catch(Exception)
{
    try{await BrowserProtocol.Write(output,new BrowserReply(false,"Lumen unavailable or extension not registered. Open Lumen and check integration settings."),CancellationToken.None);}catch{}
}

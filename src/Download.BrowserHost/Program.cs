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
    var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download");
    using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(data,"native-host.json")));
    var allowed=manifest.RootElement.GetProperty("allowed_origins").EnumerateArray().Select(x=>x.GetString());
    if(args.Length==0||!allowed.Contains(args[0],StringComparer.Ordinal))throw new InvalidOperationException("Unregistered extension.");
    var request=await BrowserProtocol.Read<BrowserRequest>(input,timeout.Token);
    if(!BrowserProtocol.Valid(request))throw new FormatException("Unsupported browser request.");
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

using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace RelayDesk;

public static partial class CliSetup
{
    // Follow the stable Windows artifact and signer contract documented in
    // https://x.ai/cli/unified/install.ps1. Do not run an internet script or
    // change PATH, overwrite an existing CLI, or modify Grok's config or aliases.
    private static readonly string[] GrokFeeds=[
        "https://storage.googleapis.com/grok-build-public-artifacts/cli/unified/",
        "https://x.ai/cli/unified/"
    ];

    internal static string GrokFilename(string version,Architecture platform)
    {
        if(!Regex.IsMatch(version,@"\A[0-9]{1,10}\.[0-9]{1,10}\.[0-9]{1,10}\z",RegexOptions.CultureInvariant))
            throw new InvalidDataException("The Grok release version could not be verified.");
        var cpu=platform switch{Architecture.Arm64=>"aarch64",Architecture.X64=>"x86_64",_=>throw new PlatformNotSupportedException()};
        return $"agent-host-{version}-windows-{cpu}.exe";
    }

    private static async Task<string> ReadSmallAsync(HttpClient http,string link,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var response=await http.GetAsync(link,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(4096,deadline.Token).ConfigureAwait(false);
        return (await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false)).Trim();
    }

    private static async Task<(string Link,string Hash)> ReleaseAsync(HttpClient http,CancellationToken ct)
    {
        foreach(var feed in GrokFeeds){
            try{
                var version=await ReadSmallAsync(http,feed+"latest-windows",ct).ConfigureAwait(false);
                var link=feed+GrokFilename(version,RuntimeInformation.OSArchitecture);
                var manifest=await ReadSmallAsync(http,link+".sha256",ct).ConfigureAwait(false);
                var hash=manifest.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"";
                if(!Regex.IsMatch(hash,@"\A[A-Fa-f0-9]{64}\z"))throw new InvalidDataException("The Grok checksum is invalid.");
                return (link,hash);
            }catch(HttpRequestException){}
            catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
        }
        ct.ThrowIfCancellationRequested();
        throw new InvalidOperationException("No signed Windows build could be located on the Grok release feed. Open the official installation guide.");
    }

    private static async Task DownloadAsync(HttpClient http,string url,FileStream target,CancellationToken ct)
    {
        using var gzip=await http.GetAsync(url+".gz",HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        using var raw=gzip.IsSuccessStatusCode?null:await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        using var stream=await (raw??gzip).EnsureSuccessStatusCode().Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var inflate=raw==null?new GZipStream(stream,CompressionMode.Decompress):null;
        Stream source=inflate??stream;
        byte[] buffer=new byte[131072];
        while(await source.ReadAsync(buffer,ct).ConfigureAwait(false) is int n&&n>0){
            if(target.Position+n>=1_073_741_824L)throw new InvalidDataException("Grok release exceeds the size limit.");
            await target.WriteAsync(buffer.AsMemory(0,n),ct).ConfigureAwait(false);
        }
        await target.FlushAsync(ct).ConfigureAwait(false);
    }

    // No input is interpolated into this local command. Read only the Windows
    // signature status and publisher of the staged artifact before moving it.
    private const string CheckSignature="""
        $ErrorActionPreference = 'Stop'
        try {
          $sig = Microsoft.PowerShell.Security\Get-AuthenticodeSignature -LiteralPath $env:RELAYDESK_VERIFY_FILE
          if ($sig.Status -ne 'Valid' -or $null -eq $sig.TimeStamperCertificate) { exit 2 }
          $rdn = (($sig.SignerCertificate.Subject -split ',\s*' | Sort-Object) -join '|')
          $allowed = (('C=US','ST=Texas','L=Bastrop','O=X Corp.','CN=X Corp.' | Sort-Object) -join '|')
          if ($rdn -cne $allowed) { exit 3 }
          exit 0
        } catch { exit 4 }
        """;

    internal static async Task<bool> SignedByGrokAsync(string file,CancellationToken ct)
    {
        var psi=Native(PowerShell);
        psi.WorkingDirectory=Environment.SystemDirectory;
        psi.Environment["RELAYDESK_VERIFY_FILE"]=file;
        psi.Environment["PSModulePath"]=Path.Combine(Path.GetDirectoryName(PowerShell)!,"Modules");
        foreach(var arg in new[]{"-NoProfile","-NonInteractive","-Command",CheckSignature})psi.ArgumentList.Add(arg);
        return await QuietExitCodeAsync(psi,ct).ConfigureAwait(false)==0;
    }

    private static async Task InstallGrokAsync(CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(20));
        var ct=deadline.Token;
        using var http=new HttpClient(new SocketsHttpHandler{
            AllowAutoRedirect=false,UseCookies=false,ConnectTimeout=TimeSpan.FromSeconds(12)
        }){Timeout=Timeout.InfiniteTimeSpan};
        var release=await ReleaseAsync(http,ct).ConfigureAwait(false);
        var location=Path.GetDirectoryName(ManagedGrok)!;
        if(!LocalPath(location))throw new IOException("A local Windows profile is required.");
        Directory.CreateDirectory(location);
        var file=Path.Combine(location,Guid.NewGuid().ToString("N")+".exe");
        bool created=false;
        try{
            await using(var target=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true)){
                created=true;
                await DownloadAsync(http,release.Link,target,ct).ConfigureAwait(false);
            }
            await using(var guard=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,131072,true)){
                var hash=Convert.ToHexString(await SHA256.HashDataAsync(guard,ct).ConfigureAwait(false));
                if(!hash.Equals(release.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Grok download checksum mismatch. No CLI was installed.");
                if(!await SignedByGrokAsync(file,ct).ConfigureAwait(false))throw new InvalidDataException("Windows could not verify the expected X Corp. signature and timestamp. No CLI was installed.");
            }
            ct.ThrowIfCancellationRequested();
            File.Move(file,ManagedGrok,false);
            created=false;
        }finally{
            if(created)try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

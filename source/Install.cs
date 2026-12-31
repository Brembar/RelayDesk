using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;
namespace RelayDesk;

// Signed local update channel. An operator pins the issuing public key outside the feed.
internal sealed record ReleaseChannel(string Folder,string Publisher,string Key);
internal sealed record VerifiedRelease(string Publisher,Version Version,string Digest,Dictionary<string,byte[]> Files);
internal static class ReleaseInstaller {
    internal const string PackageName="RelayDesk.zip";
    static readonly string[] Names=["RelayDesk.exe","RelayDesk.dll","RelayDesk.runtimeconfig.json","RelayDesk.deps.json"];
    internal static readonly Version Running=new(
        typeof(ReleaseInstaller).Assembly.GetName().Version?.Major??0,
        typeof(ReleaseInstaller).Assembly.GetName().Version?.Minor??0,
        Math.Max(0,typeof(ReleaseInstaller).Assembly.GetName().Version?.Build??0));
    internal static string InstallFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","RelayDesk");
    internal static string Shortcut=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"RelayDesk.lnk");
    internal static string? InstalledPath(){
        if(!Directory.Exists(InstallFolder))return null;
        var basePath=ProjectStorage.LocalRoot(InstallFolder);
        return Directory.GetDirectories(basePath).Where(d=>Version.TryParse(Path.GetFileName(d),out _)&&!File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(d=>Version.Parse(Path.GetFileName(d))).FirstOrDefault(d=>Names.All(n=>File.Exists(Path.Combine(d,n))));
    }
    internal static Version Highest(){
        var installed=InstalledPath();
        return installed!=null&&Version.Parse(Path.GetFileName(installed))>Running?Version.Parse(Path.GetFileName(installed)):Running;
    }
    static byte[] Read(string file,int max){
        var info=new FileInfo(file);
        if(!info.Exists)throw new IOException("Could not find "+info.Name+".");
        if((info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new IOException("Use a local release without links or offline files.");
        using var stream=info.Open(FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length<=0||stream.Length>max)throw new IOException("Unexpected file size for "+info.Name+".");
        byte[] bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);return bytes;
    }
    static ECDsa Issuer(string key){
        var clean=key.Trim();
        const string begin="-----BEGIN PUBLIC KEY-----",end="-----END PUBLIC KEY-----";
        if(!clean.StartsWith(begin,StringComparison.Ordinal)||!clean.EndsWith(end,StringComparison.Ordinal)||clean.Contains("PRIVATE",StringComparison.OrdinalIgnoreCase)||clean.Length>4096)
            throw new ArgumentException("Enter a P-256 public key PEM only.");
        var issuer=ECDsa.Create();
        try{
            byte[] bytes=Convert.FromBase64String(clean[begin.Length..^end.Length]);
            issuer.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||issuer.ExportParameters(false).Curve.Oid.Value!=ECCurve.NamedCurves.nistP256.Oid.Value)
                throw new ArgumentException("Use a NIST P-256 public key.");
            return issuer;
        }catch{issuer.Dispose();throw;}
    }
    internal static string Thumbprint(string pem){
        using var issuer=Issuer(pem);
        return Convert.ToHexString(SHA256.HashData(issuer.ExportSubjectPublicKeyInfo()));
    }
    internal static VerifiedRelease Verify(ReleaseChannel channel){
        var folder=ProjectStorage.LocalRoot(channel.Folder);
        if(string.IsNullOrWhiteSpace(channel.Publisher)||channel.Publisher.Any(char.IsControl))throw new ArgumentException("Enter a publisher.");
        var manifest=Read(Path.Combine(folder,"release.json"),8192);
        var signature=Read(Path.Combine(folder,"release.sig"),64);
        using var issuer=Issuer(channel.Key);
        if(!issuer.VerifyData(manifest,signature,HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new InvalidDataException("Manifest signature rejected. Check the trusted public key.");
        var root=JsonSerializer.Deserialize<JsonElement>(manifest);
        if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=4||
           root.GetProperty("app").GetString()!="RelayDesk"||root.GetProperty("publisher").GetString()!=channel.Publisher)
            throw new InvalidDataException("The signed release has a different application or publisher.");
        string version=root.GetProperty("version").GetString()??"";
        if(!Regex.IsMatch(version,@"\A[0-9]+\.[0-9]+\.[0-9]+\z")||!Version.TryParse(version,out var v)||v.ToString()!=version)
            throw new InvalidDataException("Expected a three-part release version.");
        var bytes=Read(Path.Combine(folder,PackageName),64*1024*1024);
        string digest=Convert.ToHexString(SHA256.HashData(bytes));
        if(!digest.Equals(root.GetProperty("sha256").GetString(),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The ZIP differs from the signed manifest.");
        using var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        Dictionary<string,byte[]> payload=new();
        foreach(string name in Names){
            var entry=archive.Entries.SingleOrDefault(e=>e.FullName.Equals(name,StringComparison.OrdinalIgnoreCase));
            if(entry==null||entry.Length<=0||entry.Length>32*1024*1024)throw new InvalidDataException("Missing or invalid archive entry "+name+".");
            // Never extract untrusted paths. The four output names are defined by the app.
            using var input=entry.Open();var data=new byte[(int)entry.Length];input.ReadExactly(data);
            if(input.ReadByte()!=-1)throw new InvalidDataException("Unexpected archive length.");
            payload.Add(name,data);
        }
        return new VerifiedRelease(channel.Publisher,v,digest,payload);
    }
    internal static VerifiedRelease Portable(){
        var folder=ProjectStorage.LocalRoot(AppContext.BaseDirectory);
        return new("Current local build",Running,"",Names.ToDictionary(n=>n,n=>Read(Path.Combine(folder,n),32*1024*1024)));
    }
    internal static void Install(VerifiedRelease release){
        if(release.Version<Highest())throw new IOException("A newer version is already present.");
        string programs=Path.GetDirectoryName(InstallFolder)!;
        ProjectStorage.LocalRoot(Path.GetDirectoryName(programs)!);
        Directory.CreateDirectory(programs);ProjectStorage.LocalRoot(programs);
        Directory.CreateDirectory(InstallFolder);ProjectStorage.LocalRoot(InstallFolder);
        var final=Path.Combine(InstallFolder,release.Version.ToString());
        if(!Directory.Exists(final)){
            // Actual staging is alongside the destination so the final directory move is atomic.
            var stage=Path.Combine(InstallFolder,"stage-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);ProjectStorage.LocalRoot(stage);
            try{
                foreach(var name in Names){
                    using var outFile=new FileStream(Path.Combine(stage,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    outFile.Write(release.Files[name]);outFile.Flush(true);
                }
                var assembly=AssemblyName.GetAssemblyName(Path.Combine(stage,"RelayDesk.dll"));
                if(assembly.Name!="RelayDesk"||assembly.Version?.ToString(3)!=release.Version.ToString())
                    throw new InvalidDataException("The packaged assembly version differs from the release.");
                Directory.Move(stage,final);
            }finally{
                if(Directory.Exists(stage)&&!File.GetAttributes(stage).HasFlag(FileAttributes.ReparsePoint)){
                    foreach(var name in Names)File.Delete(Path.Combine(stage,name));
                    Directory.Delete(stage,false);
                }
            }
        }
        ProjectStorage.LocalRoot(final);
        foreach(var name in Names){
            if(!Read(Path.Combine(final,name),32*1024*1024).AsSpan().SequenceEqual(release.Files[name]))
                throw new IOException("A different build occupies this version. Nothing was overwritten.");
        }
        Link(Path.Combine(final,"RelayDesk.exe"));
    }
    static void Link(string target){
        var dir=Path.GetDirectoryName(Shortcut)!;ProjectStorage.LocalRoot(dir);
        dynamic? shell=null,link=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true)!);
            if(File.Exists(Shortcut)&&File.GetAttributes(Shortcut).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Cannot replace a linked Start menu item.");
            link=shell!.CreateShortcut(Shortcut);
            string previous=link.TargetPath;
            if(File.Exists(Shortcut)&&(!previous.StartsWith(InstallFolder+"\\",StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(previous).Equals("RelayDesk.exe",StringComparison.OrdinalIgnoreCase)))
                throw new IOException("The shortcut name is already in use. Launch the app from "+target);
            link.TargetPath=target;link.Arguments="";link.WorkingDirectory=Path.GetDirectoryName(target);
            link.IconLocation=target+",0";link.Description="RelayDesk workspace";link.Save();
        }finally{
            if(link!=null)Marshal.FinalReleaseComObject(link);
            if(shell!=null)Marshal.FinalReleaseComObject(shell);
        }
    }
}

internal partial class Desk {
    string releaseStatus="";
    ReleaseChannel SavedRelease()=>new(state.UpdateFolder,state.UpdatePublisher,state.UpdateKey);
    async void CheckRelease(){
        if(App.Testing||state.UpdateFolder==""||state.Hardware.Private)return;
        var channel=SavedRelease();
        try{
            var release=await Task.Run(()=>ReleaseInstaller.Verify(channel));
            if(closing||channel!=SavedRelease()||state.Hardware.Private)return;
            if(release.Version<=ReleaseInstaller.Highest()){releaseStatus="No newer verified release.";return;}
            releaseStatus="Verified "+release.Version+" from "+release.Publisher+".";
            Alert(releaseStatus+" Open the installer to review the update.");
        }catch(Exception ex){if(channel==SavedRelease())releaseStatus="Update check failed. "+ex.Message;}
    }
    FrameworkElement InstallPage(){
        var page=Stack(T("Install & updates",22,Ink,true,8),
            T("RelayDesk "+ReleaseInstaller.Running+"    /    Windows x64",14,Soft,false,18));
        var result=T(releaseStatus,13,Gold);
        void InstallPrompt(VerifiedRelease release){
            string summary=release.Digest.Length==0?"This copies the currently running local build. It has no verified publisher signature.":"Verified publisher "+release.Publisher+"\nSHA-256\n"+release.Digest;
            if(!Ask("Install RelayDesk "+release.Version+" for this Windows account?\n\n"+summary+"\n\n"+ReleaseInstaller.InstallFolder+"\n\nThe Start menu shortcut will point to this version. No app is started automatically."))return;
            ReleaseInstaller.Install(release);
            result.Text=releaseStatus="Installed "+release.Version+". Close RelayDesk and reopen it from Windows Start.";
        }
        page.Children.Add(Box(Stack(T("Install on this PC",16,Ink,true,6),
            T("Copies the application into a versioned folder and creates a Start menu shortcut. Your projects and settings stay in place.",13,Soft,false,8),
            T(ReleaseInstaller.InstallFolder,12,Mint,false,12),
            B("Install this build",()=>Guard(()=>InstallPrompt(ReleaseInstaller.Portable())),"main")),"182E2D",16,12,Line));
        page.Children.Add(result.M(0,12,0,12));
        page.Children.Add(T("Signed local updates",17,Ink,true,8));
        page.Children.Add(T("Pin the publisher’s public key from an independent trusted source. RelayDesk checks a local folder at launch. Installing each version requires your confirmation. Startup checks pause in private mode.",13,Soft,false,16));
        var folder=Input(state.UpdateFolder);folder.IsReadOnly=true;
        var publisher=Input(state.UpdatePublisher);publisher.MaxLength=96;
        var key=Input(state.UpdateKey,112);key.MaxLength=4096;
        var options=Stack();
        var choose=B("Choose",()=>Guard(()=>{
            var dlg=new OpenFolderDialog{Title="Select a trusted local release folder"};
            if(dlg.ShowDialog(this)==true)folder.Text=ProjectStorage.LocalRoot(dlg.FolderName);
        }),"soft").M(8);
        page.Children.Add(Label("Release folder"));page.Children.Add(Dock(folder,right:choose));
        page.Children.Add(Label("Publisher").M(0,12,0,6));page.Children.Add(publisher);
        page.Children.Add(Label("ECDSA P-256 public key in PEM format").M(0,12,0,6));page.Children.Add(key);
        var detail=T("",13,Mint);
        ReleaseChannel Edited()=>new(folder.Text,publisher.Text.Trim(),key.Text.Trim());
        int revision=0;
        void Clear(){revision++;options.Children.Clear();detail.Text="";}
        foreach(var field in new[]{key,folder,publisher})field.TextChanged+=(_,_)=>Clear();
        async Task Verify(){
            Clear();var pending=revision;
            try{
                var channel=Edited();
                string fingerprint=ReleaseInstaller.Thumbprint(channel.Key);
                detail.Text="Checking signature and package…";
                var release=await Task.Run(()=>ReleaseInstaller.Verify(channel));
                if(pending!=revision)return;
                detail.Text="Verified "+release.Version+"    /    "+channel.Publisher+"\nPublic key SHA-256\n"+fingerprint;
                var buttons=new WrapPanel();
                if(release.Version>ReleaseInstaller.Highest())buttons.Children.Add(B("Install verified release",()=>Guard(()=>InstallPrompt(release)),"main").M(0,0,8,7));
                else detail.Text+="\nNo newer version available.";
                buttons.Children.Add(B("Enable startup checks",()=>{
                    if(!Ask("Trust "+channel.Publisher+" for future release checks using this public key fingerprint?\n\n"+fingerprint+"\n\nConfirm the fingerprint with the publisher first."))return;
                    state.UpdateFolder=channel.Folder;state.UpdateKey=channel.Key;state.UpdatePublisher=channel.Publisher;
                    Save();result.Text=releaseStatus="Startup checks enabled for "+channel.Publisher+".";
                },"soft").M(0,0,0,7));
                options.Children.Add(buttons);
            }catch(Exception ex){if(pending==revision)detail.Text=ex.Message;}
        }
        var actions=new WrapPanel();
        actions.Children.Add(B("Verify release",()=>_=Verify(),"soft").M(0,0,8,6));
        actions.Children.Add(B("Disable checks",()=>{
            state.UpdateFolder=state.UpdatePublisher=state.UpdateKey=folder.Text=publisher.Text=key.Text="";
            Save();Clear();result.Text=releaseStatus="Automatic checks are off.";
        }).M(0,0,0,6));
        page.Children.Add(actions.M(0,10));page.Children.Add(detail.M(0,5,0,8));page.Children.Add(options);
        page.Children.Add(T("Folder format",14,Ink,true).M(0,14,0,6));
        page.Children.Add(T("Supply RelayDesk.zip with the four app files at its root. release.json contains app, version, publisher and sha256. Sign the exact UTF-8 JSON bytes using P-256 and SHA-256. Save the raw 64-byte IEEE P1363 signature as release.sig.",13,Soft));
        return page;
    }
}

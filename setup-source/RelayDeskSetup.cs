// RelayDesk Windows setup. Compile with the Windows .NET Framework 4.x compiler.
// This launcher is independent of .NET 11. It does not run installation on startup.
// See https://dotnet.microsoft.com/en-us/download/dotnet/11.0
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RelayDeskSetup {
    internal sealed class Prerequisites {
        internal const string Download="https://dotnet.microsoft.com/en-us/download/dotnet/11.0";
        internal const string Desktop="Microsoft.DotNet.DesktopRuntime.11";
        internal const string Web="Microsoft.DotNet.AspNetCore.11";
        internal const string DesktopName=".NET Desktop Runtime 11";
        internal const string WebName="ASP.NET Core Runtime 11";
        internal static readonly string Base=AppDomain.CurrentDomain.BaseDirectory;
        internal static readonly string WinGet=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\winget.exe");
        internal static readonly string[] Required={"RelayDesk.exe","RelayDesk.dll","RelayDesk.runtimeconfig.json","RelayDesk.deps.json"};
        internal readonly string DesktopBuild,WebBuild;
        internal bool Ready { get { return DesktopBuild!=""&&WebBuild!=""; } }
        internal Prerequisites(string desktop,string web){DesktopBuild=desktop;WebBuild=web;}
        internal static bool CompatibleVersion(string value){
            Version v;return Version.TryParse(value,out v)&&v.Major==11&&v.Minor==0&&v.Build>=0;
        }
        internal static bool Complete(string folder){return Required.All(name=>File.Exists(Path.Combine(folder,name)));}
        static string Framework(string root,string name,string marker){
            try{
                var dir=Path.Combine(root,"shared",name);
                if(!Directory.Exists(dir))return "";
                return Directory.EnumerateDirectories(dir)
                    .Where(d=>CompatibleVersion(Path.GetFileName(d))&&File.Exists(Path.Combine(d,marker)))
                    .Select(d=>Version.Parse(Path.GetFileName(d))).OrderByDescending(v=>v).Select(v=>v.ToString()).FirstOrDefault()??"";
            }catch(Exception){return "";}
        }
        internal static Prerequisites Detect(string root){
            if(String.IsNullOrEmpty(root)||!File.Exists(Path.Combine(root,"dotnet.exe"))||
               Framework(root,"Microsoft.NETCore.App","System.Private.CoreLib.dll")=="")return new Prerequisites("","");
            return new Prerequisites(Framework(root,"Microsoft.WindowsDesktop.App","PresentationFramework.dll"),
                Framework(root,"Microsoft.AspNetCore.App","Microsoft.AspNetCore.dll"));
        }
        internal static Prerequisites Scan(){
            var roots=new List<string>{Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),Environment.GetEnvironmentVariable("DOTNET_ROOT")};
            foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64}){
                try{
                    using(var registry=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
                    using(var key=registry.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64")){
                        if(key!=null)roots.Add(key.GetValue("InstallLocation") as string);
                    }
                }catch(Exception){}
            }
            var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            roots.Add(Path.Combine(programFiles,"dotnet","x64"));
            roots.Add(Path.Combine(programFiles,"dotnet"));
            var result=new Prerequisites("","");
            foreach(var root in roots){
                if(string.IsNullOrWhiteSpace(root)||root.Length<3||root[1]!=':'||root[2]!='\\')continue;
                var item=Detect(root);
                if(item.Ready)return item;
                if(item.DesktopBuild!=""||item.WebBuild!="")result=item;
            }
            return result;
        }
        internal static ProcessStartInfo Install(string package){
            if(package!=Desktop&&package!=Web)throw new InvalidOperationException("Unknown runtime.");
            return new ProcessStartInfo(WinGet,"install --id "+package+" --exact --source winget --architecture x64 --no-upgrade"){
                WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false
            };
        }
        internal static ProcessStartInfo Launch(bool setup){
            return new ProcessStartInfo(Path.Combine(Base,"RelayDesk.exe"),setup?"--install-page":""){WorkingDirectory=Base,UseShellExecute=false};
        }
    }

    internal sealed class StartWindow:Form{
        static readonly Color Dark=Color.FromArgb(17,17,17),PanelTone=Color.FromArgb(33,33,33),
            Mint=Color.FromArgb(247,247,247),Ink=Color.FromArgb(244,244,244),Soft=Color.FromArgb(188,188,188),Gold=Color.FromArgb(222,222,222);
        readonly Button desktop,web,launch,setup,refresh,manual;
        readonly Label desktopState,webState,message;
        readonly List<Panel> rows=new List<Panel>();
        readonly Timer timer=new Timer();
        readonly bool testing;
        Process pending;
        internal bool CanLaunch{get{return launch.Enabled&&setup.Enabled;}}
        internal bool NeedsDesktop{get{return desktop.Visible||desktop.Text=="Install";}}
        internal StartWindow(bool test){
            testing=test;
            Text="RelayDesk setup";
            BackColor=Dark;ForeColor=Ink;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(648,482);
            TextAt("RELAYDESK     /     WINDOWS x64",22,24,570,22,Mint,9,true);
            TextAt("Set up RelayDesk",19,51,587,42,Ink,21,true);
            TextAt("Check both Microsoft runtimes, then open the app or install a Start menu shortcut.",22,96,613,30,Soft,10,false);
            PanelAt(143);PanelAt(222);
            TextAt(Prerequisites.DesktopName,39,153,355,23,Ink,11,true);
            TextAt(Prerequisites.WebName,39,232,355,23,Ink,11,true);
            desktopState=TextAt("",39,179,374,23,Soft,9,false);
            webState=TextAt("",39,258,374,23,Soft,9,false);
            desktop=ButtonAt("Install",475,158,130,true,delegate{Install(Prerequisites.Desktop);});
            web=ButtonAt("Install",475,237,130,true,delegate{Install(Prerequisites.Web);});
            manual=ButtonAt("Microsoft downloads",22,307,189,false,delegate{OpenDownloads();});
            refresh=ButtonAt("Refresh",220,307,107,false,delegate{Recheck("");});
            message=TextAt("",22,357,611,59,Soft,10,false);
            setup=ButtonAt("Install for this user",274,421,173,false,delegate{StartDesk(true);});
            launch=ButtonAt("Open RelayDesk",456,421,169,true,delegate{StartDesk(false);});
            AcceptButton=launch;
            timer.Interval=800;timer.Tick+=delegate{FinishInstall();};
            FormClosed+=delegate{timer.Dispose();if(pending!=null)pending.Dispose();};
            Recheck("");
        }
        void PanelAt(int top){
            var panel=new Panel{Left=22,Top=top,Width=603,Height=69,BackColor=PanelTone};
            rows.Add(panel);Controls.Add(panel);
        }
        void Place(Control c){
            foreach(Panel row in rows){
                if(!row.Bounds.Contains(c.Location))continue;
                c.Location=new Point(c.Left-row.Left,c.Top-row.Top);
                row.Controls.Add(c);return;
            }
            Controls.Add(c);
        }
        Label TextAt(string title,int x,int y,int width,int height,Color colour,float size,bool bold){
            var l=new Label{Text=title,AutoSize=false,UseMnemonic=false,ForeColor=colour,BackColor=(y>140&&y<292)?PanelTone:Dark,
                Location=new Point(x,y),Size=new Size(width,height),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            Place(l);return l;
        }
        Button ButtonAt(string title,int x,int y,int width,bool primary,Action clicked){
            var b=new Button{Text=title,Font=new Font("Segoe UI",10,FontStyle.Bold),Location=new Point(x,y),
                Size=new Size(width,39),FlatStyle=FlatStyle.Flat,ForeColor=primary?Dark:Ink,BackColor=primary?Mint:Color.FromArgb(58,58,58),
                Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
            b.FlatAppearance.BorderSize=0;
            b.Click+=delegate{
                if(testing)return;
                try{clicked();}catch(Exception e){SetMessage(e.Message,true);}
            };
            Place(b);return b;
        }
        void SetMessage(string value,bool warn){message.Text=value;message.ForeColor=warn?Gold:Soft;}
        void Recheck(string detail){
            Display(Prerequisites.Scan(),Prerequisites.Complete(Prerequisites.Base),File.Exists(Prerequisites.WinGet),detail);
        }
        internal void Display(Prerequisites state,bool files,bool winget,string detail){
            bool waiting=pending!=null;
            foreach(bool isDesktop in new[]{true,false}){
                var button=isDesktop?desktop:web;
                var label=isDesktop?desktopState:webState;
                string version=isDesktop?state.DesktopBuild:state.WebBuild;
                bool found=version!="";
                label.Text=found?"Installed     "+version+"     x64":"Required     x64";
                label.ForeColor=found?Mint:Gold;
                button.Visible=!found;button.Enabled=files&&!waiting;
                button.Text=winget?"Install":"Get runtime";
            }
            refresh.Enabled=manual.Enabled=!waiting;
            setup.Enabled=launch.Enabled=files&&state.Ready&&!waiting;
            setup.BackColor=launch.Enabled?Color.FromArgb(58,58,58):Color.FromArgb(130,130,130);
            launch.BackColor=launch.Enabled?Mint:Color.FromArgb(130,130,130);
            if(!files)SetMessage("Extract the full ZIP first. Keep this launcher beside RelayDesk.exe, its DLL and both JSON files.",true);
            else if(detail!="")SetMessage(detail,!waiting);
            else if(state.Ready)SetMessage("Ready to open. Install for this user opens the app’s Install page for review. Close any earlier version first.",false);
            else if(winget)SetMessage("Select Install to review each missing runtime. Windows may ask for permission. Use Microsoft downloads for manual setup.",false);
            else SetMessage("Open Microsoft downloads, install the missing Windows x64 runtimes under Run apps and select Refresh.",false);
        }
        void OpenDownloads(){
            using(var browser=Process.Start(new ProcessStartInfo(Prerequisites.Download){UseShellExecute=true})){}
        }
        void Install(string package){
            if(pending!=null)return;
            if(!File.Exists(Prerequisites.WinGet)){OpenDownloads();return;}
            var psi=Prerequisites.Install(package);
            var prompt="Install "+(package==Prerequisites.Desktop?Prerequisites.DesktopName:Prerequisites.WebName)+
                " for Windows x64 using Windows Package Manager?\r\n\r\nPackage   "+package+
                "\r\nSource     winget\r\n\r\nThe Microsoft installer may require administrator permission. Follow any prompts in its window.";
            if(MessageBox.Show(this,prompt,"Review runtime installation",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            pending=Process.Start(psi);
            if(pending==null)throw new InvalidOperationException("Could not start WinGet. Try Microsoft downloads.");
            timer.Start();Recheck("Waiting for Windows Package Manager. Closing this window does not cancel the installation.");
        }
        void FinishInstall(){
            if(pending==null||!pending.HasExited)return;
            timer.Stop();
            int code=pending.ExitCode;pending.Dispose();pending=null;
            Recheck(code==0?"":"WinGet returned 0x"+code.ToString("X8")+". Check the runtime list. If a runtime is still missing, try Microsoft downloads and refresh.");
        }
        void StartDesk(bool install){
            Recheck("");if(!CanLaunch)return;
            using(var app=Process.Start(Prerequisites.Launch(install))){
                if(app==null)throw new InvalidOperationException("Windows could not launch RelayDesk.");
            }
            Close();
        }
    }

    internal static class Entry{
        static void Check(bool valid,string label,List<string> results){
            if(!valid)throw new InvalidDataException(label);
            results.Add("PASS   "+label);
        }
        static void Touch(string folder,string relative){
            var path=Path.Combine(folder,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path,new byte[0]);
        }
        static void Test(List<string> log){
            var scratch=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"launcher-fixture-"+Guid.NewGuid().ToString("N"))).FullName;
            try{
                Check(!Prerequisites.Complete(scratch),"Reject incomplete app bundle",log);
                foreach(string name in Prerequisites.Required)Touch(scratch,name);
                Check(Prerequisites.Complete(scratch),"Recognise full portable bundle",log);
                Check(!Prerequisites.CompatibleVersion("11.0.0-preview.1")&&!Prerequisites.CompatibleVersion("12.0.0")&&Prerequisites.CompatibleVersion("11.0.3"),"Require compatible release runtime",log);
                Touch(scratch,"dotnet.exe");
                Touch(scratch,@"shared\Microsoft.NETCore.App\11.0.0\System.Private.CoreLib.dll");
                Touch(scratch,@"shared\Microsoft.WindowsDesktop.App\11.0.1\PresentationFramework.dll");
                Check(!Prerequisites.Detect(scratch).Ready,"Require both desktop and ASP.NET runtimes",log);
                Touch(scratch,@"shared\Microsoft.AspNetCore.App\11.0.2\Microsoft.AspNetCore.dll");
                var installed=Prerequisites.Detect(scratch);
                Check(installed.Ready,"Recognise complete x64 layout",log);
                foreach(var name in new[]{Prerequisites.Desktop,Prerequisites.Web})
                    Check(Prerequisites.Install(name).Arguments=="install --id "+name+" --exact --source winget --architecture x64 --no-upgrade","Exact reviewed package "+name,log);
                bool denied=false;try{Prerequisites.Install("Other");}catch(InvalidOperationException){denied=true;}
                Check(denied,"Reject arbitrary packages",log);
                Check(Prerequisites.Launch(false).Arguments==""&&Prerequisites.Launch(true).Arguments=="--install-page","Fixed portable and install actions",log);
                using(var win=new StartWindow(true)){
                    win.Display(new Prerequisites("",""),true,true,"");
                    Check(!win.CanLaunch&&win.NeedsDesktop,"Disable launch before dependencies are ready",log);
                    win.Display(installed,true,true,"");
                    Check(win.CanLaunch,"Enable launch after successful detection",log);
                    win.Display(installed,false,true,"");
                    Check(!win.CanLaunch,"Disable launch when packaging files are missing",log);
                }
                log.Add("Host runtime detection    "+(Prerequisites.Scan().Ready?"Both found":"Incomplete"));
                log.Add("Complete");
            }finally{
                if(Path.GetDirectoryName(scratch)==Environment.CurrentDirectory&&Path.GetFileName(scratch).StartsWith("launcher-fixture-",StringComparison.Ordinal))
                    Directory.Delete(scratch,true);
            }
        }
        [STAThread]
        static int Main(string[] args){
            bool test=args.Length==1&&args[0]=="--self-test";
            var log=new List<string>();
            try{
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if(test){Test(log);return 0;}
                Application.Run(new StartWindow(false));return 0;
            }catch(Exception ex){
                if(test)log.Add("FAIL   "+ex.Message);
                else MessageBox.Show(ex.Message,"RelayDesk setup",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }finally{
                if(test)File.WriteAllLines("setup-results.txt",log);
            }
        }
    }
}

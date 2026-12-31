using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using System.Collections.Generic;

internal class RelayExport:Form{
    static readonly string[] Platforms={"Visual Studio","Office","Photoshop","GitHub","OBS Studio","Discord"};
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    static string Line(string s){
        return new string((s??"").Select(c=>Char.IsControl(c)?' ':c).ToArray()).Trim();
    }
    internal static byte[] Pack(string app,string title,string summary,string[] items){
        title=Line(title);summary=Line(summary);items=items.Select(Line).Where(s=>s.Length>0).ToArray();
        if(!Platforms.Contains(app)||title.Length<1||title.Length>128||summary.Length<1||summary.Length>10000||
             items.Length>500||items.Any(i=>i.Length>2000))throw new InvalidDataException("Check the title, summary and item lengths. Each item is limited to 2,000 characters.");
        var data=Utf8.GetBytes(Json.Serialize(new{app,title,summary,items}));
        if(data.Length>200000)throw new InvalidDataException("Trim this selection below 200,000 encoded bytes.");
        return data;
    }
    static string SmallFile(string root,string path){
        var full=Path.GetFullPath(Path.Combine(root,path));
        if(!full.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("Invalid local metadata path.");
        string sub=root;
        foreach(string part in path.Split('\\','/')){
            if(part==""||part.StartsWith(".")||part.EndsWith(".")||part.EndsWith(" ")||part.Contains(":"))throw new IOException("Unsupported metadata path.");
            sub=Path.Combine(sub,part);
            if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked metadata is excluded.");
        }
        using(var input=File.OpenRead(full)){
            if(input.Length>1024)throw new IOException("Unsupported metadata size.");
            using(var reader=new StreamReader(input,Utf8))return reader.ReadToEnd().Trim();
        }
    }
    internal static string[] Repository(string folder){
        if(!Regex.IsMatch(folder,@"^[a-zA-Z]:\\")||new DriveInfo(Path.GetPathRoot(folder)).DriveType!=DriveType.Fixed)
            throw new IOException("Choose a local repository on a fixed drive.");
        string root=Path.Combine(Path.GetFullPath(folder),".git");
        for(var parent=new DirectoryInfo(root);parent!=null;parent=parent.Parent)
            if(!parent.Exists||(parent.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Select a repository with an ordinary .git directory.");
        string head=SmallFile(root,"HEAD");var list=new List<string>();
        if(head.StartsWith("ref: refs/heads/",StringComparison.Ordinal)){
            string reference=head.Substring(5);
            list.Add("Branch    "+reference.Substring(11));
            try{head=SmallFile(root,reference);}catch(FileNotFoundException){head="";}catch(DirectoryNotFoundException){head="";}
        }
        if(Regex.IsMatch(head,"^(?:[a-fA-F0-9]{40}|[a-fA-F0-9]{64})$"))list.Add("Commit    "+head);
        if(list.Count==0)throw new IOException("No supported branch or commit was found.");
        return list.ToArray();
    }
    readonly ComboBox app=new ComboBox(),office=new ComboBox();
    readonly TextBox title=new TextBox(),summary=new TextBox(),lines=new TextBox();
    readonly Label note=new Label();
    readonly Button read=new Button();
    static readonly Color PanelColour=Color.FromArgb(23,47,46),Ink=Color.FromArgb(236,248,242),Mint=Color.FromArgb(131,234,195);
    void Place(Control c,int x,int y,int w,int h,string label){
        c.SetBounds(x,y,w,h);c.ForeColor=Ink;c.BackColor=c is Label?BackColor:PanelColour;
        c.Text=label;Controls.Add(c);
    }
    void Warn(Exception e){note.Text=e.Message;note.ForeColor=Color.LightSalmon;}
    void RefreshMode(){
        title.Clear();summary.Clear();lines.Clear();string which=(string)app.SelectedItem;
        office.Visible=which=="Office";read.Visible=which=="Office"||which=="GitHub";
        read.Text=which=="Office"?"Read selection":"Choose repository";
        note.ForeColor=Mint;
        note.Text=which=="Discord"?"Paste only the messages you choose to share. No Discord connection is used.":
            which=="Office"?"Select text in Word or PowerPoint, or one cell in Excel. Click Read selection for a preview.":
            which=="GitHub"?"Choose a local clone. Only the branch name and loose commit reference are read.":
            "Enter the details you want to export. Review every field before saving.";
    }
    void ReadSelection(){
        try{
            if((string)app.SelectedItem=="GitHub"){
                using(var d=new FolderBrowserDialog()){
                    if(d.ShowDialog(this)!=DialogResult.OK)return;
                    var data=Repository(d.SelectedPath);
                    title.Text=Path.GetFileName(d.SelectedPath);summary.Text="Local Git checkout";lines.Lines=data;
                }
            }else if((string)app.SelectedItem=="Office"){
                string kind=(string)office.SelectedItem;
                dynamic tool=Marshal.GetActiveObject(kind+".Application");
                string text="",name="";
                if(kind=="Word"){text=tool.Selection.Text;name=tool.ActiveDocument.Name;}
                else if(kind=="PowerPoint"){text=tool.ActiveWindow.Selection.TextRange.Text;name=tool.ActivePresentation.Name;}
                else{
                    if((double)tool.Selection.CountLarge!=1)throw new InvalidOperationException("Select one Excel cell.");
                    text=Convert.ToString(tool.Selection.Text);name=tool.ActiveWorkbook.Name;
                }
                if(string.IsNullOrWhiteSpace(text)||text.Length>10000)throw new InvalidOperationException("Select between 1 and 10,000 characters.");
                title.Text=name;summary.Text=kind+" selection";lines.Lines=text.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            }
            note.ForeColor=Mint;note.Text="Review the preview. Remove private content before saving.";
        }catch(Exception e){Warn(e);}
    }
    void Save(){
        try{
            var bytes=Pack((string)app.SelectedItem,title.Text,summary.Text,lines.Lines);
            using(var d=new SaveFileDialog{Filter="RelayDesk export|*.relay.json",FileName="selection.relay.json",AddExtension=false}){
                if(d.ShowDialog(this)!=DialogResult.OK)return;
                var file=d.FileName.EndsWith(".relay.json",StringComparison.OrdinalIgnoreCase)?d.FileName:d.FileName+".relay.json";
                using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(bytes,0,bytes.Length);
                note.ForeColor=Mint;note.Text="Saved a new export. Import it in RelayDesk when ready.";
            }
        }catch(Exception ex){Warn(ex);}
    }
    RelayExport(string[] args){
        Text="RelayDesk    /    Local context export";ClientSize=new Size(654,562);FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.FromArgb(13,29,30);Font=new Font("Segoe UI",10);
        app.DropDownStyle=office.DropDownStyle=ComboBoxStyle.DropDownList;
        Place(app,22,18,225,34,"");app.Items.AddRange(Platforms);
        Place(office,266,18,153,34,"");office.Items.AddRange(new[]{"Word","Excel","PowerPoint"});office.SelectedIndex=0;
        Place(read,445,16,184,34,"Read selection");read.FlatStyle=FlatStyle.Flat;read.Click+=delegate{ReadSelection();};
        Place(note,22,62,604,49,"");
        Place(new Label(),22,111,604,21,"Title   /   up to 128 characters");Place(title,22,135,605,27,"");
        Place(new Label(),22,172,604,21,"Summary");summary.Multiline=true;summary.ScrollBars=ScrollBars.Vertical;Place(summary,22,196,605,69,"");
        Place(new Label(),22,275,604,21,"Items   /   one per line, up to 500");lines.Multiline=true;lines.ScrollBars=ScrollBars.Vertical;Place(lines,22,299,605,188,"");
        var save=new Button();Place(save,414,504,213,39,"Save new .relay.json");save.BackColor=Mint;save.ForeColor=BackColor;
        save.FlatStyle=FlatStyle.Flat;save.Click+=delegate{Save();};
        Place(new Label(),22,514,377,37,"Local files only. No automatic posting or uploads.");
        app.SelectedIndexChanged+=delegate{RefreshMode();};app.SelectedIndex=0;
        if(args.Length==3&&args[0]=="--vs"){
            title.Text=Path.GetFileName(args[1]);summary.Text="Visual Studio selection";lines.Text=Path.GetFileName(args[2]);
        }
    }
    static int Test(){
        var logs=new List<string>();
        foreach(string value in Platforms){
            var bytes=Pack(value,"Example","Review these",new[]{"Text with \"quotes\"","One\\two"});
            var parsed=Json.Deserialize<Dictionary<string,object>>(Utf8.GetString(bytes));
            if(parsed["app"].ToString()!=value||parsed.Count!=4)throw new Exception("Invalid schema.");
            logs.Add("PASS    "+value+" round trip");
        }
        bool limited=false;try{Pack("Office","Example","Too big",Enumerable.Repeat(new string('x',1500),200).ToArray());}catch(InvalidDataException){limited=true;}
        if(!limited)throw new Exception("Oversized export accepted.");logs.Add("PASS    Encoded byte limit");
        string baseDir=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"fixture-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            Directory.CreateDirectory(Path.Combine(baseDir,@".git\refs\heads"));
            File.WriteAllText(Path.Combine(baseDir,@".git\HEAD"),"ref: refs/heads/main");
            File.WriteAllText(Path.Combine(baseDir,@".git\refs\heads\main"),new string('a',40));
            if(Repository(baseDir)[0]!="Branch    main")throw new Exception("Invalid branch reference.");
            logs.Add("PASS    Synthetic local branch metadata");
        }finally{if(Path.GetDirectoryName(baseDir)==Environment.CurrentDirectory&&Path.GetFileName(baseDir).StartsWith("fixture-"))Directory.Delete(baseDir,true);}
        File.WriteAllLines("export-tests.txt",logs);return 0;
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==1&&args[0]=="--self-test"){
            try{return Test();}catch(Exception e){File.WriteAllText("export-tests.txt",e.ToString());return 1;}
        }
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new RelayExport(args));return 0;
    }
}

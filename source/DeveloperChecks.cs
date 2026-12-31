using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
namespace RelayDesk;
internal partial class Desk {
    async Task CheckDeveloper(Action<bool,string> check,Func<string,int,int,Task> render){
        if(!App.Testing)throw new InvalidOperationException();
        var temp=Directory.CreateTempSubdirectory("RelayDeveloperTests-");
        try {
            var dir=temp.CreateSubdirectory("client");
            var store=new ProjectStorage(dir.FullName,"fixture");
            var session=new DeveloperSession(store,CancellationToken.None,true);
            bool refused=false;
            try{DeveloperSession.BranchName("--force");}catch(IOException){refused=true;}
            check(refused&&DeveloperSession.Unsafe("api_key = example")&&!DeveloperSession.Unsafe("A new window"),"Developer · reject option injection and flag potential secrets");
            File.WriteAllText(Path.Combine(dir.FullName,"Client.csproj"),"<Project/>");
            refused=false;
            try{session.ProjectFile(@"..\Other.csproj");}catch(IOException){refused=true;}
            check(refused&&File.Exists(session.ProjectFile("Client.csproj")),"Developer · restrict build inputs to project files");
            var results=Path.Combine(temp.FullName,"results.trx");
            void TestReport(int n)=>File.WriteAllText(results,$"<TestRun><ResultSummary><Counters total='2' passed='{n}' failed='0'/></ResultSummary></TestRun>");
            TestReport(1);refused=false;
            try{DeveloperSession.Passed(results);}catch(IOException){refused=true;}
            TestReport(2);check(refused&&DeveloperSession.Passed(results)==2,"Developer · skipped tests block release, full pass unlocks packaging");
            string package=Path.Combine(temp.FullName,"bundle.zip"),local=Path.Combine(temp.FullName,"delivery.zip");
            var info=DeveloperSession.Archive(dir.FullName,package,CancellationToken.None);
            await DeveloperSession.Deploy(package,info.Digest,local,CancellationToken.None);
            refused=false;
            try{await DeveloperSession.Deploy(package,info.Digest,local,CancellationToken.None);}catch(IOException){refused=true;}
            using(var zip=ZipFile.OpenRead(local))check(refused&&zip.GetEntry("Client.csproj")!=null,"Developer · create a local ZIP without replacing existing files");
            File.AppendAllText(package,"changed");
            refused=false;
            try{await DeveloperSession.Deploy(package,info.Digest,package+".second",CancellationToken.None);}catch(IOException){refused=true;}
            check(refused&&!Path.Exists(package+".second"),"Developer · reject a changed release digest before writing");
            if(File.Exists(DeveloperSession.Git)){
                const string original="public sealed class Desktop\n{\n    public int Version => 3;\n}\n";
                await session.StageExample(original,true);
                await session.StageExample(original.Replace("3;","4;"));
                var review=await session.Review();
                check(review.CanCommit&&review.Staged.Contains("+    public int Version => 4;")&&review.Branches.Contains("main"),"Developer · inspect staged patch and branches in an isolated Git repository");
                await session.StageExample(original.Replace("3;","5;"));
                refused=false;
                try{await session.Commit(review,"Unexpected");}catch(IOException){refused=true;}
                var updated=await session.Review();
                check(refused&&updated.Head==review.Head,"Developer · reject stale Git review without changing HEAD");
                await session.Commit(updated,"Exercise release review");
                var committed=await session.Review();
                await session.NewBranch(committed,"qa/release");
                string draft=await session.Draft(committed,"main");
                check(!committed.CanCommit&&draft.Contains("Exercise release review")&&draft.Contains("Desktop.cs"),"Developer · local commit and pull request draft in scratch repository");
                await session.StageExample(original.Replace("3;","6;"));
                developerExample=await session.Review();
            }
            OpenHub("Develop");await render("DeveloperStudio",1500,1030);
            static IEnumerable<Button> ButtonsIn(DependencyObject item){
                if(item is Button button)yield return button;
                foreach(object child in LogicalTreeHelper.GetChildren(item))
                    if(child is DependencyObject nested)
                        foreach(var result in ButtonsIn(nested))yield return result;
            }
            foreach(string page in new[]{"Pull request","Release pipeline","Source control","Pull request","Release pipeline","Source control"})
                ButtonsIn(settings).Single(b=>b.Content as string==page).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(ButtonsIn(settings).Any(b=>b.Content as string is "Commit locally" or "Review repository"),"Developer · switch between source review, drafts and release pages");
        }finally{
            developerExample=null;CloseSettings();
            // Git stores immutable object files read-only on Windows.
            foreach(var file in temp.EnumerateFiles("*",SearchOption.AllDirectories))
                if(file.IsReadOnly)file.IsReadOnly=false;
            temp.Delete(true);
        }
    }
}

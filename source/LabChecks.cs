using System.IO;
using System.Text;
using System.Text.Json;
namespace RelayDesk;

internal partial class Desk{
    async Task CheckLab(Action<bool,string> check,Func<string,int,int,Task> render){
        bool Blocked(Action action){
            try{action();return false;}catch(Exception ex)when(ex is IOException or InvalidOperationException or JsonException or InvalidDataException){return true;}
        }
        var temp=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"lab-"+Guid.NewGuid().ToString("N")));
        var dir=Directory.CreateDirectory(Path.Combine(temp.FullName,"project"));
        string source=Path.Combine(dir.FullName,"inventory.json");var before="{\n  \"slots\": 6,\n  \"weightLimit\": 12\n}";
        var after="{\n  \"slots\": 12,\n  \"weightLimit\": 24,\n  \"stackable\": true\n}";
        var old=project.Files;var oldChoice=project.ActiveTrial;
        var t=new LabTrial{Objective="Double the inventory capacity and enable stacking. Preserve valid JSON.",Title="Inventory capacity",Blind=false,Conditions="stackable\n!debug"};
        try{
            project.Files=new(){Root=dir.FullName};
            File.WriteAllText(source,before);
            var store=LabStore(project,current.Id);t.SelectSource(store,"inventory.json",current.Id);
            var b=new LabCandidate{AgentId=current.Id,AgentName=current.Name,Host="Fixture",Text=after,Status="Draft"};
            var other=new LabCandidate{AgentId=project.Roster[1].Id,AgentName=project.Roster[1].Name,Host="Fixture",Text=before,Status="Draft"};
            t.Branches.AddRange([b,other]);project.Trials.Add(t);project.ActiveTrial=t.Id;
            await LabRun(project,t,b,true);await LabRun(project,t,other,true);
            check(File.ReadAllText(source)==before&&t.Valid(b)&&!t.Valid(other),"Sandbox isolates simultaneous versions and enforces acceptance terms");
            OpenHub("Sandbox");await render("SandboxReady",1500,1030);CloseSettings();
            string review=t.Key(b);b.Update("{");await LabRun(project,t,b,true);
            check(!t.Valid(b)&&Blocked(()=>t.Merge(store,b,review)),"Malformed JSON and stale candidate reviews cannot merge");
            b.Update(after);await LabRun(project,t,b,true);
            File.WriteAllText(source,before+" ");
            check(Blocked(()=>t.Merge(store,b,t.Key(b)))&&File.ReadAllText(source)==before+" ","Live source edits block stale merges");
            File.WriteAllText(source,before);
            var fixture=new ProjectStorage(dir.FullName,project.Id,Path.Combine(temp.FullName,"checkpoints"));
            check(Blocked(()=>t.Merge(fixture,b,t.Key(b))),"A copy cannot merge through a different project history");
            t.Archive=fixture.Archive;t.Merge(fixture,b,t.Key(b));
            check(File.ReadAllText(source)==after&&fixture.Versions().Count()==2&&Blocked(()=>t.Merge(fixture,b,t.Key(b))),"Single reviewed merge creates before and after checkpoints");
            check(!(await LabValidation.Check("example.xml","<a/> <b/>","",default)).ok&&
                (await LabValidation.Check("example.xml","<file><slot/></file>","slot\n!debug",default)).ok,"XML checks without external entity resolution");
            if(Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","sdk"))){
                var build=await LabValidation.Check("fixture.cs","public static class Inventory { public const int Slots = 12; }","Slots",default);
                if(!build.ok)throw new Exception(build.log);
                check(!(await LabValidation.Check("bad.cs","class Invalid { invalid }","",default)).ok,"Standalone C# compiler accepts valid source and rejects broken source without execution");
            }
            string packet="""{"app":"Blender","title":"Inventory icons","summary":"3 props","items":["Potion","Pouch","Key"]}""";
            check(BridgePacket.Read(Encoding.UTF8.GetBytes(packet)).Preview().Contains("Pouch"),"Bridge export preview");
            check(Blocked(()=>BridgePacket.Read([1,2]))&&Blocked(()=>BridgePacket.Read(new byte[200001]))&&
                Blocked(()=>BridgePacket.Read(Encoding.UTF8.GetBytes(packet.Replace("\"items\"","\"action\":\"execute\",\"items\"")))),"Oversized, malformed and unexpected bridge data rejected");
            var space=State.Fresh().ActiveProject;var sample=space.Tasks[0];
            sample.Entries.AddRange([new(){Text="Review project files for bugs"},new(){Text="Review project files for bugs today"}]);
            space.Observations.Add(sample.Id+"|0");space.Observations.Add(sample.Id+"|0");
            check(RepeatedRequests(space).Count==0,"Multiple agent replies do not count as repeated user actions");
            space.Observations.Add(sample.Id+"|1");
            check(RepeatedRequests(space).Single().count==2,"Pattern suggestion requires distinct requests");
        }finally{
            project.Trials.Remove(t);project.ActiveTrial=oldChoice;project.Files=old;
            if(temp.Parent?.FullName==Environment.CurrentDirectory&&temp.Name.StartsWith("lab-")&&temp.Name.Length==36)temp.Delete(true);
        }
    }
}

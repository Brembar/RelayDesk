using System.IO;
using System.Text;
using System.Text.Json;
namespace RelayDesk;
internal partial class Desk{
    async Task CheckSharing(Action<bool,string> check){
        var scratch=Directory.CreateTempSubdirectory("RelayDesk-Team-");
        try{
            await Task.Run(()=>{
                bool Refused(Action attempt){
                    try{attempt();return false;}catch(Exception ex)when(ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException or IOException){return true;}
                }
                var test=State.Fresh();var first=test.ActiveProject;
                const string pass="Synthetic room 3091.";
                var job=first.Tasks[0];job.Name="Bake tests";job.Brief="Verify the metallic channel";
                job.Draft="Private prompt";job.Entries.Add(new Entry{Text="Private discussion"});
                var post=TeamPost.Card("Mira",job);
                using var room=TeamRoom.Connect(scratch.FullName,pass,true);
                room.Publish(post);
                check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(scratch.FullName,post.Id+".rdpost"))).Contains(job.Brief)&&
                    Refused(()=>TeamRoom.Connect(scratch.FullName,"Another password",false)),"Team folder encryption and incorrect passphrase rejection");
                using var peer=TeamRoom.Connect(scratch.FullName,pass,false);
                var received=peer.ReadPosts().posts.Single();
                check(received==post&&!JsonSerializer.Serialize(received).Contains("Private"),"Team sync excludes conversations and drafts");
                var local=received.Apply(first,first.Roster[0].Id,false);
                var revision=TeamPost.New("Pax","Task",job.Name,"Check UVs","Review","Bug",received);
                revision.Apply(first,first.Roster[0].Id,true);
                var next=TeamPost.New("Pax","Task",job.Name,"Check scale","Done","Bug",revision);
                local.Brief="Different local edit";
                check(!next.CanApply(first)&&Refused(()=>next.Apply(first,first.Roster[0].Id,true))&&
                    next.Apply(first,first.Roster[0].Id,false)!=local&&local.Brief=="Different local edit"&&local.Stage=="Review","Team revision merge and conflict preservation");
                var listing=TeamPost.AgentPost("Mira",first.Roster[0]);
                listing.Recruit(first,test.Profiles[0]);
                var agent=first.Roster[^1];
                check(!agent.CloudAllowed&&!agent.DesktopAllowed&&!agent.TerminalAllowed&&!agent.FilesAllowed&&!agent.InTeam&&agent.Name!=first.Roster[0].Name,"Agent market imports with fresh identity and permissions off");
                var note=TeamPost.New("Pax","Note","Review","Looks good",parent:post);
                peer.Publish(note);
                var bundle=Path.Combine(scratch.FullName,"board.rdboard");
                TeamRoom.Export(bundle,pass,room.ReadPosts().posts);
                var imported=TeamRoom.Import(bundle,pass);
                check(imported.Count==2&&imported.All(i=>i.Thread==post.Thread),"Encrypted copy preserves peer discussion and thread IDs");
                var path=Path.Combine(scratch.FullName,note.Id+".rdpost");
                var data=File.ReadAllBytes(path);data[^1]^=1;File.WriteAllBytes(path,data);
                check(room.ReadPosts() is {skipped:1,posts.Count:1},"Team folder skips altered records");
                var form=DeskExtension.Parse(DeskExtension.Review.Encode());
                var output=form.Render(new Dictionary<string,string>{{"first","{{second}}"},{"second","Other"},{"criteria","Cost"}});
                check(output.Contains("{{second}}")&&output.Contains("Other")&&output.Contains("Cost"),"Extension substitution is single pass");
                check(Refused(()=>DeskExtension.Parse(form.Encode().Insert(1,"\"command\":\"unexpected\",")))&&
                    Refused(()=>(form with{Template="{{unknown}}"}).Validate())&&Refused(()=>(form with{Output="Script"}).Validate()),"Unknown extension actions and fields rejected");
            });
        }finally{scratch.Delete(true);}
    }
}

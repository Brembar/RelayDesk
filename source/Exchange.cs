using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static RelayDesk.View;

namespace RelayDesk;
internal partial class Desk {
    private int exchangeSection;
    private void SkillForm(Recipe? existing,string text){
        var p=project;
        var name=Input(existing?.Name??"");name.MaxLength=60;
        var body=Input(existing?.Body??text,215);body.MaxLength=24000;
        var error=T("",12,Gold);
        Dialog(existing==null?"Create skill":"Edit skill",Stack(Label("Name"),name,Label("Reusable instructions").M(0,12,0,7),body,
            T("Remove secrets and task-specific data before saving. A skill opens an editable draft.",12,Soft).M(0,9),error.M(0,8)),()=>{
                string title=name.Text.Trim(),content=body.Text.Trim();
                if(!ExchangePack.Clean(title,60,false)||!ExchangePack.Clean(content,24000,true)){
                    error.Text="Enter a short name and 1–24,000 characters of plain text.";return false;
                }
                if(p.Skills.Any(x=>x!=existing&&title.Equals(x.Name,StringComparison.OrdinalIgnoreCase))){
                    error.Text="A skill with this name already exists.";return false;
                }
                var item=existing??new Recipe();
                if(existing==null)p.Skills.Add(item);
                item.Name=title;item.Body=content;
                Log(p,"Saved skill   /   "+title);Save();exchangeSection=1;OpenHub("Exchange");return true;
            });
    }
    private void DraftSkill(Recipe item){
        var task=new Job{Name=item.Name,Active=current.Id,Draft=item.Body};
        project.Tasks.Insert(0,task);find.Text="";Select(task);
    }
    private static string PackCount(ExchangePack pack)=>string.Join("   ·   ",new[]{
        pack.Agents.Count==0?"":pack.Agents.Count+" agent"+(pack.Agents.Count==1?"":"s"),
        pack.Skills.Count==0?"":pack.Skills.Count+" skill"+(pack.Skills.Count==1?"":"s"),
        pack.Agents.Count==0?"":pack.Mode
    }.Where(x=>x!=""));
    private FrameworkElement ExchangePage(){
        var p=project;
        var container=Stack();
        var catalogue=ExchangePack.Catalogue();
        void Review(ExchangePack pack,bool export){
            pack.Validate();
            var details=Stack();
            foreach(var person in pack.Agents){
                string credit=person.Manager<0?"":"   /   Reports to "+pack.Agents[person.Manager].Name;
                details.Children.Add(T(person.Name+credit,14,Mint,true,5));
                details.Children.Add(T(person.Role,13,Ink,false,16));
            }
            foreach(var item in pack.Skills){
                details.Children.Add(T(item.Name,14,Blue,true,5));
                details.Children.Add(T(item.Body,13,Ink,false,16));
            }
            var preview=Scroll(details);preview.MaxHeight=300;
            var upper=Dock(T(pack.Name,21,Ink,true),right:B("Back to Exchange",Draw,"soft"));
            var heading=Stack(upper,T(PackCount(pack),13,Soft).M(0,5,0,12),
                T(export?"Review the text for secrets. Only these instructions, names, reporting links and workflow settings are included.":"Read every instruction before importing. Imported text can influence future replies. No tasks run during import.",13,Gold,false,14),
                Box(preview,"102022",13,11,Line));
            var actions=Stack();
            if(export){
                actions.Children.Add(B("Save JSON pack…",()=>Guard(()=>{
                    var text=pack.Encode();
                    var dialog=new SaveFileDialog{Filter="RelayDesk pack|*.json",DefaultExt=".json",AddExtension=true,FileName="RelayDesk-pack.json",OverwritePrompt=true};
                    if(dialog.ShowDialog(this)!=true)return;
                    File.WriteAllText(dialog.FileName,text);
                    Draw();
                }),"main"));
            }else{
                var host=Pick(state.Profiles,state.Profiles.FirstOrDefault(HardwareConfig.IsLocal)??state.Profiles[0]);
                var join=Pick(new[]{"Leave out of Team","Join current Team"},"Leave out of Team");
                string use="Use "+pack.Mode+(pack.Verify?" with verification":" without verification");
                var workflow=Pick(new[]{"Keep project settings",use},"Keep project settings");
                if(pack.Agents.Count>0){
                    actions.Children.Add(HardwareFields(("Connection",host),("New agents",join),("Team workflow",workflow)));
                    actions.Children.Add(T("New agents start without cloud, desktop, file or terminal access. Change permissions in Settings. Team mode applies to the whole project.",12,Soft).M(0,8,0,7));
                }
                actions.Children.Add(T("Any matching names will get a number. Existing items stay unchanged.",12,Soft).M(0,4,0,10));
                actions.Children.Add(B("Add to "+p.Name,()=>Guard(()=>{
                    if(p!=project)throw new InvalidOperationException("Reopen the pack in the intended project.");
                    if(p.Tasks.Any(x=>x.Running!=null)&&pack.Agents.Count>0)
                        throw new InvalidOperationException("Finish the current team run before adding agents.");
                    pack.AddTo(p,(Profile)host.SelectedItem,join.SelectedIndex==1,workflow.SelectedIndex==1);
                    Log(p,"Imported   /   "+pack.Name);Save();Refresh();
                    exchangeSection=pack.Agents.Count>0?2:1;OpenHub("Exchange");
                }),"main"));
            }
            container.Children.Clear();container.Children.Add(heading);container.Children.Add(actions.M(0,16));
        }
        void Inspect(ExchangePack pack,bool export=false)=>Guard(()=>Review(pack,export));
        void ImportFile(){
            try{
                var open=new OpenFileDialog{Filter="RelayDesk pack|*.json",CheckFileExists=true};
                if(open.ShowDialog(this)!=true)return;
                using var file=File.OpenRead(open.FileName);
                if(file.Length>ExchangePack.MaxBytes)throw new InvalidDataException("Select a JSON pack of 2 MB or less.");
                using var reader=new StreamReader(file,new System.Text.UTF8Encoding(false,true));
                Review(ExchangePack.Decode(reader.ReadToEnd()),false);
            }catch(JsonException){Alert("The file is invalid or includes fields outside the RelayDesk pack format.");}
            catch(Exception ex){Alert(ex.Message);}
        }
        void Draw(){
            container.Children.Clear();
            var actions=Row(B("Import JSON",ImportFile,"soft"),B("Export project pack",()=>Inspect(ExchangePack.FromProject(p,p.Roster,p.Skills,p.Name),true),"soft").M(7));
            container.Children.Add(Dock(T("Exchange",22,Ink,true),right:actions));
            container.Children.Add(T("Browse local templates. Share agents, workflows and skills as reviewable JSON files.",13,Soft).M(0,8,0,17));
            var nav=new WrapPanel();string[] labels=["Catalogue","Skills  ·  "+p.Skills.Count,"Agents  ·  "+p.Roster.Count];
            for(int i=0;i<labels.Length;i++){
                int n=i;nav.Children.Add(B(labels[n],()=>{exchangeSection=n;Draw();},n==exchangeSection?"active":"").M(0,0,5));
            }
            container.Children.Add(Dock(nav,right:B("+  Skill",()=>SkillForm(null,""),"main")).M(0,0,0,16));
            var filter=Input("");
            var list=Stack();
            bool Match(string s)=>s.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase);
            void Cards(){
                list.Children.Clear();
                void Card(string title,string tag,string preview,FrameworkElement controls){
                    var info=Stack(T(title,15,Ink,true,4),T(tag,12,Mint));
                    var description=T(preview,13,Soft);description.MaxHeight=62;description.TextTrimming=TextTrimming.CharacterEllipsis;
                    var inner=Stack(Dock(info,right:controls.M(10)),description.M(0,9));
                    list.Children.Add(Box(inner,"132829",15,12,Line).M(0,0,0,10));
                }
                switch(exchangeSection){
                    case 0:
                        foreach(var pack in catalogue.Where(c=>Match(c.Name+" "+string.Join(" ",c.Skills.Select(s=>s.Name))+" "+string.Join(" ",c.Agents.Select(a=>a.Name))))){
                            string roles=string.Join("   ·   ",pack.Agents.Select(a=>a.Name));
                            Card(pack.Name,PackCount(pack),roles==""?string.Join("   ·   ",pack.Skills.Select(s=>s.Name)):roles,
                                B("Review pack",()=>Inspect(pack),"soft"));
                        }
                        break;
                    case 1:
                        foreach(var item in p.Skills.Where(x=>Match(x.Name+" "+x.Body))){
                            var controls=Row(B("New draft",()=>DraftSkill(item),"soft"),Icon("\uE70F","Edit",()=>SkillForm(item,item.Body)),
                                Icon("\uE72D","Export",()=>Inspect(ExchangePack.FromProject(p,[],[item],item.Name),true)),
                                Icon("\uE74D","Remove",()=>{if(Ask("Remove the skill “"+item.Name+"”? Existing drafts will remain.")){p.Skills.Remove(item);Save();Draw();}}));
                            Card(item.Name,$"{item.Body.Length:N0} characters",item.Body,controls);
                        }
                        break;
                    case 2:
                        foreach(var a in p.Roster.Where(x=>Match(x.Name+" "+x.Role))){
                            var manager=p.Roster.FirstOrDefault(m=>m.Id==a.ManagerId);
                            string tag=state.For(a).Name+(a.InTeam?"   ·   On team":"   ·   Individual")+(manager==null?"":"   ·   Reports to "+manager.Name);
                            Card(a.Name,tag,a.Role,Row(B("Settings",()=>Settings("Agents",edit:a),"soft"),Icon("\uE72D","Export",()=>Inspect(ExchangePack.FromProject(p,[a],[],a.Name),true))));
                        }
                        break;
                }
                if(list.Children.Count==0)list.Children.Add(T(exchangeSection==1&&p.Skills.Count==0?"Save an answer from Output or add a pack to begin.":"No matches.",14,Soft));
            }
            filter.TextChanged+=(_,_)=>Cards();
            container.Children.Add(Dock(filter,left:T("Search",13,Soft).M(0,0,12)).M(0,0,0,15));container.Children.Add(list);Cards();
        }
        Draw();return container;
    }
}

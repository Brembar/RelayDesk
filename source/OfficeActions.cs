using System.Windows;
using System.Windows.Controls;
using static RelayDesk.View;
namespace RelayDesk;
internal partial class Desk{
    bool OfficeApproval(Project p,string change){
        if(p!=project||closing)return false;
        if(p.Tasks.Any(t=>t.Running!=null)||p.Missions.Any(m=>m.Run!=null)||p.Plans.Any(q=>q.Running)){
            Alert("Finish this project's active work first.");return false;
        }
        int plans=p.Plans.Count(q=>q.Enabled),shifts=p.Missions.Count(m=>m.Scheduled!=null);
        string note=plans+shifts>0?$"\n\nThis will disable {plans} scheduled task(s) and disarm {shifts} night shift(s) in this project. Review them before re-enabling.":"";
        if(!Ask(change+"\n\nFuture model requests can include this text. Keep private details out of it."+note))return false;
        foreach(var plan in p.Plans)plan.Enabled=false;
        foreach(var m in p.Missions.Where(m=>m.Scheduled!=null)){nightConsent.Remove(m);m.Scheduled=null;}
        return true;
    }

    void OfficeStyle(Project p){
        var styles=Input(string.Join("\n",p.Office.Preferences),205);
        var example=T("Example   /   Use British spelling. Explain changes in a short summary. Use four spaces for C#.",13,Soft,false,10);
        Dialog("Project preferences",Stack(T("Write one preference per line. These instructions apply to normal agent requests across this project. This setting is independent of project memory. Clear all lines to remove it.",14,Ink,false,14),
            example,styles,T("Up to 12 lines of 180 characters. Review each line before saving.",12,Soft).M(0,9)),()=>{
            List<string> lines;
            try{lines=OfficeData.ParseStyle(styles.Text);}catch(ArgumentException ex){Alert(ex.Message);return false;}
            if(lines.SequenceEqual(p.Office.Preferences))return true;
            if(!OfficeApproval(p,"Apply the reviewed style preferences to "+p.Name+"?"))return false;
            p.Office.Preferences=lines;Log(p,"Updated project preferences");Save();return true;
        });
    }
    void OfficeReview(Project p,OfficeSeat snapshot){
        var agent=snapshot.Member;var plan=snapshot.Plan;
        var specialty=Input(plan.Specialty);specialty.MaxLength=54;
        var goal=Input(plan.Goal,75);goal.MaxLength=500;
        var memory=Input(agent.Staff.Memory,125);memory.MaxLength=4800;
        var fields=Stack(T("Set a focus for matching new tasks. The development goal stays in this office.",13,Soft,false,14),Label("Specialism"),specialty);
        var tags=Buttons(new[]{"Engineering","Design","Research","General"}.Select(category=>B(category,()=>specialty.Text=category,"soft")).ToArray());
        fields.Children.Add(tags.M(0,7,0,8));fields.Children.Add(Label("Development goal"));fields.Children.Add(goal);
        var advice=snapshot.Practice();
        var practice=B("Add to draft",()=>{
            var next=(memory.Text.Trim()+"\n"+advice).Trim();
            if(memory.Text.Contains(advice,StringComparison.Ordinal))return;
            if(next.Length>4800){Alert("Shorten the existing memory first.");return;}
            memory.Text=next;
        },"soft");
        fields.Children.Add(Box(Stack(Dock(T("Coach suggestion",13,Mint,true),right:practice),
            T(advice,13,Soft).M(0,6)),"132B2D",11,9,Line).M(0,12));
        fields.Children.Add(Label("Reviewed agent memory").M(0,16,0,6));fields.Children.Add(memory);
        fields.Children.Add(T("Only the memory field is included with regular requests to this agent. Changes here also appear in People.",13,Soft).M(0,7));
        Dialog("Development   /   "+agent.Name,fields,()=>{
            if(project!=p||!p.Roster.Contains(agent))return false;
            if(specialty.Text.Any(char.IsControl)){Alert("Use one line for this specialism.");return false;}
            if(agent.Staff.Memory!=memory.Text.Trim()&&!OfficeApproval(p,"Update the reviewed memory for "+agent.Name+"?"))return false;
            try{p.Office.Review(p,agent,specialty.Text,goal.Text,memory.Text,DateTime.Now);}
            catch(ArgumentException ex){Alert(ex.Message);return false;}
            Log(p,"Updated development plan   /   "+agent.Name);Save();return true;
        });
    }

    static Job OfficeDraft(Project p,Agent a,string text){
        text=text.Trim();
        if(!p.Roster.Contains(a)||text.Length is 0 or >48000)throw new ArgumentException("Choose a member and enter a task of up to 48,000 characters.");
        var item=new Job{Name=ShortText(text.ReplaceLineEndings(" "),52),Active=a.Id,Draft=text};
        p.Tasks.Insert(0,item);return item;
    }
    void OfficeAssign(Project p,Agent selected,bool auto){
        var task=Input("",120);task.MaxLength=48000;
        var person=Pick(p.Roster,selected);var suggestion=T("",13,Mint);
        var info=T("",13,Soft);
        OfficeSeat? match=null;
        bool track=auto,updating=false;
        var use=B("Use suggestion",()=>{if(match!=null)person.SelectedItem=match.Member;},"soft");
        person.SelectionChanged+=(_,_)=>{if(!updating)track=false;if(person.SelectedItem is Agent a)info.Text=state.For(a).Name+"    /    "+(a.Staff.Available(DateTime.Now)?"On shift":"Off shift");};
        info.Text=state.For(selected).Name+"    /    "+(selected.Staff.Available(DateTime.Now)?"On shift":"Off shift");
        void Recommend(){
            string text=task.Text.Trim();use.IsEnabled=false;
            if(text==""){suggestion.Text="Enter a brief to see a suggestion.";return;}
            var category=WorkCategory(text);var now=DateTime.Now;
            match=OfficeData.Floor(p,now).Where(s=>s.CanStart(now))
                .Where(s=>HardwareConfig.IsLocal(state.For(s.Member))||(!state.Hardware.Private&&s.Member.CloudAllowed))
                .OrderByDescending(s=>s.Fit(category,text)).FirstOrDefault();
            if(match==null){suggestion.Text="No available match. You can still prepare a draft.";return;}
            use.IsEnabled=true;
            if(track){updating=true;person.SelectedItem=match.Member;updating=false;}
            int n=match.Attempts.Count(x=>x.Success&&x.Category==category);
            suggestion.Text=match.Member.Name+"    /    "+category+"\n"+n+" past replies in this category"+(match.Plan.Specialty!=""?"    ·    "+match.Plan.Specialty:"");
        }
        Recommend();task.TextChanged+=(_,_)=>Recommend();
        var form=Stack(Label("Task brief"),task,T("Suggestions use shift availability, specialism, recent results and workload. Provider availability is checked when sending.",13,Soft).M(0,9,0,12),
            Box(Dock(suggestion,right:use.M(10)),"122727",12,10,Line),Label("Assign draft to").M(0,15,0,7),person,info.M(0,7),
            T("Save opens an unsent draft for review. Usual model routing and approval rules apply.",13,Soft).M(0,16));
        Dialog(auto?"Match a task":"Assign a task",form,()=>{
            if(project!=p||person.SelectedItem is not Agent a)return false;
            try{var draft=OfficeDraft(p,a,task.Text);find.Text="";Select(draft);return true;}
            catch(ArgumentException ex){Alert(ex.Message);return false;}
        });
    }
}

using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RelayDesk;

// Only non-sensitive preferences and the identifiers of installed team templates persist.
// Contact details, event details and message contents are held separately in memory.
public sealed class ConnectData {
    public string Channel {get;set;}="Email";
    public string Blueprint {get;set;}="studio";
    public Dictionary<string,string> TeamFlows {get;set;}=[];
}

internal sealed class ConnectSession {
    public Dictionary<string,ConnectDraft> Drafts {get;}=[];
    public Dictionary<string,string> Briefs {get;}=[];
    public ConnectDraft For(string channel){
        if(!Drafts.TryGetValue(channel,out var draft))Drafts[channel]=draft=new ConnectDraft();
        return draft;
    }
}
internal sealed class ConnectDraft {
    public string To="";
    public string Title="";
    public string Body="";
    public string Location="";
    public string LocalStart=DateTime.Today.AddDays(1).AddHours(10).ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);
    public int Minutes=30;
    public readonly string EventId=Guid.NewGuid().ToString("N")+"@local.invalid";
}
internal sealed record ConnectChannel(string Name,string Hint,string Icon,string Tint,string Instructions){
    public static readonly ConnectChannel[] Channels=[
        new("Email","Default mail app","\uE715","89F0C6","One email address, for example alex@example.org"),
        new("Calendar","Calendar event","\uE787","A1C6FF","Event title"),
        new("Discord","Server channel","\uE8BD","BBA8FF","Server ID / channel ID, or a discord.com/channels link"),
        new("Slack","Workspace chat","\uE8A9","F3C486","Workspace ID / channel ID, or an app.slack.com/client link"),
        new("Teams","Direct chat","\uE716","A4B4FF","One Microsoft Teams email address"),
        new("WhatsApp","Direct chat","\uE717","83E1AC","International phone number, including country code")
    ];
    public static ConnectChannel Resolve(string name)=>Channels.FirstOrDefault(x=>x.Name==name)??Channels[0];
}

// This value describes an outbound action. It never performs I/O.
internal sealed record ConnectAction(string Channel,string Recipient,string Title,string Message,string Address,string File,string Content,string Details){
    internal static string EmailAddress(string raw){
        var value=raw.Trim(' ');
        if(value.Length>254||value.Contains("..")||!Regex.IsMatch(value,
            @"\A(?!\.)(?![^@]*\.@)[a-zA-Z0-9._+-]{1,64}@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)+\z",
            RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250)))
            throw new InvalidDataException("Enter one standard email address without a display name.");
        return value;
    }
    static string Needed(string value,string label,int limit,bool lines=false,bool optional=false){
        if(!ExchangePack.Clean(value,limit,lines,optional))
            throw new InvalidDataException($"Check {label}. Use up to {limit:N0} characters and remove hidden controls.");
        return value.Trim();
    }
    internal static bool CanExit(bool privacy,bool test,bool active)=>!privacy&&!test&&active;
    internal static ConnectAction Plan(string channel,ConnectDraft draft,TimeZoneInfo zone,DateTime utc){
        string title="",message=Needed(draft.Body,"the body",12000,true,channel=="Calendar").ReplaceLineEndings("\r\n");
        if(channel is "Email" or "Calendar")title=Needed(draft.Title,"the title",160);
        string to=channel=="Calendar"?"":Needed(draft.To,"the destination",300);
        if(channel=="Calendar"){
            var location=Needed(draft.Location,"the location",250,false,true);
            if(!DateTime.TryParseExact(draft.LocalStart.Trim(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time)||
                time.Year is <1900 or >9998||zone.IsInvalidTime(time)||zone.IsAmbiguousTime(time)||draft.Minutes is <5 or >1440)
                throw new InvalidDataException("Enter an unambiguous local time as YYYY-MM-DD HH:mm and a duration of 5 to 1,440 minutes. Check clock changes.");
            var start=TimeZoneInfo.ConvertTimeToUtc(time,zone);var end=start.AddMinutes(draft.Minutes);
            string details=time.ToString("ddd d MMM yyyy   HH:mm",CultureInfo.InvariantCulture)+"    /    "+draft.Minutes+" min    /    "+zone.Id+
                (location==""?"":"\n"+location);
            string content=string.Join("\r\n",new[]{"BEGIN:VCALENDAR","PRODID:-//RelayDesk//Desktop//EN","VERSION:2.0","CALSCALE:GREGORIAN",
                "BEGIN:VEVENT","UID:"+draft.EventId,"DTSTAMP:"+Stamp(utc),"DTSTART:"+Stamp(start),"DTEND:"+Stamp(end),"SUMMARY:"+Escape(title),
                "LOCATION:"+Escape(location),"DESCRIPTION:"+Escape(message),"END:VEVENT","END:VCALENDAR"}.Select(Fold))+"\r\n";
            return new(channel,"Personal calendar",title,message,"","event.ics",content,details);
        }
        if(channel=="Email"){
            to=EmailAddress(to);
            string address="mailto:"+to+"?subject="+Uri.EscapeDataString(title)+"&body="+Uri.EscapeDataString(message);
            var eml="X-Unsent: 1\r\nTo: "+to+"\r\nSubject: "+EncodeSubject(title)+"\r\nMIME-Version: 1.0\r\n"+
                "Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n"+
                Convert.ToBase64String(Encoding.UTF8.GetBytes(message),Base64FormattingOptions.InsertLineBreaks)+"\r\n";
            return new(channel,to,title,message,address.Length<=1800?address:"","draft.eml",eml,address.Length<=1800?
                "Your mail app receives the recipient, subject and text. Review the draft there.":"Long message. Export the draft file to avoid a truncated mail link.");
        }
        string link;
        switch(channel){
            case "Discord":
                var ids=Regex.Match(to,@"\A(?:https://discord\.com/channels/)?([1-9][0-9]{14,19})\s*/\s*([1-9][0-9]{14,19})/?\z",RegexOptions.CultureInvariant);
                if(!ids.Success)throw new InvalidDataException("Use server ID / channel ID or a direct Discord channel link without a message ID.");
                link="https://discord.com/channels/"+ids.Groups[1].Value+"/"+ids.Groups[2].Value;
                if(message.Length>2000)throw new InvalidDataException("Keep Discord drafts within 2,000 characters.");
                break;
            case "Slack":
                var pair=Regex.Match(to,@"\A(?:https://app\.slack\.com/client/)?(T[A-Z0-9]{6,20})\s*/\s*([CGD][A-Z0-9]{6,20})/?\z",RegexOptions.CultureInvariant);
                if(!pair.Success)throw new InvalidDataException("Use a workspace and conversation ID, for example T12345678/C12345678.");
                link="https://app.slack.com/client/"+pair.Groups[1].Value+"/"+pair.Groups[2].Value;
                break;
            case "Teams":
                to=EmailAddress(to);link="https://teams.microsoft.com/l/chat/0/0?users="+Uri.EscapeDataString(to);break;
            case "WhatsApp":
                to=to.Replace(" ","").Replace("-","");
                if(!Regex.IsMatch(to,@"\A\+?[1-9][0-9]{6,14}\z",RegexOptions.CultureInvariant))throw new InvalidDataException("Include the country code and 7 to 15 digits.");
                link="https://wa.me/"+to.TrimStart('+');break;
            default:throw new InvalidDataException("Choose a supported channel.");
        }
        return new(channel,to,"",message,link,"message.txt",message,
            "The destination opens in your browser. Paste the message yourself after checking the conversation.");
    }
    static string Stamp(DateTime time)=>time.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture);
    static string Escape(string value)=>value.Replace(@"\",@"\\").ReplaceLineEndings(@"\n").Replace(",",@"\,").Replace(";",@"\;");
    // iCalendar physical lines count UTF-8 octets, including the continuation space.
    static string Fold(string line){
        var result=new StringBuilder();int n=0;
        foreach(var rune in line.EnumerateRunes()){
            if(n+rune.Utf8SequenceLength>75){result.Append("\r\n ");n=1;}
            result.Append(rune.ToString());n+=rune.Utf8SequenceLength;
        }
        return result.ToString();
    }
    static string EncodeSubject(string text){
        var words=new List<string>();var part=new StringBuilder();int count=0;
        void Flush(){words.Add("=?UTF-8?B?"+Convert.ToBase64String(Encoding.UTF8.GetBytes(part.ToString()))+"?=");part.Clear();count=0;}
        foreach(var rune in text.EnumerateRunes()){
            if(count+rune.Utf8SequenceLength>39)Flush();
            part.Append(rune.ToString());count+=rune.Utf8SequenceLength;
        }
        if(count!=0)Flush();
        return string.Join("\r\n ",words);
    }
}

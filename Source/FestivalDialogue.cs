using System.IO;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IRLMMO.Authoring;

// Same editable catalogue and validation on both sides of the seasonal archive.
public sealed class FestivalBook
{
    public const string Invitation="bramble.frostlight.invitation", Heart="adventure.frostlight_bellrunner.heart_of_frostlight";
    public const string Bramble="npc.story.bramble.v1", Santa="adventure.frostlight_bellrunner.santa", Merry="adventure.frostlight_market_preview.merchant";
    public FestivalQuest[] Routes {get;set;}=[];
    public int InvitationTokens {get;set;}
    public string MarketGreeting {get;set;}="";
    public Dictionary<string,QuestLines> Pages {get;set;}=new();
    public QuestLines? Template {get;set;}
    public static string Key(FestivalQuest route)=>"festival."+route.Id;
    static readonly Lazy<string> defaults=new(()=>{
        var assembly=typeof(FestivalBook).Assembly;
        var name=assembly.GetManifestResourceNames().Single(n=>n.EndsWith(".FestivalDefaults.resources",StringComparison.Ordinal));
        return new ResourceManager(name[..^10],assembly).GetString("Catalogue")??throw new InvalidDataException("Missing quest catalogue.");
    });
    public static FestivalBook Seed()=>JsonSerializer.Deserialize<FestivalBook>(defaults.Value,JsonSerializerOptions.Web)!;
    public static FestivalBook Legacy(FestivalQuest[]? routes){
        var book=Seed();
        if(routes!=null)book.Reconcile(routes);
        return book;
    }
    public void Reconcile(FestivalQuest[] routes){
        FestivalQuest.Validate(routes);
        Routes=routes;
        var keys=routes.Select(Key).Append(Invitation).Append(Heart).ToHashSet();
        foreach(var id in Pages.Keys.Where(id=>!keys.Contains(id)).ToArray())Pages.Remove(id);
        foreach(var id in routes.Select(Key))
            if(!Pages.ContainsKey(id))Pages.Add(id,Seed().Template!);
    }
    public void Validate(IEnumerable<string> linked){
        FestivalQuest.Validate(Routes);
        var expected=Routes.Select(Key).Append(Invitation).Append(Heart).ToHashSet();
        if(!expected.SetEquals(Pages.Keys)||!expected.SetEquals(linked))
            throw new InvalidDataException("Every festival quest needs a matching Quest Editor record, NPC dialogue and event link. Check "+string.Join(", ",expected.Except(Pages.Keys).Concat(expected.Except(linked)).Concat(linked.Except(expected))));
        QuestLines.Check(MarketGreeting,"Market greeting",[]);
        if(InvitationTokens is <1 or >1000)throw new InvalidDataException("Choose 1 to 1000 invitation tokens.");
        foreach(var pair in Pages)(pair.Value??throw new InvalidDataException(pair.Key)).Validate(pair.Key);
    }
    public string Text(string id,string line,int current=0,int required=1){
        var q=Pages[id];
        var route=Routes.FirstOrDefault(r=>Key(r)==id);
        var title=route?.Name??q.Title;
        string Render(string value)=>value.Replace("{title}",title).Replace("{current}",current.ToString())
            .Replace("{count}",(route?.Count??required).ToString())
            .Replace("{tokens}",(route?.Tokens??InvitationTokens).ToString())
            .Replace("{period}",route?.Cadence=="Weekly"?"week":"day")
            .Replace("{activity}",route==null?"":FestivalQuest.Actions[route.Activity]);
        string objective=Render(q.Objective);
        string Expand(string value)=>Render(value).Replace("{objective}",objective);
        return Expand(line).Replace("{journal}",Expand(q.Journal));
    }
}

public sealed class QuestLines
{
    public string Title {get;set;}="";
    public string Journal {get;set;}="";
    public string Objective {get;set;}="";
    public string StepOne {get;set;}="";
    public string StepTwo {get;set;}="";
    public string Offer {get;set;}="";
    public string Accepted {get;set;}="";
    public string Progress {get;set;}="";
    public string Reminder {get;set;}="";
    public string Ready {get;set;}="";
    public string Completed {get;set;}="";
    public string Replay {get;set;}="";
    public string Accept {get;set;}="";
    public string Decline {get;set;}="";
    public string ReturnReply {get;set;}="";
    public string Leave {get;set;}="";
    public string Goodbye {get;set;}="";
    internal static void Check(string value,string label,string[] tokens,int max=1200){
        if(string.IsNullOrWhiteSpace(value)||value.Length>max||value.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'))
            throw new InvalidDataException($"{label} needs 1 to {max} characters.");
        var rest=Regex.Replace(value,@"\{([a-z]+)\}",m=>tokens.Contains(m.Groups[1].Value)?"":m.Value);
        if(rest.Contains('{')||rest.Contains('}'))throw new InvalidDataException("Check the placeholders in "+label);
    }
    public void Validate(string id){
        bool invitation=id==FestivalBook.Invitation, heart=id==FestivalBook.Heart;
        string[] common=heart?["title","count"]:invitation?["title","tokens"]:["title","tokens","count","activity","period"];
        if(invitation||heart)Check(Title,id+" name",[],80);
        if(!heart)Check(Objective,id+" objective",common,160);
        string[] journal=heart?common:[..common,"objective"];
        Check(Journal,id+" journal",journal);
        string[] dialogue=[..journal,"journal","current"];
        foreach(var (name,value) in new[]{("offer",Offer),("accepted",Accepted),("progress",Progress),("ready",Ready),("completion",Completed),("replay",Replay)})
            Check(value,id+" "+name,dialogue);
        if(!invitation)return;
        foreach(var value in new[]{StepOne,StepTwo,Reminder,Goodbye})Check(value,id+" directions",dialogue);
        foreach(var value in new[]{Accept,Decline,ReturnReply,Leave})Check(value,id+" reply",["title"],100);
    }
}

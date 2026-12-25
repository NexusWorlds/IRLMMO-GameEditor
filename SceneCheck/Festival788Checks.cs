using IRLMMO.Authoring;
using IRLMMO.GameEditor;
using System.IO;
using System.Text.Json;
using System.Windows;

internal partial class SceneCheck
{
    static void Festival788(string folder,string output){
        Directory.CreateDirectory(output);
        var draft=ContentFiles.OpenDraft(Path.Combine(folder,"drafts","Workspace.draft.json"));
        var project=draft.Dungeons!;
        var market=project.Dungeons.Single(d=>d.Id=="frostlight_market_preview");
        var season=project.Workspace!.Edits["frostlight"];
        var awards=draft.Achievements!;
        var images=FestivalMapUpload.Images(folder);
        var source=draft.Working.Npcs.Single(n=>n.Name=="Merry");
        void Stall(string key,string name,string role,int x,int y,bool tailor){
            string id="adventure."+market.Id+"."+key;
            if(!draft.Working.Npcs.Any(n=>n.Id==id)){
                var npc=new Npc{Id=id,Name=name,Role=role,Enabled=true,
                    Description=tailor?"Outfits and festive weapons for Frostlight tokens.":"Permanent holiday companions for Frostlight tokens.",
                    Greeting=tailor?"I have a coat to match that hat.":"Can you give a little friend a home?",
                    Appearance=new(){HairStyle=tailor?5:9,EyesStyle=4,MouthStyle=6,BrowStyle=5,
                        TopStyle=tailor?1000:4,BottomStyle=tailor?1002:4,HelmetStyle=tailor?1000:-1,
                        BootsStyle=tailor?1000:2,GlovesStyle=tailor?1000:1,HairColor=tailor?"#8C2715":"#402950",
                        SkinColor=tailor?"#F9C191":"#B87350"}};
                draft.Working.Npcs.Add(npc);
            }
            if(!market.Objects.Any(o=>o.ContentId==id))market.Objects.Add(new(){Id=key,ContentId=id,
                Kind=DungeonObjectKind.Npc,Name=name,Cell=new(x,y),Interactable=true,Level=1});
            var link=new SeasonLink("Vendor",id);
            if(!season.Links.Contains(link))season.Links.Add(link);
        }
        Stall("tailor","Holly Stitch","Costume vendor",10,8,true);
        Stall("keeper","Pipkin","Holiday pet keeper",18,8,false);
        foreach(var a in FestivalRules.Awards()){
            if(!awards.Any(x=>x.Key==a.Key))awards.Add(a);
            var link=new SeasonLink("Achievement",a.Key);
            if(!season.Links.Contains(link))season.Links.Add(link);
        }
        season.FestivalQuests??=FestivalQuest.Defaults();
        foreach(var q in season.FestivalQuests){
            var link=new SeasonLink("Quest","festival."+q.Id);
            if(!season.Links.Contains(link))season.Links.Add(link);
        }
        Check(season.Links.Contains(new SeasonLink("Quest","bramble.frostlight.invitation")), "Missing Bramble invitation");
        Check(draft.Working.Npcs.Any(n=>n.Id=="npc.story.bramble.v1" && n.Enabled), "Missing Bramble");
        Check(project.Dungeons.Single(d=>d.Id=="frostlight_bellrunner").Objects.Any(o=>o.ContentId=="adventure.frostlight_bellrunner.santa"), "Missing Santa");
        Award.Validate(awards);
        FestivalMapUpload.ValidatePlan(season,project);
        season.Export(Path.Combine(output,"Settings.zip"));
        DungeonFiles.Export(Path.Combine(output,"Market.zip"),market,project,draft.Baseline,draft.Working,images);
        var atlas=AvatarPreview.Load(Path.GetFullPath(Path.Combine(folder,"../../IRLMMO.Android/app/src/main/assets/avatar/layerlab")));
        var play=new DungeonPlaytest(market,market.Entrance!.Value);
        foreach(var actor in market.Objects.Where(o=>o.Kind==DungeonObjectKind.Npc))
            Check(play.Reachable().Any(c=>Math.Abs(c.X-actor.Cell.X)+Math.Abs(c.Y-actor.Cell.Y)<=1),"Unreachable "+actor.Name);
        var canvas=new DungeonCanvas{Dungeon=market,Playtest=play,
            Artwork=(id,frame)=>images.Tile(project.Assets.First(a=>a.Id==id),frame),
            ActorImage=o=>o.Kind==DungeonObjectKind.Npc?atlas.Render(draft.Working.Npcs.Single(n=>n.Id==o.ContentId).Appearance):null};
        canvas.Measure(new Size(1250,840));canvas.Arrange(new Rect(0,0,1250,840));canvas.Fit();
        Shot(canvas,1250,840,Path.Combine(output,"market.png"));
        var web=JsonSerializerOptions.Web;
        var snapshot=JsonSerializer.Serialize(new {npcs=draft.Working.Npcs.Where(n=>n.Id.EndsWith(".tailor")||n.Id.EndsWith(".keeper")),
            objects=market.Objects.Where(o=>o.Id is "tailor" or "keeper"),season.Links,season.FestivalQuests,awards},web);
        File.WriteAllText(Path.Combine(output,"additions.json"),snapshot);
        var when=new DateTimeOffset(2027,1,4,7,0,0,TimeSpan.Zero);
        Check(FestivalRules.Start(when,true)==when,"Monday midnight");
        Check(FestivalRules.Start(when.AddTicks(-1),true)==when.AddDays(-7),"Sunday");
        Check(FestivalRules.Start(when.AddTicks(-1),false)==when.AddDays(-1),"Sunday daily");
        Check(FestivalRules.Start(when.AddDays(16),true)==when.AddDays(14),"Missed weeks");
        var gathered=season.FestivalQuests.Single(r=>r.Activity=="gather"&&r.Cadence=="Daily");
        Check(FestivalRules.Progress(gathered,["tree","gather","gather"])==2,"Partial");
        Check(FestivalRules.Progress(gathered,["gather","gather","gather","gather"])==3,"Cap");
        Check(FestivalRules.Merge(awards,"2026").Count==awards.Count,"Do not duplicate");
        Check(FestivalRules.Merge(awards,"2027").Any(a=>a.Key.EndsWith(".2027")),"Annual badge");
        Check(awards.Count(a=>FestivalRules.Activity(a.Key))==9,"Distinct routes");
        var page=new SeasonWorkspace(Path.GetFullPath(Path.Combine(folder,"../../IRLMMO.Android")),Path.Combine(folder,"drafts"),()=>draft.Working);
        page.ShowEvent(season,null); page.OpenFestivalQuests();
        Shot(page,1280,860,Path.Combine(output,"quests.png"));
        Console.WriteLine($"PASS {awards.Count} awards, {season.FestivalQuests.Length} quests, {market.Objects.Count(o=>o.Kind==DungeonObjectKind.Npc)} market NPCs, settings and map exported.");
    }
}

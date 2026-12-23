using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void FrostlightDaily()
    {
        const string home="frostlight_bellrunner", prefix="adventure."+home+".";
        const string giver=prefix+"santa", task=prefix+"heart_of_frostlight", idol="frostlight.idol";
        const string file="Frostlight-732.draft.json";
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var android=Path.GetFullPath(Path.Combine(root,"../IRLMMO.Android"));
        var draft=ContentFiles.OpenDraft(Path.Combine(root,"Docs/Frostlight/Frostlight-Forest.draft.json"));
        var world=draft.Working;
        var maps=draft.Dungeons!;
        var village=maps.Dungeons.Single(m=>m.Id==home);
        var atlas=AvatarPreview.Load(Path.Combine(android,"app/src/main/assets/avatar/layerlab"));
        int Style(string name)=>AvatarLayer.Catalogue(atlas).Single(l=>l.Name=="Santa "+name&&!l.EarlierVersion).Style;
        var look=new Appearance{
            HairStyle=2,BeardStyle=2,BrowStyle=5,EyesStyle=4,MouthStyle=6,
            SkinColor="#F9C191",HairColor="#FFF5E6",BeardColor="#FFFBF4",BrowColor="#FFFBF4",
            HelmetStyle=Style("Hat"),TopStyle=Style("Top"),BottomStyle=Style("Pants"),GlovesStyle=Style("Gloves"),BootsStyle=Style("Boots")
        };
        var santa=new Npc{Id=giver,Name="Santa",Role="Keeper of the Frostlight",Appearance=look,
            Description="Santa binds the light of the northern fir into a Frostlight Idol.",
            Greeting="Ho ho ho! See how the star shines through the snow? Bring me a little light from the forest and I'll make you a Frostlight Idol. I can make one for you each day.",
            Quests=[new(){TargetId=task}]};
        world.Npcs.Add(santa);
        var market=maps.Dungeons.Single(m=>m.Id=="frostlight_market_preview");
        var vendor=new Npc{Id="adventure.frostlight_market_preview.merchant",Name="Merry",Role="Token merchant",
            Appearance=new Appearance{HairStyle=2,BrowStyle=5,EyesStyle=4,MouthStyle=6,SkinColor="#F9C191",HairColor="#824225"},
            Description="Merry trades Frostlight Tokens for holiday decorations.",
            Greeting="Bring me the tokens you earned fighting Kragthorn."};
        world.Npcs.Add(vendor);
        market.Objects.Add(new(){Id="merchant",Name=vendor.Name,Kind=DungeonObjectKind.Npc,
            ContentId=vendor.Id,Cell=new(13,10),Interactable=true,BlocksMovement=false});
        Check(new DungeonPlaytest(market,market.Entrance!.Value).Reachable().Contains(new(13,10)),"Merchant out of reach");
        village.Objects.Add(new(){Id="santa",Name=santa.Name,Kind=DungeonObjectKind.Npc,
            ContentId=giver,Cell=new(17,12),Interactable=true,BlocksMovement=false});
        village.Description+=" Meet Santa beneath the village fir for the daily quest The Heart of Frostlight.";
        var row=JsonNode.Parse(ContentFiles.SerializeRecord(world.Items.Single(i=>i.Id==Ember)).GetRawText())!;
        row["id"]=idol;
        row["name"]="Frostlight Idol";
        row["description"]="Santa sealed a Solstice Ember in rimeglass and crowned it with winterberries. Keep it for the Frostlight ritual in the overworld.";
        row["iconKey"]=world.Items.Single(i=>i.Id=="world_boss.ritual.frozen_starlight").IconKey;
        row["server"]!["rarity"]="rare";
        world.Items.Add(row.Deserialize<Item>(JsonSerializerOptions.Web)!);
        string[] ingredients=[Sprig,Ice,Ember];
        world.Quests.Add(new(){
            Id=task,Name="The Heart of Frostlight",Type="quest",Cadence="Daily",
            OfferNpcId=giver,TurnInNpcId=giver,MailOverflowRewards=true,
            Description="Take the north trail into Frostlight Forest. Open the west grove gift for a Winterberry Sprig and the east quarry gift for a Rimeglass Shard. Gather nearby or defeat each guard to open the way. Defeat the Snowmantle Bear and open the gift beneath the northern fir for a Solstice Ember. Bring me one of each and I'll make you one Frostlight Idol. Daily.",
            Conditions=[..ingredients.Select(id=>new ContentRule{Kind="hasItem",Target=id,Amount=1})],
            Objectives=[new(){Kind="inventory_items",Amount=3}],
            Rewards=[new(){Kind="item",Target=idol,Amount=1}]
        });
        var awards=MainWindow.SnapshotAwards(draft.Baseline);
        ContentFiles.SaveDraft(file,draft.Baseline,world,dungeons:maps,achievements:awards);
        var saved=ContentFiles.OpenDraft(file);
        var project=saved.Dungeons!;
        village=project.Dungeons.Single(m=>m.Id==home);
        var changes=ContentFiles.WorldChanges(saved.Baseline,saved.Working,project.Dungeons);
        Check(changes.DungeonOnly==3&&changes.World.Count==4,"Keep Santa and the quest inside the village.");
        var groups=WorldReview.Build(saved.Baseline,saved.Working,project.Dungeons,awards);
        foreach(var group in groups)Console.WriteLine(group.Caption+" "+group.Reason);
        var create=groups.Where(g=>g.Edits.Any()).ToList();
        Check(create.Count==4&&create.All(g=>g.Reason==null&&g.Edits is [{Kind:"item",Field:"create"}]),"Expected four world items");
        WorldReview.CheckPackInputs(WorldReview.Combine(create),android,new IconCatalogue(android));
        var library=new DungeonArtLibrary(AppContext.BaseDirectory);
        var images=new DungeonImages(Path.GetFullPath("art-cache"));
        var sheet=library.Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[Path.Combine(root,"art")])!);
        foreach(var map in project.Dungeons){
            var issues=DungeonFiles.Check(map,project,saved.Working,images);
            Check(issues.Count==0,string.Join("\n",issues));
            DungeonFiles.Export(map.Id+".zip",map,project,saved.Baseline,saved.Working,images);
        }
        using var zip=ZipFile.OpenRead(home+".zip");
        using var stream=zip.GetEntry("linked-content.json")!.Open();
        using var linked=JsonDocument.Parse(stream);
        var defs=linked.RootElement.GetProperty("definitions").EnumerateArray()
            .ToDictionary(d=>d.GetProperty("id").GetString()!,d=>d.GetProperty("record"));
        var mission=defs[task];
        Check(mission.GetProperty("cadence").GetString()=="Daily"&&mission.GetProperty("offerNpcId").GetString()==giver
            &&mission.GetProperty("turnInNpcId").GetString()==giver&&defs[giver].GetProperty("quests")[0].GetProperty("targetId").GetString()==task
            &&ingredients.Append(idol).All(defs.ContainsKey),"Incomplete linked daily");
        var actor=defs[giver].GetProperty("appearance").Deserialize<Appearance>(JsonSerializerOptions.Web)!;
        foreach(var field in Appearance.StyleFields.Where(f=>f.Read(actor)>=1000)){
            var piece=AvatarLayer.Catalogue(atlas).Single(l=>l.Category==field.Category&&l.Style==field.Read(actor));
            Check(!piece.EarlierVersion&&piece.Name.StartsWith("Santa"),"Incorrect outfit "+piece.Name);
            Console.WriteLine(piece.Name+" "+piece.Style);
        }
        Check(Appearance.StyleFields.Count(f=>f.Read(actor)>=1000)==5,"Missing Santa outfit pieces");
        var art=atlas.Render(actor);
        Shot(new Image{Source=art,Stretch=Stretch.Uniform},400,440,"Santa.png");
        var play=new DungeonPlaytest(village,village.Entrance!.Value);
        Check(play.Reachable().Contains(new(17,12))&&play.Arrive(new(17,13))&&play.Interact("santa"),"Santa out of reach");
        var canvas=new DungeonCanvas{Dungeon=village,Playtest=play,Artwork=(id,frame)=>images.Tile(sheet.Asset,frame),
            ActorImage=o=>o.Id=="santa"?art:null};
        canvas.Measure(new Size(1360,1100));canvas.Arrange(new Rect(0,0,1360,1100));canvas.Fit();
        Shot(canvas,1360,1100,"Frostlight-Daily.png");
        CheckForest(project,project.Dungeons.Single(m=>m.Id==WoodId));
        Console.WriteLine("PASS Santa, daily, four world materials, two local records and linked exports.");
    }
}

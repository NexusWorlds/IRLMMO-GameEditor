using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

// A size is a percentage of the parent plus a dp offset. The anchor is a
// percentage of the available travel, so right / bottom margins survive resize.
internal sealed class LayoutPart
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Element";
    public string Kind { get; set; } = "Panel";
    public string Text { get; set; } = "";
    public string Art { get; set; } = "";
    public string Binding { get; set; } = "";
    public string Repeat { get; set; } = "";
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Flow {get;set;}
    public string When { get; set; } = "Always";
    // Preserve the guide configuration when a designer moves or restyles the scene.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public System.Text.Json.Nodes.JsonArray? Guides { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? Shade { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? AutoAdvanceSeconds { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string,string>? Labels {get;set;}
    public double ScrollHeight { get; set; }
    public string Align { get; set; } = "Center";
    public string Fit { get; set; } = "Fit";
    public string Fill { get; set; } = "#00000000";
    public string Ink { get; set; } = "#FFFFFF";
    public string Stroke { get; set; } = "#FFFFFF";
    public double Line { get; set; }
    public double Radius { get; set; }
    public double Font { get; set; } = 12;
    public double Opacity { get; set; } = 1;
    public bool Bold { get; set; } = true;
    public bool FlipX { get; set; }
    public bool LockAspect { get; set; }
    public bool IsGroup { get; set; }
    public bool Menu { get; set; }
    public string MenuAction { get; set; } = "";
    public string MenuTarget { get; set; } = "";
    public string Condition { get; set; } = "";
    public bool Locked { get; set; }
    public bool Hidden { get; set; }
    public bool Safe { get; set; }
    public Dictionary<string,LayerStyle> States {get;set;}=new();
    public Dictionary<string,LayoutFrame> Rules {get;set;}=new();
    internal string Editing="";
    internal readonly LayoutFrame BaseFrame=new();
    internal LayoutFrame Frame(string band)=>Rules.GetValueOrDefault(band)??BaseFrame;
    private LayoutFrame Active=>Frame(Editing);
    // Keep the original flat JSON geometry independent of the active device.
    [JsonPropertyName("x")] public double BaseX {get=>BaseFrame.X;set=>BaseFrame.X=value;}
    [JsonIgnore] public double X {get=>Active.X;set=>Active.X=value;}
    [JsonPropertyName("y")] public double BaseY {get=>BaseFrame.Y;set=>BaseFrame.Y=value;}
    [JsonIgnore] public double Y {get=>Active.Y;set=>Active.Y=value;}
    [JsonPropertyName("w")] public double BaseW {get=>BaseFrame.W;set=>BaseFrame.W=value;}
    [JsonIgnore] public double W {get=>Active.W;set=>Active.W=value;}
    [JsonPropertyName("h")] public double BaseH {get=>BaseFrame.H;set=>BaseFrame.H=value;}
    [JsonIgnore] public double H {get=>Active.H;set=>Active.H=value;}
    [JsonPropertyName("wp")] public double BaseWp {get=>BaseFrame.Wp;set=>BaseFrame.Wp=value;}
    [JsonIgnore] public double Wp {get=>Active.Wp;set=>Active.Wp=value;}
    [JsonPropertyName("hp")] public double BaseHp {get=>BaseFrame.Hp;set=>BaseFrame.Hp=value;}
    [JsonIgnore] public double Hp {get=>Active.Hp;set=>Active.Hp=value;}
    [JsonPropertyName("ax")] public double BaseAx {get=>BaseFrame.Ax;set=>BaseFrame.Ax=value;}
    [JsonIgnore] public double Ax {get=>Active.Ax;set=>Active.Ax=value;}
    [JsonPropertyName("ay")] public double BaseAy {get=>BaseFrame.Ay;set=>BaseFrame.Ay=value;}
    [JsonIgnore] public double Ay {get=>Active.Ay;set=>Active.Ay=value;}
    [JsonPropertyName("minX"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public double? BaseMinX {get=>BaseFrame.MinX;set=>BaseFrame.MinX=value;}
    [JsonIgnore] public double? MinX {get=>Active.MinX;set=>Active.MinX=value;}
    [JsonPropertyName("minW")] public double BaseMinW {get=>BaseFrame.MinW;set=>BaseFrame.MinW=value;}
    [JsonIgnore] public double MinW {get=>Active.MinW;set=>Active.MinW=value;}
    [JsonPropertyName("minH")] public double BaseMinH {get=>BaseFrame.MinH;set=>BaseFrame.MinH=value;}
    [JsonIgnore] public double MinH {get=>Active.MinH;set=>Active.MinH=value;}
    [JsonPropertyName("maxW")] public double BaseMaxW {get=>BaseFrame.MaxW;set=>BaseFrame.MaxW=value;}
    [JsonIgnore] public double MaxW {get=>Active.MaxW;set=>Active.MaxW=value;}
    [JsonPropertyName("maxH")] public double BaseMaxH {get=>BaseFrame.MaxH;set=>BaseFrame.MaxH=value;}
    [JsonIgnore] public double MaxH {get=>Active.MaxH;set=>Active.MaxH=value;}
    public List<LayoutPart> Children { get; set; } = [];

    public Rect Bounds(Rect parent)=>Active.Bounds(parent);

    public void Place(Rect parent, Rect bounds, bool resize)
    {
        if (resize)
        {
            W = Math.Round(bounds.Width - parent.Width * Wp / 100, 3);
            H = Math.Round(bounds.Height - parent.Height * Hp / 100, 3);
        }
        X = Math.Round(bounds.X - parent.X - (parent.Width - bounds.Width) * Ax / 100, 3);
        Y = Math.Round(bounds.Y - parent.Y - (parent.Height - bounds.Height) * Ay / 100, 3);
    }
}

internal sealed class CombatLayout
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string,string>? ComponentPreview {get;set;}
    public TextMotion Feedback {get;set;}=new();
    public required string Format { get; set; }
    public required int Version { get; set; }
    public required string Screen { get; set; }
    public required List<LayoutPart> Nodes { get; set; }
    public required Dictionary<string, string> Images { get; set; }
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static IEnumerable<LayoutPart> Walk(List<LayoutPart> nodes) =>
        nodes.SelectMany(p => new[]{p}.Concat(Walk(p.Children)));

    internal static CombatLayout Open(string file)
    {
        if (new FileInfo(file).Length > 48000000) throw new InvalidDataException("Layout exceeds 48 MB.");
        using var stream = File.OpenRead(file);
        using var parsed = JsonDocument.Parse(stream);
        if (!parsed.RootElement.TryGetProperty("format",out var type) || type.GetString()!="irlmmo.layout")
            throw new InvalidDataException("Choose a graphical layout exported by the UI Editor.");
        var doc = parsed.Deserialize<CombatLayout>(Json)!;
        bool inventory=doc.Screen is ("InventoryModal" or "InventoryEditor" or "CharacterEditor" or "TalentsEditor" or "QuestsEditor" or "CraftingEditor" or "NpcsEditor" or "SocialEditor" or "GuildEditor" or "WorldHudEditor" or "AccountEditor" or "AdventurersEditor" or "GalleryEditor" or "ModerationEditor" or "ProgressEditor" or "FinderEditor" or "NoticesEditor" or "WindowsEditor" or "AccountPromptsEditor" or "ServicePromptsEditor" or "WorldPromptsEditor" or "SocialPromptsEditor" or "AdventurePromptsEditor" or "HousingEditor" or "MercenariesEditor" or "AuctionHouseEditor" or "ProjectsEditor") && doc.Version==5;
        if ((!inventory && (doc.Version is <1 or >5 || doc.Screen!="CombatEncounterActivity")) || doc.Images is null || doc.Nodes is null)
            throw new InvalidDataException("Choose a Combat, Inventory, Character Sheet, Talents & Abilities, Quest Log or Crafting layout.");
        if(doc.Feedback is not {Valid:true})throw new InvalidDataException("Invalid combat text settings.");
        var ids = new HashSet<string>();
        void Validate(List<LayoutPart> nodes, bool inTemplate)
        {
            foreach (var p in nodes)
            {
                if (p == null || p.Children == null || string.IsNullOrWhiteSpace(p.Id) || !ids.Add(p.Id) || ids.Count > 750 ||
                    p.Rules==null || p.Rules.Any(x=>!LayoutFrame.Bands.Contains(x.Key) || x.Value is not {Valid:true}) ||
                    p.States==null || p.States.Any(x=>!LayoutFrame.States.Contains(x.Key) || x.Value is not {Valid:true}) ||
                    p.Name == null || p.Text == null || p.Text.Length > 4000 || p.Binding == null || p.Art == null ||
                    p.Kind is not ("Text" or "Meter" or "Image" or "Panel") ||
                    (inventory?p.Repeat is not ("" or "slots" or "bags"):p.Repeat is not ("" or "party" or "enemy")) || inTemplate && p.Repeat != "" ||
                    p.Flow!=null && (!inventory || p.Flow!="stack" || p.ScrollHeight<=0) ||
                    p.MenuTarget==null || p.MenuAction is not ("" or "Open" or "Close" or "Toggle") ||
                    p.Condition==null || !CombatData.Conditions.ContainsKey(p.Condition) || !(CombatPreview.Rules.Contains(p.When) || inventory && WindowViews.Known(p.When)) || p.ScrollHeight is < 0 or > 10000 ||
                    p.Align is not ("Left" or "Center" or "Right") ||
                    p.Art != "" && !doc.Images.ContainsKey(p.Art) ||
                    p.Font is < 1 or > 200 || p.Line is < 0 or > 100 || p.Radius is < 0 or > 4096 ||
                    p.MinW < 1 || p.MinH < 1 || p.MaxW > 4096 || p.MaxH > 4096 || p.MaxW < p.MinW || p.MaxH < p.MinH ||
                    p.Opacity is < 0 or > 1 || new[]{p.X,p.Y,p.W,p.H,p.Wp,p.Hp,p.Ax,p.Ay}.Any(n=>Math.Abs(n)>10000))
                    throw new InvalidDataException("Invalid or duplicate element in layout.");
                foreach (var color in new[]{p.Fill,p.Stroke,p.Ink,p.Shade??"#00000000"})
                    if (color == null || !System.Text.RegularExpressions.Regex.IsMatch(color,@"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
                        throw new InvalidDataException("Invalid colour on " + p.Name);
                Validate(p.Children,inTemplate || p.Repeat != "");
            }
        }
        Validate(doc.Nodes,false);
        return doc;
    }

    internal void RestoreDungeonScenes(CombatLayout sample){
        foreach(var part in sample.Nodes.Where(n=>n.When.StartsWith("Dungeon "))){
            var existing=Nodes.FirstOrDefault(n=>n.When==part.When);
            if(existing==null)Nodes.Add(part);
            else{
                existing.Labels??=part.Labels;
                existing.AutoAdvanceSeconds??=part.AutoAdvanceSeconds;
                if(existing.Labels!=null&&part.Labels!=null&&existing.Labels!=part.Labels)
                    foreach(var pair in part.Labels)existing.Labels.TryAdd(pair.Key,pair.Value);
                existing.Guides??=part.Guides;
                existing.Shade??=part.Shade;
            }
        }
    }

    internal void Upgrade(CombatLayout sample)
    {
        if(Version==1)UpgradeWindows(sample);
        if(Version>=4){Version=5;return;}
        var template=Walk(sample.Nodes).Single(n=>n.Id=="party");
        var ids=Walk(Nodes).Select(n=>n.Id).ToHashSet();
        foreach(var row in Walk(Nodes).Where(n=>n.Repeat=="party").ToList())
        {
            // Leave custom frames alone. Make space only in unmodified stock positions.
            var actor=row.Children.FirstOrDefault(p=>p.Id=="partyActor");
            if(actor is {X:0,Y:0,W:0,H:0,Wp:96,Hp:61,Ax:50,Ay:92,Locked:false}){
                var stock=template.Children.Single(p=>p.Id=="partyActor");
                (actor.Wp,actor.Hp,actor.Ax,actor.Ay)=(stock.Wp,stock.Hp,stock.Ax,stock.Ay);
            }
            var badge=row.Children.FirstOrDefault(p=>p.Id=="classBadge");
            if(badge is {X:0,Y:0,W:66,H:13,Hp:0,MaxH:4096,MinH:1,Ax:100,Ay:100,Locked:false})
            {
                var stock=template.Children.Single(p=>p.Id=="classBadge");
                (badge.Ax,badge.H,badge.Hp,badge.MaxH)=(stock.Ax,stock.H,stock.Hp,stock.MaxH);
            }
            foreach(var source in template.Children.Where(p=>p.Id is "partyCosmetic" or "partyClassPet"))
            {
                if(Walk(row.Children).Any(n=>n.Binding==source.Binding))continue;
                var copy=JsonSerializer.Deserialize<LayoutPart>(JsonSerializer.Serialize(source,Json),Json)!;
                foreach(var p in Walk([copy])){
                    if(!ids.Add(p.Id)){p.Id=Guid.NewGuid().ToString("N");ids.Add(p.Id);}
                }
                row.Children.Add(copy);
            }
        }
        foreach(var card in Walk(Nodes).Where(p=>p.Id is "partyCard" or "enemyCard"))
            if(card is {MinH:42,Hp:29,H:0,Locked:false})card.MinH=26;
        if(ids.Count>750)throw new InvalidDataException("Make space for the new pet layers before upgrading this layout.");
        foreach(var pair in sample.Images)Images.TryAdd(pair.Key,pair.Value);
        Version=5;
    }

    private void UpgradeWindows(CombatLayout sample)
    {
        var windows=sample.Nodes.Where(n=>n.Id.StartsWith("post_",StringComparison.Ordinal)).ToList();
        var ids=Walk(Nodes).Select(n=>n.Id).ToHashSet();
        var extras=Walk(windows).ToList();
        if(ids.Count+extras.Count>750)throw new InvalidDataException("Make room for the new combat windows before importing this layout.");
        foreach(var n in extras)
        {
            if(!ids.Add(n.Id))n.Id=Guid.NewGuid().ToString("N");
            if(n.Art=="")continue;
            var image=sample.Images[n.Art];
            if(Images.TryGetValue(n.Art,out var existing) && existing!=image)n.Art="graphic_"+Guid.NewGuid().ToString("N");
            Images[n.Art]=image;
        }
        Nodes.AddRange(windows);Version=2;
    }

    internal void Save(string path)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var target=File.Open(temp, FileMode.CreateNew))
                {
                var used=Walk(Nodes).Select(p=>p.Art).ToHashSet();
                var keep=Images.Where(pair=>!pair.Key.StartsWith("graphic_",StringComparison.Ordinal) || used.Contains(pair.Key))
                    .ToDictionary(pair=>pair.Key,pair=>pair.Value);
                JsonSerializer.Serialize(target,new CombatLayout{Format=Format,Version=Version,Screen=Screen,Nodes=Nodes,Images=keep,Feedback=Feedback,ComponentPreview=ComponentPreview},Json);
            }
            Open(temp);
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }

    internal Dictionary<string,ImageSource> Decode()
    {
        var result = new Dictionary<string,ImageSource>();
        long pixels = 0;
        foreach(var pair in Images)
        {
            using var stream = new MemoryStream(Convert.FromBase64String(pair.Value));
            var decoder = BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
            var frame=decoder.Frames[0];
            pixels += (long)frame.PixelWidth * frame.PixelHeight;
            if(pixels > 32000000 || frame.PixelWidth>4096 || frame.PixelHeight>4096)
                throw new InvalidDataException("Use smaller graphics. The layout supports 32 megapixels combined.");
            var image = new WriteableBitmap(frame);
            image.Freeze();
            result[pair.Key]=image;
        }
        if (Screen == "CombatEncounterActivity") PetCatalogue.AddPreviewArt(result);
        return result;
    }
}

internal record CombatPreview(int Party=3,int Enemies=2,string State="Casting",bool Buffs=true,bool Low=false,
    int Width=412,int Height=892,int Safe=24,double FontScale=1,bool Staff=false,int Seconds=10,bool Alternate=false,int ClassIndex=0,bool Debuffs=true,bool Ready=false,bool Animate=false,int Cosmetic=1,bool ClassPets=true,bool PartyPets=false, int BagSample=0,int ItemIndex=0,int MoveSlot=-1,int GearSlot=0,int SwitchClass=1,bool EmptyGear=false,SkillBuild? Skills=null,QuestPreview? Journal=null,RecipePreview? Book=null,NpcPreview? Npc=null,SocialPreview? Social=null,GuildPreview? Guild=null,WorldHudPreview? World=null)
{
    internal static readonly string[] Rules=["Always","Casting","Boss","Buffs","Result","First","Modal","Loot","Rolled",
        "BossWin","Honors","Roster","Staff","Report","Dungeon","LootSummary","Victory","Defeat","Fighting","Loot roll","Inventory","Item details","Character"];
    internal bool Inventory=>State=="Character" || WindowViews.Known(State);
    internal bool Dialog=>WindowViews.Popup(State);
    internal bool LayerForView(LayoutPart p)=>State.StartsWith("Auction ")?ShowsPart(p,0):p.When=="Always" || p.When==State;
    // The market reuses one editor card across Browse, active and historical listings.
    internal bool ShowsPart(LayoutPart p,int index){
        if(!State.StartsWith("Auction "))return Shows(p.When,index);
        if(State is "Auction filters" or "Auction options")return p.Id!="marketFrame" && Shows(p.When,index);
        var view=State switch{
            "Auction own" or "Auction empty"=>"Auction browse",
            "Auction history"=>"Auction listings",
            "Auction bag" or "Auction single" or "Auction quote"=>"Auction sell",
            _=>State
        };
        return p.Id switch{
            "marketCard"=>view is "Auction browse" or "Auction listings" && State!="Auction empty",
            "empty"=>State=="Auction empty","more" or "buyout"=>State=="Auction browse",
            "own"=>State=="Auction own","cancelListing" or "activeTitle"=>State=="Auction listings",
            "cardHistory" or "recentTitle"=>State=="Auction history",
            "dropHint"=>State=="Auction bag","single"=>State=="Auction single",
            "picked" or "duration" or "unitPriceGoldRow"=>State is "Auction sell" or "Auction single" or "Auction quote",
            "review"=>State is "Auction sell" or "Auction single",
            "quantityRow"=>State is "Auction sell" or "Auction quote",
            "quoteTitle" or "quote" or "create"=>State=="Auction quote",
            _=>p.When=="Always" || p.When==view
        };
    }
    internal static readonly string[] Modes=["Fighting","Casting","Boss","Loot roll","Roll result","Boss victory","Boss party","Victory","Loot results","Dungeon complete","Defeat","Training","Fight Stats"];
    internal bool Training=>State=="Training";
    internal bool Modal=>State is "Loot roll" or "Roll result" or "Boss victory" or "Boss party" or "Dungeon complete" or "Loot results" || State=="Fight Stats" && Staff;
    internal bool Shows(string when,int index)=>when switch {
        "Avatar & Gear" when State is "Equipped item" or "Empty slot"=>true,
        "Progression" when WindowViews.ClassDialog(State)=>true,
        "Talents" or "Abilities" or "Loadout" when Skills!=null=>when==WindowViews.Skills[Skills.Page],
        "Always"=>true, "First"=>index==0, "Buffs"=>Buffs && !Training, "Casting"=>State is "Casting" or "Boss" or "Training",
        "Result"=>State is "Victory" or "Defeat", "Modal"=>Modal, "Loot"=>State is "Loot roll" or "Roll result",
        "Rolled"=>State=="Roll result","BossWin"=>State is "Boss victory" or "Boss party",
        "Honors"=>State=="Boss victory","Roster"=>State=="Boss party","Staff"=>Staff,
        "Report"=>State=="Fight Stats" && Staff,"Dungeon"=>State=="Dungeon complete","LootSummary"=>State=="Loot results",
        _=>State==when
    };
    // Matches CombatActorLayoutPolicy's preferred sizes and packed-row fallback.
    internal Rect Slot(Rect stage, bool party, int index)
    {
        int n=Training?1:party?Party:Enemies;
        bool shortStage=stage.Height<=560;
        double width = party ? n<=2?170:n==3?154:140 : 190;
        if(stage.Width<384) width=party?140:Math.Clamp(stage.Width-164,140,190);
        width=Math.Min(width,Math.Max(1,(stage.Width-10)/2));
        double height=party?n<=2?208:n==3?184:156:n==1?210:n==2?200:n==3?170:150;
        double bottom=party && shortStage?10:18;
        double top=party && shortStage?0:10;
        double step=n==1?0:Math.Min(party?n==2?190:150:n==2?210:190,
            Math.Floor((stage.Height-height-bottom-top)/(n-1)));
        if(n>=4 || (n>1 && step<(party?150:height)) || stage.Height<height+bottom)
        {
            bottom=shortStage?4:22;
            double usable=Math.Max(n,stage.Height-bottom-10);
            height=Math.Min(height,Math.Floor(usable/n));
            step=n==1?0:Math.Floor((usable-height)/(n-1));
        }
        // Animated actors may overlap. Keep editable card hit areas in their own row.
        if (n>1) height=Math.Min(height,step);
        return new(party?stage.Left+4:stage.Right-width-4,stage.Bottom-bottom-height-index*step,width,height);
    }
}

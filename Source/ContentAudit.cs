using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed record UsageSource(string Kind,string Id,string Label);
internal sealed record AnimationSheet(string Asset,int FrameWidth,int FrameHeight,int FrameCount,int Columns,int DurationMs);
internal sealed record AuditVisual(string VisualAssetKey,string DisplayName,string ActorKind,string AssetRoot,
    string Renderer,Dictionary<string,AnimationSheet> Animations,string? AvatarCategory=null,string? VariantOf=null,IRLMMO.Visuals.MaterialSwap[]? Materials=null)
{
    public System.Text.Json.Nodes.JsonNode? ActorEffect {get;init;}
    public int SizePercent {get;init;}=100;
    public bool Boss => AvatarCategory=="boss" || (VariantOf??VisualAssetKey).StartsWith("enemy.boss.");
    internal static AuditVisual[] ReadAll(string root){
        var file=Path.Combine(root,"creatures","creature_visual_catalog.json");
        using var doc=JsonDocument.Parse(IRLMMO.Visuals.MaterialSwap.Expanded(File.ReadAllText(file)));
        var entries=doc.RootElement.GetProperty("entries").Deserialize<AuditVisual[]>(JsonSerializerOptions.Web)??[];
        foreach(var visual in entries)visual.Root=root;
        return entries;
    }
    public string Type => Boss?"Boss avatars":ActorKind=="companion"?"Pet avatars":"Enemy avatars";
    public string Pack {get;set;}="";
    public string Root {get;set;}="";
    public BitmapSource? Sheet(string clip)
    {
        if(Renderer!="sprite_sheet" || !Animations.TryGetValue(clip,out var pose))return null;
        string file=Path.GetFullPath(Path.Combine(Root,AssetRoot,pose.Asset));
        if(!file.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;
        using var stream=File.OpenRead(file);
        var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();return frame;
    }
    public BitmapSource? Preview()
    {
        if(Sheet("idle") is not {} frame)return null;
        var m=Animations["idle"];
        var copy=new WriteableBitmap(new CroppedBitmap(frame,new(0,0,m.FrameWidth,m.FrameHeight)));
        copy.Freeze();return IRLMMO.Visuals.MaterialSwap.Apply(copy,Materials??[]);
    }
    public BitmapSource? Portrait(){
        if(ActorEffect==null && SizePercent==100)return Preview();
        var actor=new WorkshopActor{Foot=.5};
        actor.Play(this,"idle");
        if(actor.Frames==null)return null;
        actor.Time=420;
        const int side=192;
        actor.Measure(new System.Windows.Size(side,side));
        actor.Arrange(new System.Windows.Rect(0,0,side,side));
        var image=new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
        image.Render(actor);image.Freeze();return image;
    }
}
internal sealed record AuditLink(AuditRow? Source,string Label)
{
    public string Text=>Source==null?Label:$"{Label} / {Source.Name}";
}
internal sealed class AuditRow(string kind,string id,string name,string category,object value) : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private bool marked;
    public bool Marked {get=>marked;set{marked=value;PropertyChanged?.Invoke(this,new(nameof(Marked)));}}
    public string Kind {get;}=kind;
    public string Id {get;}=id;
    public string Key=>Kind+":"+Id;
    public string Name {get;}=name;
    public string Category {get;set;}=category;
    public string Detail {get;set;}="";
    public string Pack {get;set;}="";
    public object Value {get;}=value;
    public List<AuditLink> UsedBy {get;}=[];
    public List<AuditRow> Grants {get;}=[];
    public List<AuditRow> Needs {get;}=[];
    public List<string> Problems {get;}=[];
    public bool Root, Unknown, Reached, Enabled=true, Reserved, MissingRequirement;
    public string State {get;set;}="Unused";
    public string DisplayState=> Reserved?"Reserved":Problems.Count>0?"Broken":State;
    public string Badge=>Value is AuditVisual {VariantOf:not null} v?(v.Boss?"CUSTOM BOSS":"CUSTOM"):Value is AuditVisual {Boss:true}?"BOSS":Kind;
    public string Info=>string.Join("  ·  ",new[]{Kind,Category,Pack}.Where(x=>x.Length>0));
    public string Keywords=>string.Join(" ",Name,Id,Category,Kind,Pack,Detail);
    internal Func<ImageSource?>? Art;
    private ImageSource? thumbnail;
    public ImageSource? Picture {
        get {
            if(thumbnail==null && Art!=null) {
                try{thumbnail=Art();}catch(Exception ex) when(ex is not OutOfMemoryException){Problems.Add(ex.Message);}
                Art=null;
            }
            return thumbnail;
        }
    }
    public bool Matches(string usage)=>usage switch {
        "All"=>true,"Unused by items and NPCs"=>!Reserved && Value is AvatarLayer {Equipment:true} && UsedBy.Count==0,
        "No item use"=>!Reserved && Value is AvatarLayer {Equipment:true} && !UsedBy.Any(l=>l.Source?.Value is Item),
        "No references"=>!Reserved && UsedBy.Count==0,"Reserved"=>Reserved,"Broken"=>Problems.Count>0,
        "Unused"=>!Reserved && State is "Unused" or "Unassigned" or "Unplaced" or "Unreachable" or "Available",
        "Active"=>Reached && !Reserved,"Unconnected"=>!Reserved && State=="Unused",
        _=>!Reserved && State==usage
    };
    internal static readonly string[] Filters=["All","Unused","Active","Unassigned","Unplaced","Unreachable","Unconnected","Available","Broken","Reserved","Unknown","No references"];
}

internal sealed partial class ContentAudit
{
    internal readonly Dictionary<string,AuditRow> Rows=new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<object,AuditRow> ByObject=new();
    private readonly Dictionary<string,AuditRow> icons=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,AuditRow> visuals=new(StringComparer.OrdinalIgnoreCase);
    private readonly IconCatalogue? catalogue;
    private readonly string? android;
    private readonly bool serverSnapshot;
    private readonly List<Enemy> enemies;
    internal static string Kind(ContentRecord c)=>c switch {
        Npc=>"NPC",Quest=>"Quest",Item=>"Item",Enemy=>"Enemy",PlayerClass=>"Class",ClassAbility=>"Ability",
        EnemyAbility=>"Enemy ability",Recipe=>"Recipe",StoryDialogue=>"Story",EnemyPhase=>"Phase",_=>"Record"
    };
    internal AuditRow? Find(string kind,string? id)=>Rows.GetValueOrDefault(kind+":"+id);
    internal AuditRow? Record(ContentRecord c)=>ByObject.GetValueOrDefault(c)??Find(Kind(c),c.Id);
    internal AuditRow? Icon(string? key)=>key==null?null:icons.GetValueOrDefault(key.Replace("@drawable/",""));
    internal AuditRow? Visual(string key)=>visuals.GetValueOrDefault(key);
    private AuditRow Add(AuditRow node){
        if(!Rows.TryAdd(node.Key,node)) {Rows[node.Key].Problems.Add("Duplicate ID "+node.Id);return Rows[node.Key];}
        ByObject[node.Value]=node;return node;
    }
    private static JsonElement Server(ContentObject c)=>c.AdditionalFields?.GetValueOrDefault("server")??default;
    private static string Field(JsonElement data,string field)=>data.ValueKind==JsonValueKind.Object && data.TryGetProperty(field,out var v)?v.ToString():"";
    private static void Root(AuditRow? n,string why){
        if(n==null)return;
        n.Root=true;
        if(!n.UsedBy.Any(r=>r.Source==null&&r.Label==why))n.UsedBy.Add(new(null,why));
    }
    private static void Link(AuditRow? from,AuditRow? to,string why,bool grant=true){
        if(from==null || to==null)return;
        if(!to.UsedBy.Any(l=>l.Source==from&&l.Label==why))to.UsedBy.Add(new(from,why));
        if(grant&&!from.Grants.Contains(to))from.Grants.Add(to);
    }
    private AuditRow? Target(AuditRow owner,string kind,string? id,string reason){
        if(string.IsNullOrWhiteSpace(id))return null;
        var row=Find(kind,id);
        if(row==null)owner.Problems.Add($"{reason} / missing {kind} {id}");
        return row;
    }
    private void Give(AuditRow owner,string kind,string? id,string reason,bool grant=true)=>
        Link(owner,Target(owner,kind,id,reason),reason,grant);
    private void Origin(AuditRow recipient,string kind,string? id,string reason,bool required=false){
        if(string.IsNullOrWhiteSpace(id))return;
        var source=Target(recipient,kind,id,reason);
        if(source==null){recipient.MissingRequirement|=required;return;}
        Link(source,recipient,reason);
        Link(recipient,source,"Referenced by "+reason,false);
        if(required)recipient.Needs.Add(source);
    }
    private void Graphic(AuditRow owner,string? key,string label){
        if(string.IsNullOrEmpty(key))return;
        if(Icon(key) is {} icon)Link(owner,icon,label);
        else if(catalogue!=null)owner.Problems.Add("Unresolved icon / "+key);
    }
    internal static AuditRow Describe(ContentRecord c,string? id=null){
        string category=c switch {
            Npc n=>n.CatalogueType,Quest q=>q.CatalogueType,Item i=>i.Category,Enemy e=>e.CatalogueRank,
            PlayerClass p=>p.Role,ClassAbility b=>b.ClassId,Recipe r=>r.Profession,StoryDialogue s=>s.Trigger,
            EnemyAbility a=>a.TargetRule,_=>""
        };
        var n1=new AuditRow(Kind(c),id??c.Id,c.CatalogueName,category,c){
            Detail=CatalogueMetadata.Description(c),Enabled=c switch{
                Npc v=>v.Enabled,Enemy v=>v.IsEnabled,PlayerClass v=>v.IsEnabled,Recipe v=>v.IsEnabled,
                ClassAbility v=>v.IsEnabled,_=>!Field(Server(c),"isEnabled").Equals("false",StringComparison.OrdinalIgnoreCase)
            }
        };
        n1.Pack=c switch{
            Item i=>i.EquipmentSlot, Enemy e=>e.FactionKey, Quest q=>q.CatalogueClass,
            Npc n=>n.CatalogueMentor, ClassAbility b=>b.Category,_=>""
        };
        if(c is Item it)n1.Detail+=" "+Field(Server(it),"rarity")+" · Level "+it.RequiredLevel;
        if(c is Enemy en)n1.Detail+=" "+en.VisualAssetKey;
        if(c is Quest quest)n1.Detail+=" "+quest.CatalogueProfession;
        return n1;
    }

    internal ContentAudit(ContentSnapshot snapshot,DungeonProject dungeons,ContentRecord? pending,IconCatalogue? catalogue,
        string? android,ArtScan? scan,IEnumerable<UsageSource> roots,ISet<string> reserved, Storyboard? board=null)
    {
        this.catalogue=catalogue;this.android=android;
        serverSnapshot=snapshot.Revision.StartsWith("live-") || !string.IsNullOrEmpty(snapshot.ServerBuild);
        IEnumerable<T> Current<T>(IEnumerable<T> source) where T:ContentRecord =>
            pending is T p?source.Where(r=>r.Id!=p.Id).Append(p):source;
        enemies=Current(snapshot.Enemies).ToList();
        var items=Current(snapshot.Items).ToArray();
        var npcs=Current(snapshot.Npcs).ToArray();
        var quests=Current(snapshot.Quests).ToArray();
        var classes=Current(snapshot.Classes).ToArray();
        var recipes=Current(snapshot.Recipes).ToArray();
        var stories=Current(snapshot.StoryDialogues).ToArray();
        foreach(var c in items.Cast<ContentRecord>().Concat(npcs).Concat(quests).Concat(enemies).Concat(classes)
            .Concat(recipes).Concat(stories).Concat(classes.SelectMany(p=>p.Abilities))){
            var row=Add(Describe(c));
            row.Art=()=>Preview(c);
        }
        foreach(var map in dungeons.Dungeons)Add(new("Dungeon",map.Id,map.Name,"Instanced",map){Detail=map.Description});
        Assets(scan);
        foreach(var i in items){
            var row=Record(i)!;
            if(Icon(i.IconKey)==null && catalogue?.ForItem(i) is {} fallback &&
                (i.IconKey==""||i.IconKey.StartsWith("inventory.")||i.IconKey.StartsWith("equipment."))){
                Link(row,Icon(fallback.Key),"Fallback icon");
                row.Detail+=" / Fallback icon "+i.IconKey;
            }else Graphic(row,i.IconKey,"Item icon");
            if(i.Category=="pet_cage"){
                var slug=i.Id switch{"living_cinder_cage"=>"bomb","caldera_wisp_cage"=>"blackhole",
                    _ when i.Id.StartsWith("world_boss_pet_cage_")=>i.Id["world_boss_pet_cage_".Length..],_=>""};
                if(slug!="") Give(row,"Item","companion_pet_"+slug,"Opens into pet");
                else row.Unknown=true;
            }
            if(i.Id.StartsWith("companion_pet_")){
                var key="pet."+i.Id["companion_pet_".Length..];
                if(key=="pet.mini_bramble")key="pet.titan";
                else if(i.IconKey.StartsWith("companion.pet.")&&Visual(key)==null)
                    key=i.IconKey["companion.".Length..];
                Link(row,Visual(key),"Companion artwork");
                if(visuals.Count>0&&Visual(key)==null)row.Problems.Add("Missing companion "+key);
            }
        }
        foreach(var npc in npcs){
            var n=Record(npc)!;
            var scope=Field(Server(npc),"spawnScope");
            if(scope=="player_village")Root(n,"Player village");
            else if(scope!="")n.Unknown=true;
            Placement(n,npc.Placements);
            foreach(var q in npc.Quests)Give(n,"Quest",q.TargetId,"Quest offer");
            foreach(var offer in npc.Shop)Give(n,"Item",offer.ItemId,offer.Enabled?"Merchant":"Disabled offer",offer.Enabled);
            Dialogue(n,npc);
        }
        foreach(var story in stories){
            var row=Record(story)!;
            if(story.Trigger!="Manual"&&story.EventKey!="")Root(row,story.Trigger+" / "+story.EventKey);
            Dialogue(row,story);
        }
        foreach(var q in quests){
            var n=Record(q)!;
            if (VeilkeeperQuest.IsGuide(q, q.OfferNpcId)) Root(n, VeilkeeperQuest.Display);
            else Origin(n,"NPC",q.OfferNpcId,"Quest giver");
            if (!VeilkeeperQuest.IsGuide(q, q.TurnInNpcId)) Give(n,"NPC",q.TurnInNpcId,"Turn-in",false);
            if(q.Id=="first_victory" && serverSnapshot)Root(n,"Introductory combat");
            foreach(var rule in q.Conditions.Concat(q.Objectives).Concat(q.Rewards)){
                var id=rule.Target;
                if(string.IsNullOrWhiteSpace(id))continue;
                if(DungeonQuestRules.IsDungeon(rule)){Give(n,"Dungeon",rule.DungeonId??"","Quest objective",false);continue;}
                switch(rule.Kind){
                    case "item":case "grantItem":Give(n,"Item",id,"Quest reward");break;
                    case "hasItem":case "collectItem":Give(n,"Item",id,"Quest requirement",false);break;
                    case "completedQuest":
                        var prev=Target(n,"Quest",id,"Prerequisite");
                        if(prev==null)n.MissingRequirement=true;
                        else {n.Needs.Add(prev); Link(n,prev,"Prerequisite",false);if(string.IsNullOrEmpty(q.OfferNpcId))Link(prev,n,"Quest chain");}
                        break;
                    case "defeatEnemy":case "creature":Give(n,"Enemy",id,"Objective",false);break;
                    case "talkToNpc":Give(n,"NPC",id,"Objective",false);break;
                    case "unlockContent":Give(n,"Dungeon",id,"Dungeon unlock");break;
                    case "unlockCompanion":
                        var classPet=id switch{"bear"=>"enemy.bear.grizzly","bound_demon"=>"enemy.alien.wizard","skeleton_soldier"=>"enemy.skeleton.soldier",_=>""};
                        if(classPet!="")Link(n,Visual(classPet),"Class companion unlock");
                        else Give(n,"Item",id.StartsWith("companion_pet_")?id:"companion_pet_"+id,"Pet reward");
                        break;
                    case "unlockClass":Give(n,"Class",id,"Class unlock");break;
                    case "crafting_recipe":Give(n,"Recipe",id,"Crafting objective",false);break;
                }
            }
        }
        foreach(var r in recipes){
            var n=Record(r)!;
            if(r.IsStarter && string.IsNullOrEmpty(r.LearningSourceKey))Root(n,"Starter recipe");
            else Origin(n,r.LearningSourceType switch{"profession_trainer"=>"NPC","recipe_item"=>"Item",_=>"Quest"},r.LearningSourceKey,"Teaches recipe");
            foreach(var input in r.Ingredients)Give(n,"Item",input.ItemDefinitionId,"Ingredient",false);
            foreach(var output in r.Outputs)Give(n,"Item",output.ItemDefinitionId,"Crafted output");
        }
        foreach(var c in classes){
            var n=Record(c)!;
            if(c.IsStartingClass)Root(n,"Starting class");
            foreach(var ability in c.Abilities){
                var ab=Record(ability)!;
                if(ability.AcquisitionSource!="talent")Link(n,ab,"Class ability");
                Graphic(ab,ability.IconKey,"Ability icon");
            }
            foreach(var tree in c.TalentTrees){
                Graphic(n,tree.IconKey,"Talent tree / "+tree.Name);
                foreach(var node in tree.Nodes){
                    Graphic(n,node.IconKey,"Talent / "+node.Name);
                    if(!string.IsNullOrWhiteSpace(node.GrantedAbilityId))Give(n,"Ability",node.GrantedAbilityId,"Talent / "+node.Name,tree.IsEnabled);
                }
            }
        }
        foreach(var e in enemies)EnemyLinks(e);
        foreach(var map in dungeons.Dungeons){
            var node=Find("Dungeon",map.Id)!;
            Origin(node,"Quest",map.UnlockQuestId,"Unlock quest");
            foreach(var obj in map.Objects){
                var kind=obj.Kind switch{ DungeonObjectKind.Npc=>"NPC", DungeonObjectKind.Quest=>"Quest", DungeonObjectKind.Enemy=>"Enemy",_=>""};
                if(kind!="")Give(node,kind,obj.ContentId,"Placed / "+obj.Name);
                Give(node,"NPC",obj.DialogueNpcId,"Dialogue NPC");
            }
            foreach(var reward in map.Rewards)Give(node,"Item",reward.ItemId,"Dungeon reward");
            foreach(var preset in map.EnemyPresets)Give(node,"Enemy",preset.Template.ContentId,"Saved preset",false);
        }
        if(board!=null)foreach(var beat in board.Beats){
            var linked=Find(beat.Kind switch{StoryBeatKind.Quest=>"Quest",StoryBeatKind.NpcDialogue=>"NPC",_=>"Story"},beat.RecordId);
            linked?.UsedBy.Add(new(null,"Storyboard / "+beat.Title));
        }
        foreach(var root in roots)ApplySource(root);
        AddLayerLab(items,npcs);
        Calculate(reserved);
    }
    private void Dialogue(AuditRow n,DialogueScript script){
        foreach(var choice in script.Dialogue.SelectMany(x=>x.Choices))
            Give(n,"Quest",choice.QuestId,"Dialogue / "+choice.Label,!choice.Action.Contains("turn",StringComparison.OrdinalIgnoreCase));
    }
    private static void Placement(AuditRow n,IEnumerable<NpcPlacement>? placements){
        foreach(var p in placements??[])if(p.Area!=""||p.Anchor!=""||p.Notes!=""||p.Latitude!=null||p.LocalX!=null)
            Root(n,$"{p.Kind} / {p.Area} {p.Anchor} {p.Notes}".Trim());
    }
    private void EnemyLinks(Enemy e){
        var n=Record(e)!;
        Placement(n,e.Placements);
        if(e.IsWorldSpawnEligible&&e.Movement.SpawnWeight>0)
            Root(n,"Overworld spawn pool");
        if(e.EncounterKey!="" && e.WorldBossLoot!=null)Root(n,"Raid / "+e.EncounterKey);
        if(Visual(e.VisualAssetKey) is {} v){
            Link(n,v,"Avatar");
            if(v.Value is AuditVisual {Boss:true})n.Detail+=" / Boss avatar";
        }
        else if(visuals.Count>0)n.Problems.Add("Missing avatar / "+e.VisualAssetKey);
        foreach(var loot in e.Loot){
            Give(n,"Item",loot.ItemId,"Enemy drop",loot.ChancePercent>0);
            Give(n,"Quest",loot.RequiredQuestId,"Drop requirement",false);
        }
        if(e.CombatRewards is {EssenceQuantity:>0} reward)Give(n,"Item",reward.EssenceItemId,"Combat reward");
        if(e.WorldBossLoot is {} pool){
            foreach(var id in pool.StandardWeapons.Concat(pool.AscendantWeapons))Give(n,"Item",id,"Raid weapon",pool.WeaponChancePercent>0);
            foreach(var id in pool.Pets)Give(n,"Item",id,"Raid cage",pool.WeaponChancePercent<100);
            foreach(var row in pool.BonusRewards ?? [])Give(n,"Item",row.ItemDefinitionId,"Raid bonus",row.ChancePercent>0);
        }
        if(Server(e) is {ValueKind:JsonValueKind.Object} server && server.TryGetProperty("skinningYields",out var yields)&&yields.ValueKind==JsonValueKind.Array)
            foreach(var yield in yields.EnumerateArray())Give(n,"Item",Field(yield,"itemDefinitionId"),"Skinning");
        foreach(var ab in e.Abilities){
            var row=Add(Describe(ab,e.Id+"/"+ab.Id));row.Art=n.Art;Link(n,row,"Enemy ability");
        }
        foreach(var action in e.Mechanics.SelectMany(m=>m.Actions)){
            if(action.Kind=="Summon enemy")Give(n,"Enemy",action.TargetKey,"Summon");
            if(action.Kind=="Cast ability")Give(n,"Enemy ability",e.Id+"/"+action.AbilityId,"Cast");
        }
    }
    private void ApplySource(UsageSource root){
        if(root.Kind is "ClassPet" or "Theme" or "Visual"){
            var v=Visual(root.Id);Root(v,root.Label);
            if(v!=null&&root.Kind=="ClassPet")v.Detail+=" Class pet · "+root.Label;
            if(root.Kind=="Theme"){
                var targets=enemies.Where(e=>e.VisualAssetKey==root.Id).ToList();
                foreach(var e in targets){
                    if(targets.Count==1 || e.Id==root.Id[6..].Replace('.','_') || e.Id=="dungeon_elite_"+root.Id[6..].Replace('.','_'))Root(Record(e),root.Label);
                    else Record(e)!.Unknown=true;
                }
            }
        }else if(root.Kind=="Icon")Root(Icon(root.Id),root.Label);
        else Root(Find(root.Kind,root.Id),root.Label);
    }
    private void Calculate(ISet<string> reserved){
        var nodes=Rows.Values.ToArray();
        foreach(var n in nodes){
            n.Reserved=reserved.Contains(n.Key);
            if(serverSnapshot && n.Value is Item item && Server(item).ValueKind==JsonValueKind.Object &&
               !item.Id.StartsWith("world_boss_pet_cage_") && !item.Id.StartsWith("companion_pet_") && !n.Root &&
               !n.UsedBy.Any(x=>x.Source?.Grants.Contains(n)==true))n.Unknown=true;
        }
        var available=nodes.Where(n=>n.Root).ToHashSet();
        bool changed;
        do{
            changed=false;
            foreach(var n in available.ToArray()){
                if(n.Reached||!n.Enabled||n.MissingRequirement||n.Needs.Any(p=>!p.Reached))continue;
                n.Reached=true;changed=true;
                foreach(var target in n.Grants)available.Add(target);
            }
        }while(changed);
        var queue=new Queue<AuditRow>(nodes.Where(n=>n.Unknown&&!n.Reached));
        while(queue.TryDequeue(out var owner))foreach(var n in owner.Grants)
            if(!n.Unknown&&!n.Reached){n.Unknown=true;queue.Enqueue(n);}
        foreach(var n in nodes){
            if(n.Value is AvatarLayer)
            {
                // Even a disabled or unplaced record is a design reference.
                n.Reached=n.UsedBy.Count>0;
                n.State=n.UsedBy.Any(l=>l.Source?.Value is Item)?"On items":n.Reached?"NPC only":"Unassigned";
                continue;
            }
            var incoming=n.UsedBy.Any(r=>r.Source?.Grants.Contains(n)==true);
            n.State=n.Reached?"Active":n.Unknown&&n.Enabled?"Unknown":n.Value is PackGraphic?"Available":
                n.Value is IconAsset or AuditVisual?(incoming?"Unreachable":"Unassigned"):
                incoming||n.Root?"Unreachable":n.Value is Npc or Enemy?"Unplaced":"Unused";
        }
    }


    private ImageSource? Preview(ContentRecord c)=> c switch{
        Item i=>Icon(i.IconKey)?.Picture ?? catalogue?.ForItem(i)?.Thumbnail,
        Enemy e=>Visual(e.VisualAssetKey)?.Picture,
        Npc n when android!=null=>AvatarPreview.Load(Path.Combine(android,"app","src","main","assets","avatar","layerlab")).Render(n.Appearance),
        Quest=>Icon("hud_gui_quest_complete")?.Picture,
        ClassAbility ab=>Icon(ab.IconKey)?.Picture,
        Recipe r=>Find("Item",r.Outputs.FirstOrDefault()?.ItemDefinitionId)?.Picture,
        _=>null
    };
    private void Assets(ArtScan? scan){
        if(catalogue!=null){
            foreach(var icon in catalogue.AllIcons) {
                var key=scan?.SameAs.GetValueOrDefault(icon.Key)??icon.Key;
                var canonical=catalogue.Find(key)??icon;
                if(!icons.TryGetValue(key,out var node)){
                    var path=scan?.SourceNames.GetValueOrDefault(key);
                    node=Add(new("Icon",key,canonical.Name,path==null?canonical.Category:ArtScan.Classify(path),canonical){
                        Pack=path?.Split('/')[0]??"Android",Detail="Android / "+(path??canonical.Key),Art=()=>canonical.Thumbnail
                    });
                    icons[key]=node;
                }
                icons[icon.Key]=node;
                if(icon.Key!=key)node.Detail+=" "+icon.Key;
            }
            foreach(var pair in catalogue.Aliases)if(icons.TryGetValue(pair.Value,out var row)){
                icons[pair.Key]=row;row.Detail+=" "+pair.Key;
            }
        }
        if(scan!=null)foreach(var entry in scan.Art){
            if(icons.ContainsKey(entry.Id))continue;
            icons[entry.Id]=Add(new("Icon",entry.Id,entry.Name,entry.Category,entry){
                Pack=entry.Source.Split('/')[0],Detail=entry.Source,Art=()=>new BitmapImage(new Uri(ArtScan.Thumb(entry)))
            });
        }
        if(android==null)return;
        var root=Path.GetFullPath(Path.Combine(android,"app","src","main","assets"));
        var file=Path.Combine(root,"creatures","creature_visual_catalog.json");
        if(!File.Exists(file))return;
        foreach(var v in AuditVisual.ReadAll(root)){
            var pet=v.ActorKind=="companion";
            v.Pack=pet?"Pets 1":v.Boss?"Bosses 1":"Enemies";
            string path=Path.GetFullPath(Path.Combine(root,v.AssetRoot,"creature.json"));
            if(path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&File.Exists(path)){
                using var meta=JsonDocument.Parse(File.ReadAllBytes(path));
                if(meta.RootElement.TryGetProperty("source",out var origin)){
                    var pack=Field(origin,"package");
                    var match=Regex.Match(pack,@"(?:Pack|Monsters?) (\d)");
                    if(match.Success)v.Pack=(pet?"Pets ":v.Boss?"Bosses ":"Enemies ")+match.Groups[1].Value;
                }
            }
            var node=Add(new("Avatar",v.VisualAssetKey,v.DisplayName,v.Type,v){
                Pack=v.Pack,Detail=(v.VariantOf==null?"":"Variation of "+v.VariantOf+"\n")+string.Join(" / ",v.Animations.Keys),
                Art=()=>{
                    if(v.Renderer!="spine")return v.Portrait();
                    var image=Icon("companion."+(v.VariantOf??v.VisualAssetKey))?.Picture;
                    return image is BitmapSource bitmap && v.Materials!=null?IRLMMO.Visuals.MaterialSwap.Apply(bitmap,v.Materials):image;
                }
            });
            visuals[v.VisualAssetKey]=node;
        }
        foreach(var (key,target) in new[]{("restless","soldier"),("gravebound","warrior"),("warden","warlord")})
            if(Visual("enemy.skeleton."+target) is {} v)visuals["world_event.bone_rising.skeleton."+key]=v;
    }
}

internal static class SourceReader
{
    internal static string Overrides=>Path.Combine(AppContext.BaseDirectory,"cache","UsageSources.json");
    public static UsageSource[] Read(string path){
        var refs=JsonSerializer.Deserialize<UsageSource[]>(File.ReadAllText(path))??[];
        if(refs.Length==0 || refs.Any(r=>r==null || string.IsNullOrWhiteSpace(r.Id)||string.IsNullOrWhiteSpace(r.Label)||string.IsNullOrEmpty(r.Kind)))
            throw new InvalidDataException("Choose the JSON produced by Export-AuditSources.ps1.");
        return refs;
    }
    public static IEnumerable<UsageSource> Client(string? android){
        if(android==null)yield break;
        var main=Path.Combine(android,"app","src","main");
        var path=Path.Combine(main,"assets","test_dungeon","dungeon.json");
        if(File.Exists(path)){
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            var d=json.RootElement.GetProperty("dungeon");
            var title="Bundled dungeon / "+d.GetProperty("name").GetString();
            yield return new("Dungeon",d.GetProperty("id").GetString()!,title);
            foreach(var obj in d.GetProperty("objects").EnumerateArray()){
                var kind=obj.GetProperty("kind").ToString() switch{"0" or "Enemy"=>"Enemy","1" or "Npc"=>"NPC","2" or "Quest"=>"Quest",_=>""};
                if(kind!="" && obj.TryGetProperty("contentId",out var id)&&id.GetString() is {} key)yield return new(kind,key,title);
            }
        }
        var matcher=new Regex(@"(?:R\.drawable\.|@drawable/)([a-z][a-z0-9_]*)",RegexOptions.Compiled);
        foreach(var (folder,filter) in new[]{("java","*.kt"),("res","*.xml")}) {
            var dir=Path.Combine(main,folder);
            if(!Directory.Exists(dir))continue;
            foreach(var file in Directory.EnumerateFiles(dir,filter,SearchOption.AllDirectories)){
                var name=Path.GetFileName(file);
                if(name=="drawable_image_aliases.xml")continue;
                foreach(var line in File.ReadLines(file)){
                    var source=line.TrimStart();
                    if(source.StartsWith("//") || source.StartsWith("\"") && (source.Contains(" to R.drawable.") || source.Contains("-> R.drawable.")))continue;
                    foreach(Match match in matcher.Matches(source))yield return new("Icon",match.Groups[1].Value,"Android / "+name);
                }
            }
        }
    }
}

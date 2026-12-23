using System.IO;
using System.Text.Json;
using System.Globalization;

namespace IRLMMO.GameEditor;

// Local examples only. Preview never invokes the account or combat APIs.
internal sealed partial class SkillBuild
{
    internal record Requirement(string NodeId,int RequiredRank);
    internal record Node(string Id,string Name,string Icon,string Description,string Effect,int Index,int Max,int Level,
        int Spent,Requirement[] Needs,string Exclusive,string Grant);
    internal record Branch(string Name,string Icon,string Summary,Node[] Nodes);
    internal record Ability(string Id,string Name,string Icon,string Category,string Source,int Level,string Description,
        string Timing,string Target,double Cost,int Cd,int Rank)
    {
        internal bool Reserved=>Id is "hunter_pet_commands" or "necromancer_command_undead" or "warlock_command_demon";
        internal string Cooldown=>Timing.Split(" · ").FirstOrDefault(s=>s.StartsWith("Cooldown "))?.Replace("Cooldown ","").Replace(" sec","s")
            ??(Cd>0?(Cd/1000d).ToString("0.#",CultureInfo.InvariantCulture)+"s":"Instant");
        internal string Type=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Category);
    }
    internal record Profile(string Id,string Name,Branch[] Trees,Ability[] Abilities);
    internal static readonly Profile[] Profiles=JsonSerializer.Deserialize<Profile[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Talents.samples.json")), CombatLayout.Json)!;
    internal readonly Profile Class;
    internal int Tree,Filter,Page;
    internal Branch Current=>Class.Trees[Tree];
    internal Node Selected;
    internal Ability Chosen;
    internal string Reason="Reach the required rank in the preceding talent before investing another point.";
    internal readonly Ability?[] Slots=new Ability?[6];
    internal static readonly string[] Labels=["Combat 1","Combat 2","Combat 3","Utility 1","Utility 2","Fallback","Consumable"];
    private readonly Dictionary<string,int> ranks=[];
    private IEnumerable<Node> All=>Class.Trees.SelectMany(t=>t.Nodes);
    internal int Rank(Node n)=>ranks.GetValueOrDefault(n.Id);
    internal int Spent(int i)=>Class.Trees[i].Nodes.Sum(Rank);
    internal const int Budget=40,Level=48;
    internal int Points=>Budget-ranks.Values.Sum();
    internal bool HasPet=>Class.Abilities.Any(a=>a.Reserved);
    internal bool Bard=>Class.Id=="bard";
    internal Ability[] Commands=>Class.Abilities.Where(a=>a.Category=="special" && HasPet).ToArray();
    internal bool Learned(Ability a)=>a.Level<=Level && (a.Source!="talent" || All.Any(n=>n.Grant==a.Id && Rank(n)>0));
    internal Ability[] List=>Class.Abilities.Where(a=>Filter==0 || (Filter==1)==Learned(a)).ToArray();
    private string ShortLabel(Ability ability)=>CombatCanvas.CombatLabel(Class.Id,ability.Id) ??
        (ability.Name.Length<=8?ability.Name:ability.Name.Split(' ')[0]);
    internal int Equipped(Ability a)=>Array.IndexOf(Slots,a);
    internal SkillBuild(int index=0){
        Class=Profiles[index];Selected=Current.Nodes[0];
        foreach(var t in Class.Trees){
            Tree=Array.IndexOf(Class.Trees,t);
            foreach(var node in t.Nodes.OrderBy(n=>n.Index).Take(Tree==0?6:2)){
                int goal=node.Index switch{0=>4,1=>3,2=>1,3=>3,_=>1};
                while(Rank(node)<goal && Block(node)=="")ranks[node.Id]=Rank(node)+1;
            }
        }
        Tree=0;SetDefaults();Chosen=Slots[0]!;
    }
    private void SetDefaults(){
        Array.Clear(Slots);
        var ready=Class.Abilities.Where(a=>a.Source=="baseline").ToArray();
        ready.Where(a=>a.Category=="combat").OrderBy(a=>CombatCanvas.CombatOrder(Class.Id,a.Id)).Take(3).ToArray().CopyTo(Slots,0);
        ready.Where(a=>a.Category=="utility").OrderByDescending(a=>a.Reserved).Take(2).ToArray().CopyTo(Slots,3);
        Slots[5]=ready.FirstOrDefault(a=>a.Category=="fallback");
    }
    private string Requirements(Node n,int branch){
        if(n.Level>Level)return "Requires class level "+n.Level+".";
        foreach(var r in n.Needs){
            var prev=All.FirstOrDefault(o=>o.Id==r.NodeId);
            if(prev==null || Rank(prev)<r.RequiredRank)return $"Requires {prev?.Name??r.NodeId} at rank {r.RequiredRank}.";
        }
        if(n.Spent>Spent(branch)-Rank(n))return $"Spend {n.Spent} points in this tree first.";
        if(n.Exclusive!="" && All.Any(o=>o!=n && o.Exclusive==n.Exclusive && Rank(o)>0))return "Incompatible with another selected talent.";
        return "";
    }
    internal string Block(Node n)=>Rank(n)>=n.Max?"Maximum rank reached.":Points<=0?"No talent points left.":Requirements(n,Tree);
    internal bool Change(int by){
        Node n=Selected;
        Reason=by>0?Block(n):Rank(n)==0?"No points to refund.":"";
        if(Reason!="")return false;
        ranks[n.Id]=Rank(n)+by;
        if(by<0){
            for(int i=0;i<Class.Trees.Length;i++){
                var dependent=Class.Trees[i].Nodes.FirstOrDefault(o=>Rank(o)>0 && Requirements(o,i)!="");
                if(dependent!=null){
                    ranks[n.Id]++;Reason="Refund "+dependent.Name+" first. It needs this rank or the points spent in this tree.";return false;
                }
            }
            if(Slots.Any(a=>a!=null&&!Learned(a)))SetDefaults();
        }
        return true;
    }
    internal void Reset(){ranks.Clear();SetDefaults();}
    internal string DropHint="Drag a learned ability onto the bar";
    internal string? Reject(Ability ability,int index){
        if(index<0 || index>=5 || !Learned(ability) || ability.Reserved || ability.Category is not ("combat" or "utility"))return "Ability unavailable";
        if(Slots[index]?.Reserved==true)return "Reserved utility slot";
        int old=Equipped(ability);
        if(old is >=0 and <3 && index>=3)return "Combat slot required";
        if(ability.Category!=(index<3?"combat":"utility"))return "Ability unavailable";
        return null;
    }
    internal bool Place(Ability ability,int index){
        if(Reject(ability,index)!=null)return false;
        int old=Equipped(ability);
        if(old>=0)Slots[old]=Slots[index];
        Slots[index]=ability;return true;
    }
    internal void SelectPage(string name){
        Page=name switch{"Talents" or "Talent details" or "Reset talents" or "Rank unavailable"=>0,
            "Abilities" or "Bard phrasebook" or "Companion commands"=>1,"Ability details" or "Ability unavailable"=>Page==2?2:1,_=>2};
    }
    
    internal static bool Action(string key)=>key is "skill.detailsAction" or "skill.back" or "skill.exit" or "skill.home"
        or "skill.reset" or "skill.confirmReset" or "skill.allocate" or "skill.refund" or "skill.remove"
        or "skill.pets" or "skill.phrases" || key.StartsWith("skill.") && key.Split('.') is
        ["skill","tree" or "node" or "ability" or "tab" or "filter" or "slot" or "command" or "bar",var id]
        && int.TryParse(id,out _);
    private static int Number(string key)=>int.TryParse(key.Split('.').ElementAtOrDefault(2),out int n) && n is >=0 and <32?n:31;
    internal bool Show(string key){
        if(!key.StartsWith("skill."))return true;
        int i=Number(key);
        return key.Split('.')[1] switch{
            "node"=>Current.Nodes.Any(n=>n.Index==i),"row"=>2*i<List.Length,"ability"=>i<List.Length,
            "empty"=>List.Length==0,"pets"=>HasPet,"phrases"=>Bard,"command"=>i<Commands.Length,
            "bar"=>!key.EndsWith(".icon") || i is 6 or 7 || Slots.ElementAtOrDefault(i)!=null,
            "remove"=>Equipped(Chosen) is 3 or 4 && !Chosen.Reserved,
            "slot"=>!key.EndsWith(".icon") || i==6 || Slots.ElementAtOrDefault(i)!=null,
            _=>true
        };
    }
    internal string? Value(string key){
        var bits=key.Split('.');int i=Number(key);string field=bits[^1];
        string keyType=bits.ElementAtOrDefault(1)??"";
        var node=keyType=="selected"?Selected:Current.Nodes.FirstOrDefault(n=>n.Index==i);
        if(keyType is "selected" or "node" && node!=null)return field switch{
            "name"=>node.Name,"rank"=>$"{Rank(node)} / {node.Max}","icon"=>node.Icon,
            "state"=>Rank(node)==node.Max?"MAX":Block(node)!=""?"Locked":"＋ Rank up",
            "description"=>node.Description,"effect"=>node.Effect.Replace("; ",", "),
            "needs"=>Block(node) is {Length:>0} why?why:"Ready to rank up. Costs one talent point.",
            "meta"=>$"Rank {Rank(node)} / {node.Max}   •   Level {node.Level}",_=>null};
        var a=keyType switch{"chosen"=>Chosen,"ability"=>List.ElementAtOrDefault(i),"command"=>Commands.ElementAtOrDefault(i),_=>null};
        if(a!=null){
            int slot=Equipped(a);
            return field switch{
                "name"=>a.Name,"icon"=>a.Icon,"cd"=>a.Cooldown,"slot"=>!Learned(a)?"Locked":slot>=0?Labels[slot]:"Learned",
                "description"=>a.Description,"target"=>a.Target,"timing"=>a.Timing,
                "meta"=>a.Type+"   •   "+(Learned(a)?"Rank 1 / "+a.Rank:"Locked"),
                "info"=>a.Type+(a.Cost>0?"  •  "+a.Cost+" mana":"  •  Free"),
                "unlock"=>a.Reserved?"Reserved class command":a.Source=="talent"?"Talent   •   "+(All.FirstOrDefault(n=>n.Grant==a.Id)?.Name??a.Name)
                    :a.Source=="level"?"Learned at level "+a.Level:"Starting ability",_=>null};
        }
        if(keyType=="tree" && i<2)return field switch{"icon"=>Class.Trees[i].Icon,"name"=>Class.Trees[i].Name,"spent"=>Spent(i)+" points",_=>null};
        if(keyType=="bar" && i<8){
            if(field=="icon")return i==7?"ability_retreat":i==6?"ability_consumable":Slots[i]?.Icon;
            if(field=="label")return i==7?"Retreat":i==6?"Bag":Slots[i] is {} ability?ShortLabel(ability):"Empty";
        }
        if(keyType=="slot" && i<=6){
            if(i==6)return field switch{"name"=>"Healing Tonic","hint"=>"Inventory","icon"=>"icon_inventory_major_healing_tonic",_=>null};
            var item=Slots[i];return field switch{"name"=>item?.Name??"＋  Empty","icon"=>item?.Icon,
                "hint"=>item?.Reserved==true?"Reserved":i==5?"Automatic":item==null?"Browse abilities":"Details",_=>null};
        }
        return key switch{
            "skill.class"=>Class.Name+"   •   Level "+Level,"skill.points"=>Points+" points available",
            "skill.petArt"=>Class.Abilities.FirstOrDefault(a=>a.Reserved)?.Icon,"skill.summary"=>Current.Summary,"skill.empty"=>"No abilities match this filter.",
            "skill.reason"=>Reason,"skill.resetMessage"=>$"Reset both {Class.Name} trees? This returns {Budget-Points} spent points and restores the sample loadout.",
            "skill.detailsAction"=>!Learned(Chosen)?"Requirements":Chosen.Reserved?"Commands":Equipped(Chosen) is 3 or 4?"Remove utility":"View abilities",
            "skill.dropHint"=>DropHint,_=>null};
    }
    internal LayerStyle Style(LayoutPart p,LayerStyle style){
        var key=p.Binding;
        if(key=="skill.allocate" && Block(Selected)!="" || key=="skill.refund" && Rank(Selected)==0 || key=="skill.reset" && Points==Budget)
            return style with{Opacity=style.Opacity*.52};
        if((key=="skill.tab."+Page || key=="skill.tree."+Tree || key=="skill.filter."+Filter) && style.Stroke is "#AF8240" or "#806039")
            return style with{Stroke="#EBB953",Fill="#564023",Line=2};
        if(key.StartsWith("skill.node.") && Current.Nodes.FirstOrDefault(n=>n.Index==Number(key)) is {} node){
            bool full=Rank(node)==node.Max,locked=!full && Block(node)!="";
            if(key.EndsWith(".state"))return style with{Ink=locked?"#CABDA7":full?"#FFE099":style.Ink};
            if(key.EndsWith(".icon") && locked)return style with{Opacity=style.Opacity*.44};
            if(p.Kind=="Panel" && style.Stroke=="#806039")return style with{Stroke=full?"#EAB756":locked?"#584B3B":Rank(node)>0?"#80B597":style.Stroke};
        }
        if(key.StartsWith("skill.ability.") && List.ElementAtOrDefault(Number(key)) is {} a){
            if(!Learned(a) && key.EndsWith(".icon"))return style with{Opacity=style.Opacity*.43};
            if(!Learned(a) && key.EndsWith(".slot"))return style with{Ink="#E8B695"};
            if(p.Kind=="Panel" && style.Stroke=="#806039" && Equipped(a)>=0)return style with{Stroke="#74A68F"};
        }
        return style;
    }
}


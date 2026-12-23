using System.IO;

namespace IRLMMO.Authoring;

// The editor and server compile the same target resolver. Never trust a display name for an exact placement.
internal sealed record DungeonGoal(string Kind,string Target,int Amount,string? DungeonId=null)
{
    internal sealed record Marker(string Id,string Name,string Kind,bool Repeats=false,string? Enemy=null,string? Creature=null);
    internal sealed record Plan(string Kind,string Label,int Required,HashSet<string> Matches);
    internal static readonly Dictionary<string,string> Labels=new(){
        ["rescueNpc"]="Rescue NPC",["collectDungeonItem"]="Collect dungeon item",
        ["openTreasureChest"]="Open treasure chest",["activateSwitch"]="Activate switch",
        ["completeDungeon"]="Complete dungeon",["reachCheckpoint"]="Reach checkpoint"
    };
    internal static string MarkerKind(int kind,string? style)=>kind switch {
        11=>style=="Pickup"?"collectDungeonItem":"rescueNpc",9=>"openTreasureChest",
        3=>"activateSwitch",6=>"reachCheckpoint",0=>"killEnemy",_=>""
    };
    internal static string Verb(string kind)=>kind switch{
        "rescueNpc"=>"Rescue","collectDungeonItem"=>"Collect","openTreasureChest"=>"Open",
        "activateSwitch"=>"Activate","completeDungeon"=>"Complete","reachCheckpoint"=>"Reach",_=>"Defeat"
    };
    internal static string Group(string name)=>"name:"+name;
    internal static Plan[] Resolve(DungeonGoal[] goals,string map,string title,Marker[] markers)
    {
        if(goals.Length is <1 or >32)throw new InvalidDataException("Use 1–32 dungeon quest objectives.");
        var plans=new List<Plan>();
        foreach(var g in goals){
            bool enemy=g.Kind is "killEnemy" or "defeatEnemy";
            if(g.Amount is <1 or >1000 || string.IsNullOrWhiteSpace(g.Target) ||
                !enemy && (!Labels.ContainsKey(g.Kind)||g.DungeonId!=map))
                throw new InvalidDataException("Choose a supported objective, its dungeon and target, and a count from 1 to 1000.");
            if(g.Kind=="completeDungeon"){
                if(g.Amount!=1||g.Target!=map)throw new InvalidDataException("Complete dungeon requires one successful exit from this map.");
                plans.Add(new(g.Kind,"Complete "+title,1,["$exit"]));
                continue;
            }
            string kind=enemy?"killEnemy":g.Kind;
            var found=markers.Where(m=>m.Kind==kind && (enemy?m.Enemy==g.Target||m.Creature==g.Target:
                g.Target=="*"||m.Id==g.Target||Group(m.Name)==g.Target)).ToArray();
            if(found.Length==0 || found.Length<g.Amount && !found.Any(m=>m.Repeats))
                throw new InvalidDataException($"{Verb(kind)} needs {g.Amount} matching placements in {title}. Found {found.Length}. Check the target, count and respawn settings.");
            string name=found.Select(m=>m.Name).Distinct().Count()==1?found[0].Name:kind switch {
                "rescueNpc"=>"captives","collectDungeonItem"=>"quest items","openTreasureChest"=>"treasure chests",
                "activateSwitch"=>"switches","reachCheckpoint"=>"checkpoints",_=>"enemies"
            };
            plans.Add(new(kind,Verb(kind)+" "+name,g.Amount,found.Select(m=>m.Id).ToHashSet()));
        }
        if(plans.SelectMany(p=>p.Matches).GroupBy(id=>id).Any(g=>g.Count()>1))
            throw new InvalidDataException("Two objectives count the same placement. Combine them or select distinct targets.");
        return plans.ToArray();
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using static IRLMMO.Api.Endpoints.TestDungeonLayout;
namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    public sealed record WaitRule(int Seconds=0,int Nearby=0,Cell? Tile=null,string? Switch=null,
        string? Gate=null,string? Enemy=null,string? Encounter=null,bool Once=false,string? Line=null);
    public sealed record WalkStop(int Index,int Point,WaitRule Wait);
    internal readonly HashSet<Cell> TriggerTiles=[];
    private void ValidateStops(Placement actor){
        if(actor.WalkStops is not {} stops)return;
        if(actor.WalkPath is not {Length:>=2 and <=512} path||actor.PatrolLeader!=null||
            stops.Length is <1 or >96||actor.Kind is not (0 or 1))throw new InvalidDataException("Waypoint rules require a valid leader route.");
        bool SameTeam(Placement o)=>o.Id==actor.Id||actor.Kind==0&&actor.EncounterId!=null&&o.EncounterId==actor.EncounterId;
        bool Valid(string? id,int kind)=>id==null||Map.Objects.Any(o=>o.Id==id&&o.Kind==kind&&
            (kind!=0||o.IsHostileEnemy&&!SameTeam(o)));
        int last=-1;
        var points=new Dictionary<int,WalkStop>();
        foreach(var stop in stops){
            if(stop==null||stop.Index<=last||stop.Index>=path.Length||stop.Point is <0 or >48||
                stop.Wait is not {} rule||rule.Seconds is <0 or >3600||rule.Nearby is <0 or >100||
                rule.Line is {} line&&(!ReferenceEquals(actor,Map.Escort)||string.IsNullOrWhiteSpace(line)||line.Length>116||line.Any(char.IsControl))||
                !Valid(rule.Switch,3)||!Valid(rule.Gate,4)||!Valid(rule.Enemy,0)||
                rule.Encounter is {} key&&(!(Map.Encounters??[]).Any(e=>e.Id==key)||
                    !Map.Objects.Any(o=>o.EncounterId==key&&o.IsHostileEnemy&&!SameTeam(o)))||
                rule.Tile is {} tile&&(!CanWalk(tile,new HashSet<string>())||Map.Objects.Any(o=>o.Kind==4&&o.Covers(tile)))||
                points.TryGetValue(stop.Point,out var prior)&&(prior.Wait!=rule||path[prior.Index]!=path[stop.Index])||
                rule is {Seconds:0,Nearby:0,Tile:null,Switch:null,Gate:null,Enemy:null,Encounter:null})
                throw new InvalidDataException("Invalid waypoint conditions on "+actor.Id);
            points[stop.Point]=stop;
            last=stop.Index;
            if(rule.Tile is {} trigger)TriggerTiles.Add(trigger);
        }
    }
}

internal sealed partial class TestDungeonRun
{
    // The finder serializes every accepted movement slice. Never infer a crossing
    // from a client position, a spawn, teleport, follower, or polling snapshot.
    internal sealed class WaypointMemory{
        internal readonly Dictionary<Cell,long> Hits=[];
        internal readonly Dictionary<(string,int),long> Used=[];
        internal readonly HashSet<(string,int)> Unlocked=[];
    }
    private static readonly ConditionalWeakTable<object,WaypointMemory> Waypoints=new();
    internal WaypointMemory WaypointState=>Waypoints.GetOrCreateValue((object?)RoomEnemies??progress);
    internal void StepOnWaypoint(Cell cell){
        if(!layout.TriggerTiles.Contains(cell))return;
        var counts=WaypointState.Hits;
        counts[cell]=counts.GetValueOrDefault(cell)+1;
    }
    internal bool MayDepart(Placement actor,WalkStop stop,IEnumerable<TestDungeonRun> party){
        var key=(actor.Id,stop.Point);
        var w=stop.Wait;
        var memory=WaypointState;
        if(w.Once&&memory.Unlocked.Contains(key))return true;
        bool Down(string id)=>RoomEnemies!=null&&layout.RespawnDelays?.ContainsKey(id)==true?
            RoomEnemies.Waiting(id):Defeated.Contains(id);
        if(w.Switch!=null&&!progress.Activated.Contains(w.Switch)||
           w.Gate!=null&&!Open.Contains(w.Gate)||w.Enemy!=null&&!Down(w.Enemy)||
           w.Encounter!=null&&layout.Map.Objects.Any(o=>o.IsHostileEnemy&&o.EncounterId==w.Encounter&&!Down(o.Id)))return false;
        if(w.Nearby>0){
            var point=actor.WalkPath![stop.Index];
            double x=layout.CenterX(point),y=layout.CenterY(point),radius=w.Nearby*layout.Map.MetersPerTile*100;
            if(!party.Any(p=>!p.Completed&&(p.XCm-x)*(p.XCm-x)+(p.YCm-y)*(p.YCm-y)<=radius*radius))return false;
        }
        if(w.Tile is {} tile){
            var count=memory.Hits.GetValueOrDefault(tile);
            if(count<=memory.Used.GetValueOrDefault(key))return false;
            memory.Used[key]=count;
        }
        if(w.Once)memory.Unlocked.Add(key);
        return true;
    }
}

// Absolute route time is separate from wall time. Clamp both simulation and
// look-ahead at the next stop. Reverse paths can visit a logical point twice.
internal sealed class WaypointSchedule
{
    private readonly Placement actor;
    private readonly int[] offsets;
    private readonly int cycle;
    private int index;
    private long lap;
    private long? arrived;
    internal long Limit {get;private set;}
    internal WalkStop? Speaking(long time)=>time==Limit&&actor.WalkStops![index].Wait.Line!=null?actor.WalkStops![index]:null;
    internal WaypointSchedule(Placement placement){
        actor=placement;
        var times=new int[placement.WalkPath!.Length];
        for(int i=0;i<times.Length;i++){times[i]=cycle;cycle+=placement.WalkTimes?[i]??1000;}
        offsets=placement.WalkStops!.Select(s=>times[s.Index]).ToArray();
        Limit=offsets[0];
    }
    // Only committed simulation time counts. Never start the timer from prediction frames.
    internal void Arrive(long now)=>arrived??=now;
    internal bool Release(long elapsed,long now,TestDungeonRun run,IEnumerable<TestDungeonRun> party){
        if(elapsed<Limit)return false;
        var stop=actor.WalkStops![index];
        arrived??=now;
        if(!(stop.Wait.Once&&run.WaypointState.Unlocked.Contains((actor.Id,stop.Point)))&&
            (now-arrived.Value<stop.Wait.Seconds*1000L||!run.MayDepart(actor,stop,party)))return false;
        arrived=null;
        do{
            if(++index==offsets.Length){index=0;lap+=cycle;}
            var next=actor.WalkStops[index];
            if(!next.Wait.Once||!run.WaypointState.Unlocked.Contains((actor.Id,next.Point))){
                Limit=lap+offsets[index];return true;
            }
        }while(actor.WalkStops[index]!=stop);
        Limit=long.MaxValue;
        return true;
    }
}

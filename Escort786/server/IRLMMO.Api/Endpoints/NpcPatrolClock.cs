using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace IRLMMO.Api.Endpoints;

// Access is serialized by the existing dungeon finder gate. The shared room owns the lifetime.
internal sealed class NpcPatrolClock
{
    private static readonly ConditionalWeakTable<object,Dictionary<string,NpcPatrolClock>> Rooms=new();
    internal static NpcPatrolClock For(object room,string id,long now){
        var clocks=Rooms.GetOrCreateValue(room);
        if(!clocks.TryGetValue(id,out var clock))clocks[id]=clock=new(now);
        return clock;
    }
    private readonly Dictionary<Guid,long> viewers=new();
    private long updated;
    private long elapsed;
    internal NpcPatrolClock(long now)=>updated=now;
    private WaypointSchedule? schedule;
    private long leadLimit=long.MaxValue;
    private int[]? arrivals;
    private bool combatHold;
    private long lastSpokenAt;
    private TestDungeonLayout.WalkStop? lastSpoken;
    internal long? StopAt {
        get {
            long cap=Math.Min(leadLimit,schedule?.Limit??long.MaxValue);
            return cap<long.MaxValue?cap:null;
        }
    }
    // Repeat the latest cue briefly after release so the first post-combat
    // snapshot can deliver it too. Clients deduplicate the authored point.
    internal TestDungeonLayout.WalkStop? Speaking=>elapsed-lastSpokenAt<=6000?lastSpoken:null;
    // Keep the escort within six route steps of party progress. Never skip a
    // pending stop or rewind the route if someone turns back for a lever.
    private void Pace(TestDungeonLayout.Placement actor,IEnumerable<TestDungeonRun> party){
        var path=actor.WalkPath!;
        if(arrivals==null){
            arrivals=new int[path.Length];leadLimit=0;
            for(int i=1;i<path.Length;i++)arrivals[i]=arrivals[i-1]+(actor.WalkTimes?[i-1]??1000);
        }
        foreach(var player in party){
            var cell=player.Position;
            int best=int.MaxValue,nearest=0;
            for(int i=0;i<path.Length;i++){
                int dx=path[i].X-cell.X,dy=path[i].Y-cell.Y,distance=dx*dx+dy*dy;
                if(distance<best){nearest=i;best=distance;}
            }
            leadLimit=Math.Max(leadLimit,arrivals[Math.Min(path.Length-1,nearest+6)]);
        }
    }
    internal bool Paused=>combatHold||viewers.Count!=0||StopAt==elapsed;
    internal long Observe(long now,TestDungeonLayout.Placement actor,TestDungeonRun run,IEnumerable<TestDungeonRun> party,bool escort=false){
        if(escort&&arrivals==null)Pace(actor,party);
        if(actor.WalkStops!=null)schedule??=new WaypointSchedule(actor);
        if(escort&&(combatHold||run.CombatEncounterId.HasValue)){
            updated=Math.Max(updated,now);
            combatHold=run.CombatEncounterId.HasValue;
            if(combatHold)return elapsed;
        }
        var time=Read(now);
        if(escort){
            Pace(actor,party);
            if(schedule?.Speaking(time) is {} line){lastSpoken=line;lastSpokenAt=time;}
        }
        if(viewers.Count==0)schedule?.Release(time,now,run,party);
        return time;
    }
    internal long Read(long now){
        if(now<=updated)return elapsed;
        var free=updated;
        if(viewers.Count!=0){
            foreach(var end in viewers.Values)free=Math.Max(free,end);
            if(free<=now)viewers.Clear();
            else foreach(var id in viewers.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())viewers.Remove(id);
        }
        var next=elapsed+Math.Max(0,now-free);
        if(StopAt is long limit&&schedule?.Limit==limit&&next>=limit)
            schedule!.Arrive(elapsed==limit?updated:now-(next-limit));
        elapsed=Math.Min(StopAt??long.MaxValue,next);
        updated=now;
        return elapsed;
    }
    internal bool Talk(Guid id,long now,bool renewOnly=false){
        Read(now);
        if(renewOnly&&!viewers.ContainsKey(id))return false;
        viewers[id]=now+20000;
        return true;
    }
    internal void Close(Guid id,long now){Read(now);viewers.Remove(id);}
    internal static int NearestStep(int count,int[]? times,long elapsed){
        if(times==null)return (int)((elapsed+500)/1000%count);
        long offset=elapsed%times.Sum();
        for(int i=0;i<count;i++){
            if(offset<times[i])return offset*2<times[i]?i:(i+1)%count;
            offset-=times[i];
        }
        return 0;
    }
    internal static string? Remark(string id,string[]? lines,long elapsed,bool paused,out long slot,int seconds=35){
        int seed=17;
        foreach(char c in id)seed=unchecked(seed*31+c)&int.MaxValue;
        var age=elapsed-2000-seed%3000;
        var interval=Math.Clamp(seconds,5,600)*1000L;
        slot=age/interval;
        if(paused||lines==null||lines.Length==0||age<0||age%interval>=5000)return null;
        var sequence=new Random(unchecked(seed+(int)(slot/lines.Length)));
        var order=Enumerable.Range(0,lines.Length).ToArray();
        for(int i=order.Length-1;i>0;i--){var j=sequence.Next(i+1);(order[i],order[j])=(order[j],order[i]);}
        return lines[order[slot%lines.Length]];
    }
}

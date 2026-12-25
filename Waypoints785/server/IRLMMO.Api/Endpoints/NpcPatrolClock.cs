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
    internal long? StopAt=>schedule is {Limit:<long.MaxValue}?schedule.Limit:null;
    internal bool Paused=>viewers.Count!=0||StopAt==elapsed;
    internal long Observe(long now,TestDungeonLayout.Placement actor,TestDungeonRun run,IEnumerable<TestDungeonRun> party){
        if(actor.WalkStops!=null)schedule??=new WaypointSchedule(actor);
        var time=Read(now);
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
        if(StopAt is long limit&&next>=limit)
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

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
    internal bool Paused=>viewers.Count!=0;
    internal long Read(long now){
        if(now<=updated)return elapsed;
        var free=updated;
        if(Paused){
            foreach(var end in viewers.Values)free=Math.Max(free,end);
            if(free<=now)viewers.Clear();
            else foreach(var id in viewers.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())viewers.Remove(id);
        }
        elapsed+=Math.Max(0,now-free);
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
    internal static string? Remark(string id,string[]? lines,long elapsed,bool paused,out long slot){
        int seed=17;
        foreach(char c in id)seed=unchecked(seed*31+c)&int.MaxValue;
        var age=elapsed-8000-seed%17000;
        slot=age/35000;
        if(paused||lines==null||lines.Length==0||age<0||age%35000>=3500)return null;
        var sequence=new Random(unchecked(seed+(int)(slot/lines.Length)));
        var order=Enumerable.Range(0,lines.Length).ToArray();
        for(int i=order.Length-1;i>0;i--){var j=sequence.Next(i+1);(order[i],order[j])=(order[j],order[i]);}
        return lines[order[slot%lines.Length]];
    }
}

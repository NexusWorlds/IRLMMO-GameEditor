using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using V=System.Numerics.Vector2;
using Cell=IRLMMO.Api.Endpoints.TestDungeonLayout.Cell;
using Actor=IRLMMO.Api.Endpoints.TestDungeonLayout.Placement;
namespace IRLMMO.Api.Endpoints;

// One simulation per encounter per room, serialized by the finder gate.
// Clients interpolate the same samples the server uses for range and line of sight.
internal sealed class EnemyPatrol
{
    private static readonly ConditionalWeakTable<object,Dictionary<string,EnemyPatrol>> Rooms=new();
    internal static void ResetSpawn(object room, string leader)
    {
        if (Rooms.TryGetValue(room, out var patrols)) patrols.Remove(leader);
    }
    internal static EnemyPatrol For(object room,TestDungeonLayout map,Actor member,long now){
        var groups=Rooms.GetOrCreateValue(room);
        string key=member.PatrolLeader??member.Id;
        if(!groups.TryGetValue(key,out var patrol))groups[key]=patrol=new(map,key,now);
        return patrol;
    }
    private readonly TestDungeonLayout map;
    private readonly Actor[] team;
    private readonly int[] ends;
    private readonly int[] phase;
    private readonly Dictionary<Cell,bool> ground=[];
    private readonly List<Frame> frames=[];
    private sealed record Frame(long Stamp,long Route,V[] Pos,V[] Velocity,V Heading,float Pace);
    private long lastContact,started,restUntil;
    private Guid? target;
    private Cell? goal;
    private bool fighting,returning;
    private const int Step=100;
    internal EnemyPatrol(TestDungeonLayout layout,string key,long now){
        map=layout;
        team=map.AmbientNpcs.Where(o=>o.Id==key||o.PatrolLeader==key).OrderBy(o=>o.Id==key?0:1).ToArray();
        var lead=team[0];
        int total=0;
        ends=Enumerable.Range(0,lead.WalkPath!.Length).Select(i=>total+=lead.WalkTimes?[i]??1000).ToArray();
        phase=team.Select(o=>o.Id.Aggregate(17,(n,c)=>unchecked(n*31+c)&int.MaxValue)%2903).ToArray();
        var pos=team.Select(o=>Point(o.Cell)).ToArray();
        frames.Add(new(now,0,pos,new V[team.Length],Point(lead.WalkPath[1])-pos[0],0));
    }
    private static Cell Tile(V p)=>new((int)MathF.Floor(p.X+.5f),(int)MathF.Floor(p.Y+.5f));
    private static V Point(Cell p)=>new(p.X,p.Y);
    private V OnRoute(long elapsed){
        int time=(int)(elapsed%ends[^1]);
        int i=Array.BinarySearch(ends,time+1);if(i<0)i=~i;
        int start=i==0?0:ends[i-1];
        var path=team[0].WalkPath!;
        return V.Lerp(Point(path[i]),Point(path[(i+1)%path.Length]),(time-start)/(float)(ends[i]-start));
    }
    private static readonly Cell[] Directions=[new(0,-1),new(-1,0),new(1,0),new(0,1)];
    private static readonly HashSet<string> Closed=[];
    private bool Floor(Cell p){
        if(!ground.TryGetValue(p,out bool ok))ground[p]=ok=map.CanWalk(p,Closed)&&!map.Map.Objects.Any(o=>o.Kind==4&&o.Covers(p));
        return ok;
    }
    private bool Clear(V a,V b){
        var start=Tile(a);
        var stop=Tile(b);
        if(start==stop)return true;
        if(!Floor(stop))return false;
        if(Math.Abs(start.X-stop.X)+Math.Abs(start.Y-stop.Y)==1)return true;
        if(Math.Abs(start.X-stop.X)>1||Math.Abs(start.Y-stop.Y)>1)return map.HasLineOfSight(start,stop,Closed);
        return Floor(new(start.X,stop.Y))&&Floor(new(stop.X,start.Y));
    }
    private readonly Dictionary<(Cell,Cell),Cell> bends=[];
    private V Toward(V a,V b,float speed){
        var start=Tile(a);var stop=Tile(b);
        if(!Clear(a,b)){
            if(!bends.TryGetValue((start,stop),out var bend)){
                var via=new Dictionary<Cell,Cell>{{start,start}};
                var queue=new Queue<Cell>();queue.Enqueue(start);
                while(queue.TryDequeue(out var p)&&!via.ContainsKey(stop)&&via.Count<=1024){
                    foreach(var d in Directions){
                        var next=new Cell(p.X+d.X,p.Y+d.Y);
                        if(via.ContainsKey(next)||!Floor(next))continue;
                        via.Add(next,p);queue.Enqueue(next);
                    }
                }
                if(!via.ContainsKey(stop))return V.Zero;
                if(bends.Count>2048)bends.Clear();
                for(var node=stop;node!=start;node=via[node])bends[(via[node],stop)]=node;
                bend=bends[(start,stop)];
            }
            b=Point(bend);
        }
        return Limit((b-a)*10,speed);
    }
    private static V Limit(V v,float speed)=>v*(speed/Math.Max(speed,v.Length()));
    private V Legal(V a,V delta){
        if(Clear(a,a+delta))return delta;
        var x=new V(delta.X,0);if(Clear(a,a+x)&&x.LengthSquared()>.00001f)return x;
        var y=new V(0,delta.Y);return Clear(a,a+y)?y:V.Zero;
    }
    private Frame Next(Frame prev){
        var pos=new V[team.Length];var velocity=new V[team.Length];
        long now=prev.Stamp+Step;
        long route=prev.Route;
        var lead=prev.Pos[0];
        if(goal is {} tile){
            var destination=Point(tile);
            var distance=(lead-destination).Length();
            pos[0]=lead+Legal(lead,Toward(lead,destination,2.4f)*Math.Clamp((distance-.70f)/2.4f,0,.1f));
        }else if(returning&&V.Distance(lead,OnRoute(route))>.001f){
            pos[0]=lead+Legal(lead,Toward(lead,OnRoute(route),2f)*.1f);
        }else{
            route+=Step;pos[0]=OnRoute(route);
        }
        velocity[0]=(pos[0]-lead)*10;
        var speed=velocity[0].Length();
        var heading=speed>.01f?velocity[0]/speed:prev.Heading;
        var pace=prev.Pace+(speed-prev.Pace)*.699f;
        for(int i=1;i<team.Length;i++){
            var a=prev.Pos[i];
            var v=Steer(i,prev,heading,pace,now);
            var step=Legal(a,v*.1f);
            pos[i]=a+step;velocity[i]=step*10;
        }
        return new(now,route,pos,velocity,heading,pace);
    }
    // PetFormation.RearMotion assistant weights in 60 steering units per tile.
    // Only velocity responds to heading. No follower position rotates around a turn.
    private V Steer(int i,Frame prev,V f,float speed,long now){
        const float scale=60;
        var a=prev.Pos[i];var lead=prev.Pos[0];
        var offset=(a-lead)*scale;var radius=Math.Max(.001f,offset.Length());
        var side=new V(-f.Y,f.X);
        float along=V.Dot(offset,f),cross=V.Dot(offset,side);
        float pace=speed*scale;
        var clock=(now%10000000)*.001f+phase[i]*.017f;
        var keep=65+14*phase[i]/2903f;
        var desire=keep+12*MathF.Sin(clock*(1.33f+phase[i]*.00021f));
        var behind=Math.Clamp((-along-33)/26,0,1);
        var seek=Math.Clamp((radius-desire)*4.3f,0,pace+76)*behind;
        var align=pace*.29f*behind*Math.Clamp((radius-keep+12)/17,0,1);
        var drift=17*MathF.Sin(clock*1.9f)*behind;
        if(along> -18&&along<Math.Max(65,pace*.74f)&&Math.Abs(cross)<46)
            drift+=(Math.Abs(cross)<.01f?(i%2==0?1:-1):Math.Sign(cross))*Math.Min(190,(46-Math.Abs(cross))*12);
        var desired=-offset/radius*seek+f*align+side*drift;
        bool bend=!Clear(a,lead);
        bool narrow=!Floor(Tile(a+side*.9f))&&!Floor(Tile(a-side*.9f));
        if(bend||radius>180)desired=Toward(a,lead,speed+1.2f)*scale;
        else if(narrow)desired=f*Math.Clamp((-along-44*i)*5+pace,0,pace+76)-side*cross*6;
        if(radius<40)desired+=offset/radius*((40-radius)*10);
        for(int j=1;j<team.Length;j++){
            if(i==j)continue;
            var delta=(a-prev.Pos[j])*scale;float distance=delta.Length();
            if(distance>=56)continue;
            if(distance<.001f){delta=new V(i<j?-1:1,0);distance=1;}
            var unit=delta/distance;
            float closing=Math.Clamp(-V.Dot(prev.Velocity[i]-prev.Velocity[j],unit)*scale,0,175);
            desired+=unit*Math.Min(208,(56-distance)*7.5f*44/distance+closing*Math.Min(1,(56-distance)/12)*.81f);
        }
        if(!bend&&radius<=180)desired-=f*Math.Max(0,V.Dot(desired,f)-Math.Max(0,-along-46)*12);
        float response=1-MathF.Exp(-.1f*(13+phase[i]*.0015f));
        return Limit(V.Lerp(prev.Velocity[i],desired/scale,response),speed+130/scale);
    }
    private void ResetFuture(){
        if(frames.Count>1)frames.RemoveRange(1,frames.Count-1);
    }
    private void Advance(long now){
        if(fighting||now-frames[0].Stamp>4000){
            ResetFuture();frames[0]=frames[0] with {Stamp=now};return;
        }
        while(frames[0].Stamp+Step<=now){
            if(frames.Count==1)frames.Add(Next(frames[0]));
            frames.RemoveAt(0);
        }
    }
    private V Current(int i,long now){
        Advance(now);
        if(fighting)return frames[0].Pos[i];
        if(frames.Count<2)frames.Add(Next(frames[0]));
        return V.Lerp(frames[0].Pos[i],frames[1].Pos[i],Math.Clamp((now-frames[0].Stamp)/100f,0,1));
    }
    internal object Row(Actor actor,long now){
        Advance(now);
        var i=Array.FindIndex(team,m=>m.Id==actor.Id);
        if(!fighting)while(frames.Count<14)frames.Add(Next(frames[^1]));
        return new {actor.Id,elapsed=frames[0].Route,paused=fighting,stepMs=Step,travel=now-frames[0].Stamp,
            pursuit=frames.Select(frame=>new{x=Math.Round(frame.Pos[i].X,3),y=Math.Round(frame.Pos[i].Y,3)}).ToArray()};
    }
    internal bool Near(TestDungeonRun run,Actor actor,double meters,long now){
        var p=Current(Array.FindIndex(team,m=>m.Id==actor.Id),now);
        var size=map.Map.MetersPerTile;
        double dx=(p.X+.5)*size-run.XCm/100d,dy=-(p.Y+.5)*size-run.YCm/100d;
        return dx*dx+dy*dy<=meters*meters&&map.HasLineOfSight(Tile(p),run.Position,run.Open);
    }
    internal void Engage(long now){
        if(fighting)return;
        Advance(now);
        var live=Enumerable.Range(0,team.Length).Select(i=>Current(i,now)).ToArray();
        ResetFuture();frames[0]=frames[0] with {Pos=live,Stamp=now};
        fighting=true;target=null;goal=null;
    }
    private void Return(long now){
        ResetFuture();fighting=false;target=null;goal=null;returning=true;restUntil=now+2000;
    }
    internal Actor? Tick(TestDungeonRun run,Guid viewer,long now,bool acquire){
        Advance(now);
        if(team.Any(a=>run.RoomEnemies?.At(a.Id)!=null||run.CombatPlacements.Contains(a.Id)&&run.CombatEncounterId.HasValue)){
            Engage(now);return null;
        }
        if(fighting||target!=null&&(now-lastContact>5000||now-started>12000))Return(now);
        if(returning&&V.Distance(frames[0].Pos[0],OnRoute(frames[0].Route))<.001f)returning=false;
        if(!acquire||now<restUntil||target!=null&&target!=viewer)return null;
        bool Live(Actor a)=>!run.EnemyGone(a.Id);
        if(target==null){
            if(!team.Any(a=>Live(a)&&a.AggroMeters>0&&Near(run,a,a.AggroMeters,now)))return null;
            target=viewer;started=now;
        }
        lastContact=now;
        var tile=map.Map.MetersPerTile;
        var close=team.FirstOrDefault(a=>Live(a)&&Near(run,a,tile*1.35,now));
        if(close!=null)return close;
        if(!team.Any(a=>Live(a)&&Near(run,a,Math.Max(tile*4,a.AggroMeters*2),now))){
            Return(now);return null;
        }
        if(goal!=run.Position){goal=run.Position;ResetFuture();}
        return null;
    }
}

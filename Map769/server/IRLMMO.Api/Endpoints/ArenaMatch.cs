using System.Numerics;
using IRLMMO.Activities;

namespace IRLMMO.Api.Endpoints;

internal sealed record Contestant(Guid Id,string Name,Guid[] Party,Guid? Guild);
internal sealed record ArenaInput(double X,double Y,string Action="",int Pile=-1);
internal sealed class ArenaMatch
{
    internal sealed class Player(Contestant who,int team,Vector2 pos){
        internal readonly Contestant Who=who;
        internal readonly int Team=team;
        internal Vector2 At=pos,Move;
        internal int Ammo,Hits,Points,Thrown,Freezes,Rescues,Ice,Shield,Cooldown,Collect,Rescue,Idle,Active,Pickups,TimesFrozen;
        internal int Pile=-1,Rescuer=-1;
        internal bool Left=false;
        internal float Best;
        internal HashSet<int> Participation=[];
    }
    internal sealed class Pile(Vector2 pos,int count){
        internal Vector2 At=pos;
        internal int Count=count,Delay;
        internal bool Dropped;
    }
    sealed record Shot(int Id,int Owner,Vector2 Start,Vector2 Direction,int Born);
    internal readonly Guid Id=Guid.NewGuid();
    internal readonly ArenaRules Rules;
    internal readonly Player[] Players;
    internal readonly string Mode;
    internal readonly Dictionary<int,Pile> Piles=[];
    internal readonly Dictionary<int,int> Walls=[];
    readonly List<Shot> shots=[];
    readonly List<object> effects=[];
    readonly Random rng;
    int sequence,drop=1000;
    internal int Time,Remaining;
    internal bool Overtime,Done;
    internal readonly int[] Scores;
    internal int Winner=-1;
    internal ArenaMatch(ArenaRules rules,string mode,Contestant[] blue,Contestant[] red,Random? random=null){
        rules.Validate();
        if(!rules.Allows(mode))throw new ArgumentException("Disabled queue mode.");
        Rules=rules; Mode=mode; rng=random??Random.Shared;Remaining=rules.Seconds*1000;
        var cells=string.Concat(rules.Rows);
        var left=new Queue<Vector2>();var right=new Queue<Vector2>();
        for(int i=0;i<cells.Length;i++){
            var pos=new Vector2(i%Rules.Columns+.5f,i/Rules.Columns+.5f);
            switch(cells[i]){
                case 'A':left.Enqueue(pos);break;
                case 'B':right.Enqueue(pos);break;
                case 'o':Piles[i]=new(pos,rng.Next(1,4)){Delay=rng.Next(4)==0?rng.Next(10,80)*50:0};break;
                case 'W':Walls[i]=rules.WallHits;break;
            }
        }
        if(mode=="duel"){
            if(blue.Length!=1||red.Length!=1)throw new ArgumentException("A duel needs one player on each side.");
            // Pick the central authored pair, including on asymmetric custom maps.
            while(left.Count>rules.TeamSize-rules.TeamSize/2)left.Dequeue();
            while(right.Count>rules.TeamSize-rules.TeamSize/2)right.Dequeue();
        }
        Players=blue.Concat(red).Select((p,i)=>new Player(p,mode=="solo"?i:i<blue.Length?0:1,
            (mode=="solo"?i%2==0:i<blue.Length)?left.Dequeue():right.Dequeue())).ToArray();
        Scores=new int[mode=="solo"?Players.Length:2];
    }
    static double R(float n)=>Math.Round(n,3);
    void Fx(string kind,Vector2 p,int owner=-1)=>effects.Add(new{kind,x=R(p.X),y=R(p.Y),owner});
    bool Block(int tile)=>Rules.Rows[tile/Rules.Columns][tile%Rules.Columns] is '#' or 'T'||Walls.GetValueOrDefault(tile)>0;
    int Obstacle(Vector2 at,float radius){
        for(int y=(int)(at.Y-radius);y<=(int)(at.Y+radius);y++)
            for(int x=(int)(at.X-radius);x<=(int)(at.X+radius);x++){
                if(x<0||x>=Rules.Columns||y<0||y>=Rules.Height)return 0;
                if(Block(x+y*Rules.Columns))return x+y*Rules.Columns;
            }
        return -1;
    }
    bool Close(Vector2 a,Vector2 b){
        if(Vector2.DistanceSquared(a,b)>1.45f*1.45f)return false;
        for(int j=1;j<15;j++)if(Obstacle(Vector2.Lerp(a,b,j/15f),.02f)>=0)return false;
        return true;
    }
    static void Cancel(Player p){p.Pile=-1;p.Collect=0;}
    internal void Input(int i,ArenaInput input){
        var p=Players[i];
        if(Done||p.Left||p.Ice>0||!double.IsFinite(input.X)||!double.IsFinite(input.Y)||
           Math.Abs(input.X)>100||Math.Abs(input.Y)>100)return;
        var dir=new Vector2((float)input.X,(float)input.Y);
        if(dir.LengthSquared()>1)dir=Vector2.Normalize(dir);
        if(input.Action=="move"){
            p.Move=dir;p.Idle=0;
            if(dir.LengthSquared()>.01f)Cancel(p);
        }else if(input.Action=="take"){
            if(p.Pile!=-1||p.Ammo>=Rules.Capacity||!Piles.TryGetValue(input.Pile,out var pile)||pile.Delay>0||
                !Close(p.At,pile.At))return;
            p.Move=default;p.Pile=input.Pile;p.Collect=Rules.PickupMs;p.Shield=0;
        }else if(input.Action=="throw"&&p.Pile<0&&p.Ammo>0&&p.Cooldown<=0&&dir.LengthSquared()>.0001f){
            p.Ammo--;p.Thrown++;p.Cooldown=Rules.CooldownMs;p.Shield=0;
            shotVersion++;shots.Add(new(++sequence,i,p.At,Vector2.Normalize(dir),Time));Fx("throw",p.At,i);
            p.Participation.Add(Time/10000);
        }
    }
    void Thaw(Player p){
        p.Hits=p.Ice=p.Rescue=0;p.Rescuer=-1;p.Shield=Rules.ShieldMs;Fx("thaw",p.At);
    }
    void Hit(Player p,Shot s,Vector2 point){
        var shooter=Players[s.Owner];
        shooter.Points++;Scores[shooter.Team]++;
        shooter.Best=Math.Max(shooter.Best,Vector2.Distance(s.Start,point));
        Fx("hit",point,s.Owner);Cancel(p);
        if(p.Ice>0||++p.Hits<Rules.FreezeHits)return;
        p.TimesFrozen++;shooter.Freezes++;p.Ice=Mode is "solo" or "duel"?Math.Min(4000,Rules.FrozenMs):Rules.FrozenMs;
        p.Move=default;Fx("freeze",p.At);
        if(p.Ammo>0){pileVersion++;Piles[drop++]=new(p.At,p.Ammo){Dropped=true};p.Ammo=0;}
    }
    void AdvancePlayer(Player p){
        if(p.Left)return;
        p.Idle+=50;if(p.Idle>350)p.Move=default;
        p.Shield=Math.Max(0,p.Shield-50);p.Cooldown=Math.Max(0,p.Cooldown-50);
        if(p.Ice>0){
            if((p.Ice-=50)<=0){Thaw(p);return;}
            int helper=Array.FindIndex(Players,h=>!h.Left&&h.Team==p.Team&&h.Ice==0&&h.Pile<0&&
                h.Move.LengthSquared()<.01f&&h.Cooldown==0&&Close(h.At,p.At));
            if(helper<0||helper!=p.Rescuer)p.Rescue=0;
            p.Rescuer=helper;
            if(helper>=0&&(p.Rescue+=50)>=Rules.RescueMs){
                Players[helper].Rescues++;Players[helper].Participation.Add(Time/10000);Thaw(p);
            }
            return;
        }
        if(p.Pile>=0){
            if(!Piles.TryGetValue(p.Pile,out var pile)||pile.Delay>0||!Close(p.At,pile.At)){Cancel(p);return;}
            if((p.Collect-=50)<=0){
                p.Ammo=Math.Min(Rules.Capacity,p.Ammo+pile.Count);p.Pickups++;pileVersion++;Fx("pickup",p.At);
                if(pile.Dropped)Piles.Remove(p.Pile);
                else {pile.Count=rng.Next(1,4);pile.Delay=rng.Next(60,161)*50;}
                Cancel(p);
            }
        }else if(p.Move.LengthSquared()>.0001f){
            var step=p.Move*Rules.RunSpeed*.05f;
            var x=p.At+new Vector2(step.X,0);
            if(Obstacle(x,.28f)<0)p.At=x;
            var y=p.At+new Vector2(0,step.Y);
            if(Obstacle(y,.28f)<0)p.At=y;
        }
    }
    bool Travel(Shot s){
        float end=(Time-s.Born)*Rules.Speed/1000f;
        float start=end-Rules.Speed*.05f;
        // Substeps are smaller than both the projectile radius and the narrowest wall.
        for(int n=0;n<=12;n++){
            float d=Math.Min(Rules.Range,start+Rules.Speed*.05f*n/12);
            var point=s.Start+s.Direction*d;
            int tile=Obstacle(point,.09f);
            if(tile>=0){
                if(Walls.ContainsKey(tile))wallVersion++;
                if(Walls.ContainsKey(tile)&&--Walls[tile]==0){
                    Walls[tile]=-Rules.RebuildSeconds*1000;Fx("crack",point);
                }
                Fx("miss",point);return true;
            }
            foreach(var p in Players){
                if(p.Left||p.Team==Players[s.Owner].Team||p.Shield>0)continue;
                var delta=Vector2.Abs(p.At-point);delta.Y=Math.Max(0,delta.Y-.16f);
                if(delta.LengthSquared()<=.38f*.38f){Hit(p,s,point);return true;}
            }
            if(d>=Rules.Range){Fx("miss",point);return true;}
        }
        return false;
    }
    internal void Tick(){
        if(Done)return;
        if(Mode=="duel"&&Players.Any(p=>p.Left)){
            Winner=Array.FindIndex(Players,p=>!p.Left);Done=true;return;
        }
        Time+=50;Remaining-=50;
        foreach(var pile in Piles.Values)if(pile.Delay>0&&(pile.Delay-=50)==0)pileVersion++;
        foreach(var tile in Walls.Keys.ToArray())if(Walls[tile]<0&&(Walls[tile]+=50)>=0){
            var c=new Vector2(tile%Rules.Columns+.5f,tile/Rules.Columns+.5f);
            wallVersion++;Walls[tile]=Players.Any(p=>!p.Left&&Math.Abs(p.At.X-c.X)<.8&&Math.Abs(p.At.Y-c.Y)<.8)?-500:Rules.WallHits;
        }
        foreach(var p in Players)AdvancePlayer(p);
        if(shots.RemoveAll(Travel)>0)shotVersion++;
        if(Remaining>0&&!Overtime)return;
        var best=Scores.Max();
        if(Scores.Count(x=>x==best)==1){Winner=Array.IndexOf(Scores,best);Done=true;}
        else if(Remaining<=0){if(Overtime)Done=true;else {Overtime=true;Remaining=30000;}}
    }
    internal bool Eligible(Player p)=>Done&&!p.Left&&Mode!="practice"&&
        (Mode!="duel"||Players.All(other=>other.Thrown>0))&&p.Active>=Rules.Seconds*500&&
        p.Participation.Count>=Math.Max(3,Rules.Seconds/30)&&(p.Pickups>0||p.Rescues>0);
    int lastPileVersion=-1,lastWallVersion=-1,lastShotVersion=-1;
    int pileVersion,wallVersion,shotVersion;
    internal object State(bool full=false){
        full|=Time%1000==0;
        bool pilesChanged=full||lastPileVersion!=pileVersion;
        bool wallsChanged=full||lastWallVersion!=wallVersion;
        bool shotsChanged=full||lastShotVersion!=shotVersion;
        lastPileVersion=pileVersion;lastWallVersion=wallVersion;lastShotVersion=shotVersion;
        var batch=effects.ToArray();effects.Clear();
        return new{time=Time,remaining=Remaining,overtime=Overtime,done=Done,winner=Winner,scores=Scores,
            players=Players.Select(p=>new{x=R(p.At.X),y=R(p.At.Y),team=p.Team,hits=p.Hits,ammo=p.Ammo,
                ice=p.Ice,shield=p.Shield,cd=p.Cooldown,take=p.Collect,rescue=p.Rescue,score=p.Points,
                frozen=p.Freezes,thaws=p.Rescues,throws=p.Thrown,best=R(p.Best),left=p.Left}).ToArray(),
            piles=!pilesChanged?null:Piles.Where(k=>k.Value.Delay<=0).Select(k=>new{id=k.Key,x=R(k.Value.At.X),y=R(k.Value.At.Y),n=k.Value.Count}).ToArray(),
            walls=!wallsChanged?null:Walls.Select(w=>new[]{w.Key,Math.Max(0,w.Value)}).ToArray(),
            shots=!shotsChanged?null:shots.Select(s=>new{id=s.Id,x=R(s.Start.X),y=R(s.Start.Y),dx=R(s.Direction.X),dy=R(s.Direction.Y),born=s.Born}).ToArray(),fx=batch};
    }
}

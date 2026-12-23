namespace IRLMMO.GameEditor;

// A fixed 50 ms simulation step keeps a replay independent of WPF frame rate.
// These numbers exercise the layout. No server transactions or balance rules live here.
internal sealed partial class CombatFight
{
    internal static readonly string[] Scenarios=["Skirmish","Boss + loot","Dungeon"];
    internal sealed class Unit(string name,int index,int max,bool foe=false,bool pet=false)
    {
        internal readonly string Name=name;
        internal readonly int Index=index,Max=max;
        internal readonly bool Foe=foe,Pet=pet;
        internal int HP=max,Shield,Mana=100,Next,Focus,CastEnd,CastLength,Blessing,Curse,Stack,LastHit=-100;
        internal string Cast="",CastIcon="",Effect="Resolve";
        internal int Damage,Healing,Taken,Absorbed,Blocked,Granted,Peak,Overheal,Interrupts;
        internal bool Alive=>HP>0;
        internal double Health=>(double)HP/Max;
    }
    internal record Line(int At,string Message,string Color,Unit? Victim=null,string Float="",bool Big=false,int Lane=0);
    internal readonly List<Line> History=[];
    internal readonly List<Line> Floating=[];
    internal readonly Unit[] Team,Foes;
    internal readonly Unit?[] Pets;
    internal readonly CombatPreview Setup;
    internal readonly CombatData.Profile Profile;
    internal readonly CombatCanvas.SampleAbility[] Moves;
    internal readonly int Scenario;
    internal readonly int[] Cooldowns=new int[8];
    internal int Tick,Duration,Target,Ally,Global,Potions=2,Roll,PassAt,ConfirmUntil,RetreatAt;
    internal bool Auto=true;
    internal string Scene="",LastAction="Ready",Winner="—";
    internal bool Running=>Scene=="";
    internal bool Advancing=>Running || Scene is "Loot roll" or "Roll result";
    internal Unit Me=>Team[0];
    internal Unit Selected=>Foes[Target];
    internal Unit? Caster=>Foes.Where(x=>x.Alive && x.CastEnd>Tick).OrderBy(x=>x.CastEnd).FirstOrDefault();
    internal bool Boss=>Scenario==1;
    internal bool Eruption=>Foes[0].Alive && Foes[0].Cast=="Eruption" && Foes[0].CastEnd>Tick;
    private readonly double textSpeed;
    private bool erupted;
    private int strikes,ordersUntil,tauntUntil,sequence;
    internal double Seconds=>Duration/20d;
    internal string TimeStamp=>Stamp(Duration);
    internal static string Stamp(int time)=>$"{time/1200:00}:{time/20%60:00}";
    internal const string Red="#FF8D78",Gold="#FFDB75",Green="#72E5AD",Blue="#80D6FF",White="#E9EFF7";
    internal CombatFight(CombatCanvas canvas,int scenario)
    {
        Setup=canvas.Preview;Scenario=scenario;textSpeed=canvas.Feedback.Speed;
        Profile=CombatData.Classes[Setup.ClassIndex];
        Moves=Enumerable.Range(0,8).Select(canvas.Equipped).ToArray();
        Team=Enumerable.Range(0,Setup.Party).Select(i=>new Unit(CombatCanvas.Names[i],i,1250){Next=22+i*4}).ToArray();
        Pets=Team.Select(u=>canvas.PetFor("party.classPet.sprite",u.Index) is {} p?
            new Unit(p.Name,u.Index,p.Max,pet:true){Next=15+u.Index*4}:null).ToArray();
        if(Setup.Low)Me.HP=175;
        if(Setup.Buffs){Me.Shield=120;Me.Blessing=200;}
        if(Profile.Id=="dark_knight")Me.Mana=20;
        int strength=1250+430*(Team.Length-1);
        Foes=Enumerable.Range(0,Setup.Enemies).Select(i=>new Unit(CombatCanvas.Opponents[i],i,
            i==0?strength*(Boss?5:Scenario==2?3:2):strength/2,true){Next=10+15*i,Focus=i%Team.Length}).ToArray();
        if(Setup.Debuffs){Selected.Curse=120;Selected.Stack=1;}
        if(Boss){Selected.Shield=240;Selected.Blessing=160;}
        Note(Scenarios[Scenario]+" started",Gold);
    }

    internal void Note(string message,string color=White,Unit? victim=null,string floating="",bool big=false)
    {
        var entry=new Line(Tick,message,color,victim,floating,big,victim==null?0:sequence++%3);
        History.Add(entry);
        if(History.Count>240)History.RemoveAt(0);
        if(victim!=null && floating!="")Floating.Add(entry);
    }
    private void Hit(Unit source,Unit victim,int power,string move,bool canDodge=true)
    {
        if(!victim.Alive)return;
        int turn=++strikes;
        if(canDodge && turn%13==0){Note(victim.Name+" dodged "+move,Blue,victim,"Dodge");return;}
        bool crit=canDodge && turn%6==0;
        if(source.Blessing>Tick)power=power*11/10;
        if(crit)power=power*17/10;
        if(source.Foe && Tick>1800)power*=3;
        int block=Math.Min(victim.Shield,power);
        if(block>0){
            victim.Shield-=block;victim.Absorbed+=block;source.Blocked+=block;
            Note(victim.Name+" absorbed "+block,Blue,victim,"Block "+block);
        }
        int amount=Math.Min(victim.HP,power-block);
        if(amount<=0)return;
        victim.HP-=amount;victim.Taken+=amount;victim.LastHit=Tick;
        source.Damage+=amount;source.Peak=Math.Max(source.Peak,amount);
        Note($"{source.Name} · {move} → {victim.Name}  −{amount}"+(crit?"!":""),crit?Gold:victim.Foe?White:Red,
            victim,"−"+amount+(crit?"!":""),crit);
        if(!victim.Alive){
            victim.CastEnd=0;victim.Shield=0;victim.Blessing=victim.Curse=0;
            Note(victim.Name+" down",Gold,victim,"Down",true);
            if(victim==Selected && Foes.Any(f=>f.Alive))Target=Array.FindIndex(Foes,f=>f.Alive);
            if(victim==Me && Team.Length>1)Note("Rowan is down. Allies continue fighting.",Gold);
        }
    }
    private void Heal(Unit source,Unit recipient,int amount,string move)
    {
        if(!recipient.Alive)return;
        int actual=Math.Min(amount,recipient.Max-recipient.HP);
        source.Healing+=actual;source.Overheal+=amount-actual;recipient.HP+=actual;
        Note($"{source.Name} · {move} → {recipient.Name}  +{actual}",Green,recipient,actual>0?"+"+actual:"Full");
    }
    private void Ward(Unit source,Unit recipient,int amount,string effect)
    {
        int granted=Math.Min(amount,recipient.Max-recipient.Shield);
        recipient.Shield+=granted;source.Granted+=granted;recipient.Blessing=Tick+200;recipient.Effect=effect;
        Note($"{recipient.Name} · {effect} +{granted}",Blue,recipient,"Shield +"+granted);
    }
    private void Mark(Unit u)
    {
        u.Stack=u.Curse>Tick?Math.Min(3,u.Stack+1):1;u.Curse=Tick+160;
    }

    internal void Advance(int ticks)
    {
        for(int i=0;i<ticks && Advancing;i++){
            ++Tick;
            Floating.RemoveAll(l=>(Tick-l.At)*textSpeed>=(l.Big?25:21));
            if(!Running){
                if(Tick>=PassAt)AfterRoll();
                continue;
            }
            Duration=Tick;
            if(RetreatAt>0 && Tick>=RetreatAt){End("Retreated");continue;}
            foreach(var u in Team.Concat(Foes).Concat(Pets.OfType<Unit>()).Where(u=>u.Alive)){
                if(u.Blessing<=Tick)u.Shield=0;
                if(Tick%20==0 && u!=Me)u.Mana=Math.Min(100,u.Mana+5);
                if(Tick%40==0 && u.Curse>Tick)Hit(u.Foe?Me:Foes[0],u,14*u.Stack,"Burn",false);
            }
            if(Tick%20==0)Me.Mana=Profile.Id=="dark_knight"?Math.Max(0,Me.Mana-3):Math.Min(100,Me.Mana+4);
            if(CheckEnd())continue;
            if(Auto && Me.Alive && RetreatAt==0 && ConfirmUntil<=Tick)PlayAuto();
            if(CheckEnd())continue;
            foreach(var a in Team.Skip(1).Where(a=>a.Alive && a.Next<=Tick)){
                a.Next=Tick+39+a.Index;
                var weak=Team.Where(u=>u.Alive).MinBy(u=>u.Health)!;
                if(a.Index==1 && weak.Health<.65 && a.Mana>=15){
                    Heal(a,weak,185,"Mend");a.Mana-=15;a.Cast="Mend";
                }else{Hit(a,Selected,83,"Strike");a.Cast="Strike";}
            a.CastLength=14;a.CastEnd=Tick+a.CastLength;
                if(CheckEnd())break;
            }
            if(!Running)continue;
            foreach(var pet in Pets.OfType<Unit>().Where(p=>p.Alive && Team[p.Index].Alive && p.Next<=Tick)){
                pet.Next=Tick+43;
                Hit(pet,Selected,pet.Index==0 && ordersUntil>Tick?105:51,"Attack");
                if(CheckEnd())break;
            }
            if(!Running)continue;
            foreach(var foe in Foes.Where(f=>f.Alive)){
                EnemyTurn(foe);
                if(CheckEnd())break;
            }
            if(Running && Tick>=2400)End("Defeat");
        }
    }
    private void EnemyTurn(Unit foe)
    {
        if(Boss && foe==Foes[0] && !erupted && foe.Health<=.18){
            erupted=true;foe.Cast="Eruption";foe.CastLength=90;foe.CastEnd=Tick+90;
            Note("Eruption · party-wide attack",Gold);return;
        }
        if(foe.CastEnd>0){
            if(Tick<foe.CastEnd)return;
            foe.CastEnd=0;
            var u=Team[foe.Focus];
            if(foe.Cast=="Eruption"){
                foreach(var ally in Team.Where(a=>a.Alive))Hit(foe,ally,390,"Eruption",false);
            }else if(u.Alive){
                int hit=foe.Index==0?(Boss?174:126):74;
                Hit(foe,u,hit,foe.Cast);
                if(u.Alive && foe.Cast=="Scorch")Mark(u);
                if(Pets[u.Index] is {Alive:true} pet)Hit(foe,pet,hit/3,"Splash",false);
            }
            foe.Next=Tick+22+foe.Index*3;
            return;
        }
        if(Tick<foe.Next)return;
        var live=Team.Where(t=>t.Alive).ToArray();
        if(live.Length==0)return;
        foe.Focus=tauntUntil>Tick && Me.Alive?0:live[(Tick/60+foe.Index)%live.Length].Index;
        foe.Cast=Tick/60%3==1?"Scorch":foe.Index==0?"Bone Strike":"Slash";
        foe.CastLength=foe.Index==0?48:38;foe.CastEnd=Tick+foe.CastLength;
        Note(foe.Name+" casts "+foe.Cast+" → "+Team[foe.Focus].Name,Gold);
    }
    private bool CheckEnd()
    {
        if(!Running)return true;
        if(!Team.Any(a=>a.Alive))End("Defeat");
        else if(!Foes.Any(f=>f.Alive))End(Boss?"Loot roll":Scenario==2?"Dungeon complete":"Victory");
        return !Running;
    }
    private void End(string scene)
    {
        Scene=scene;PassAt=Tick+200;ConfirmUntil=RetreatAt=0;
        Note(scene+" · "+TimeStamp,Gold);
    }
    internal int Countdown=>Math.Max(0,(PassAt-Tick+19)/20);
    internal void RollLoot(bool roll)
    {
        if(Scene!="Loot roll")return;
        Roll=roll?1+(Duration*17+strikes*7)%100:0;
        if(roll){Scene="Roll result";PassAt=Tick+40;Note("You rolled "+Roll,Gold);}
        else AfterRoll();
    }
    internal int Score(int row)=>row==0?Roll:1+(Duration*3+row*29)%100;
    private void AfterRoll()
    {
        if(Roll==0)Note("You passed",White);
        var top=Team.MaxBy(u=>Score(u.Index))!;
        Winner=Score(top.Index)>0?top.Name:"No winner";
        Scene="Boss victory";Note("Group loot · "+Winner,Gold);
    }
}

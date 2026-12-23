using IRLMMO.Api.Endpoints;
using IRLMMO.Activities;
using System.Numerics;
int checks=0;
void Check(bool ok,string note){if(!ok)throw new Exception(note);checks++;}
var r=new ArenaRules();r.Validate();
var bad=r with{Rows=r.Rows.ToArray()};bad.Rows[0]=new string('.',32);
try{bad.Validate();throw new Exception("boundary");}catch(InvalidDataException){checks++;}
Contestant Make(){var id=Guid.NewGuid();return new(id,"Player",[id],null);}
var group=Enumerable.Range(0,10).Select(_=>Make()).OrderBy(x=>x.Id).ToArray();
var authored=System.Text.Json.JsonSerializer.Deserialize<ArenaRules>(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"arena-rules.test.json")),System.Text.Json.JsonSerializerOptions.Web)!;
authored.Validate();
var wide=r with {Rows=r.Rows.Select(row=>"###"+row+"###").ToArray(),Modes=["duel"],Team1="Glaciers"};
wide.Validate();
var duelWide=new ArenaMatch(wide,"duel",group[..1],group[1..2]);
Check(wide.Columns==38 && duelWide.Players.All(p=>wide.Rows[(int)p.At.Y][(int)p.At.X] is 'A' or 'B'),"Variable width spawn projection");
Check(duelWide.Walls.Keys.All(i=>wide.Rows[i/38][i%38]=='W'),"Variable width barricades");
try{_ = new ArenaMatch(wide,"teams",group[..5],group[5..]);throw new Exception("Disabled queue");}catch(ArgumentException){checks++;}
try{(wide with {Modes=[]}).Validate();throw new Exception("No modes");}catch(InvalidDataException){checks++;}
var activity=new ArenaMatch(authored,"teams",group[..5],group[5..],new Random(743));
Check(activity.Walls.Count==26 && authored.Rows[11][5]=='#',"authored barricades and scoreboard footprint");
Check(activity.Players.All(p=>authored.Rows[(int)p.At.Y][(int)p.At.X] is 'A' or 'B'),"all ten authored starts");
Check(!System.Text.Json.JsonSerializer.Serialize(activity.State()).Contains("layout"),"no per-frame map transfer");
try{(authored with{MapId="wrong"}).Validate();throw new Exception("mismatched layout");}catch(InvalidDataException){checks++;}
var pair=group.Take(2).Select(x=>x.Id).ToArray();
group[0]=group[0] with{Party=pair};group[1]=group[1] with{Party=pair};
Check(ArenaQueue.Select("duel",group[..1],5)==null,"private challenger waits");
var privatePair=ArenaQueue.Select("duel",group,5)!.Value;
Check(privatePair.Blue.Single()==group[0]&&privatePair.Red.Single()==group[1],"challenge pair");
Check(ArenaQueue.Select("duel",[group[0],group[2]],5)==null,"never mix randoms with a pending challenge");
var randomPair=ArenaQueue.Select("duel",[group[0],group[2],group[3],group[4]],5)!.Value;
Check(randomPair.Blue.Single()==group[2]&&randomPair.Red.Single()==group[3],"two oldest singles");
var challenge=new ArenaMatch(authored,"duel",privatePair.Blue,privatePair.Red);
var challenger=challenge.Players[0];var target=challenge.Players[1];
Check(challenger.At.Y==12.5f&&target.At.Y==12.5f&&target.Team==1,"duel starts");
challenger.At=new(14.5f,12.5f);target.At=new(16.5f,12.5f);
target.Hits=2;challenger.Ammo=2;challenge.Input(0,new(1,0,"throw"));
for(int i=0;i<14;i++)challenge.Tick();
Check(target.Ice is >3000 and <=4000&&challenger.Points==1,"duel freeze");
challenge.Input(0,new(1,0,"throw"));
for(int i=0;i<14;i++)challenge.Tick();
Check(challenger.Points==2&&target.Ice<3000,"duel frozen hit");
for(int i=0;i<60;i++)challenge.Tick();
Check(target.Ice==0&&target.Shield>0,"duel auto-thaw");
target.Left=true;challenge.Tick();
Check(challenge.Done&&challenge.Winner==0&&!challenge.Eligible(challenger),"early forfeits give no tokens");
challenger.Active=180000;challenger.Pickups=1;challenger.Participation.UnionWith([1,2,3,4,5,6]);
Check(!challenge.Eligible(challenger),"no reward for an inactive opponent");
target.Thrown=1;Check(challenge.Eligible(challenger)&&!challenge.Eligible(target),"duel participant credit");
Check(ArenaQueue.Select("teams",group.Take(3).ToArray(),5)==null,"no uneven teams");
var teams=ArenaQueue.Select("teams",group,5)!.Value;
Check(teams.Blue.Length==5&&teams.Red.Length==5&&teams.Blue.Contains(group[0])==teams.Blue.Contains(group[1]),"balanced, no split");
Check(ArenaQueue.Select("solo",group[..3],5)!.Value.Blue.Length==3,"solo");
Check(ArenaQueue.Select("practice",group,5)!.Value.Red.Length==1,"practice");
Check(ArenaQueue.Select("guild",group,5)==null,"guild validation");
var a=Guid.NewGuid();var b=Guid.NewGuid();var other=group[2..4].Select(p=>p.Id).Order().ToArray();
Check(ArenaQueue.Select("guild",group[..4].Select((p,i)=>p with{Guild=i<2?a:b,Party=i<2?pair:other}).ToArray(),5)!=null,"guild battle");
var game=new ArenaMatch(r,"teams",group[..2],group[2..4],new Random(8));
var one=game.Players[0];var two=game.Players[2];var helper=game.Players[3];
void Step(int n){while(n-->0)game.Tick();}
one.At=new(4.5f,7.5f);two.At=new(7.5f,7.5f);
game.Piles.Clear();game.Piles[1]=new(one.At,3);
Step(20);Check(one.Ammo==0,"no walking pickup");
game.Input(0,new(0,0,"take",1));Step(12);Check(one.Ammo==0&&one.Collect>0,"vulnerable");
game.Input(0,new(1,0,"move"));Check(one.Pile==-1,"movement cancels");
game.Input(0,new(0,0,"take",1));Step(17);Check(one.Ammo==3&&game.Piles[1].Delay>0,"collect");
game.Piles[2]=new(two.At,3);game.Input(2,new(0,0,"take",2));
void Fire(){game.Input(0,new(1,0,"throw"));game.Input(0,new(1,0,"throw"));Step(14);}
Fire();Check(two.Pile==-1&&one.Points==1&&one.Ammo==2,"hit interrupts pickup, cooldown");
two.Ammo=2;Fire();Fire();Check(two.Ice>0&&one.Points==3&&two.Ammo==0&&game.Piles.Count==3,"third hit and dropped ammo");
var ice=two.Ice;one.Ammo=5;Fire();Check(one.Points==4&&two.Ice==ice-700&&one.Freezes==1,"ice hit scores without resetting");
helper.At=two.At+new Vector2(0,.8f);Step(30);Check(helper.Rescues==1&&two.Ice==0&&two.Shield>0,"thaw");
Fire();Check(one.Points==4,"shield");
helper.At=new(24,7);one.At=new(4.5f,5.5f);two.At=new(8.5f,5.5f);one.Ammo=5;
for(int i=0;i<4;i++)Fire();
Check(game.Walls[166]<0&&one.Points==4,"destructible cover");
Step(360);Check(game.Walls[166]==4,"rebuild");
game.Remaining=50;game.Scores[1]=4;Step(1);Check(game.Overtime&&!game.Done,"overtime");
game.Scores[1]++;Step(1);Check(game.Done&&game.Winner==1&&!game.Eligible(one),"winner and anti-idle");
one.Active=99000;one.Participation.UnionWith([1,2,3,4,5,6]);Check(game.Eligible(one),"participation");
Check(r.Credit(0,true,true)==9&&r.Credit(24,true,false)==1&&r.Credit(25,true,false)==0,"wallet cap");
var duel=new ArenaMatch(r,"practice",group[..1],group[1..2]);
duel.Players[0].At=new(4.5f,7.5f);duel.Players[1].At=new(6.5f,7.5f);
foreach(var p in duel.Players){p.Ammo=1;p.Hits=2;p.Active=180000;p.Participation.UnionWith([1,2,3,4,5,6]);p.Pickups=1;}
duel.Input(0,new(double.NaN,1,"throw"));Check(duel.Players[0].Ammo==1,"non-finite direction");
duel.Input(0,new(1,0,"throw"));duel.Input(1,new(-1,0,"throw"));
for(int i=0;i<6;i++)duel.Tick();
Check(duel.Scores.SequenceEqual(new[]{1,1})&&duel.Players.All(p=>p.Ice>0),"simultaneous hits");
duel.Remaining=50;duel.Tick();for(int i=0;i<600;i++)duel.Tick();
Check(duel.Done&&duel.Winner==-1&&!duel.Eligible(duel.Players[0]),"draw and practice exclusion");
var solo=new ArenaMatch(r,"solo",group[..3],[]);
solo.Players[0].Ice=4000;solo.Players[1].At=solo.Players[0].At;
for(int i=0;i<79;i++)solo.Tick();
Check(solo.Players[0].Ice>0&&solo.Players[1].Rescues==0,"solo cannot rescue");
solo.Tick();Check(solo.Players[0].Shield>0,"solo recovery");
var state=System.Text.Json.JsonSerializer.SerializeToElement(solo.State(true));
Check(state.GetProperty("walls").GetArrayLength()>0,"reconnect rebuilds state");
solo.Tick();
var delta=System.Text.Json.JsonSerializer.SerializeToElement(solo.State());
Check(delta.GetProperty("walls").ValueKind==System.Text.Json.JsonValueKind.Null,"no redundant wall transmissions");
var contest=new ArenaMatch(r,"teams",group[..2],group[2..4]);
contest.Piles.Clear();contest.Piles[3]=new(new(3.5f,7.5f),3);
for(int i=0;i<2;i++){contest.Players[i].At=new(3.5f,7.5f);contest.Input(i,new(0,0,"take",3));}
for(int i=0;i<17;i++)contest.Tick();
Check(contest.Players.Sum(p=>p.Ammo)==3,"no duplicate pickup");
contest.Input(0,new(0,0,"take",5000));Check(contest.Players[0].Pile<0,"unknown pickup");
var benchmark=System.Diagnostics.Stopwatch.StartNew();
long wire=0;
for(int m=0;m<10;m++){
    var round=new ArenaMatch(r,"teams",group[..5],group[5..],new Random(42));
    for(int j=0;j<1200;j++){
        for(int i=0;i<10;i++){
            if(j%20==0){round.Players[i].Ammo=5;round.Input(i,new(i<5?1:-1,.04,"throw"));}
            if(j%2==0)round.Input(i,new(Math.Sin(j*.005+i),Math.Cos(j*.005+i),"move"));
        }
        round.Tick();
        if(j%2==0)wire+=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(round.State()).Length;
    }
}
Console.WriteLine($"{checks} checks passed. Simulated 10 x 60 seconds of 5v5 in {benchmark.ElapsedMilliseconds} ms. Average frame JSON {wire/6000} bytes before SignalR.");


using IRLMMO.Api.Endpoints;
using IRLMMO.Infrastructure.Chat;
using Cell=IRLMMO.Api.Endpoints.TestDungeonLayout.Cell;
var area=new object();
var clock=NpcPatrolClock.For(area,"voice",0);
var friend=NpcPatrolClock.For(area,"voice",0);
var other=NpcPatrolClock.For(new object(),"voice",0);
var user=Guid.NewGuid();var guest=Guid.NewGuid();
void Check(bool valid,string label){if(!valid)throw new Exception(label);Console.WriteLine("PASS "+label);}
Check(clock.Read(1400)==1400,"walk");
clock.Talk(user,1400);
Check(friend.Paused && friend.Read(2400)==1400,"room-wide pause");
Check(!other.Paused && other.Read(2400)==2400,"separate instances");
Check(!friend.Talk(guest,2500,true),"cannot renew another conversation");
friend.Talk(guest,2700);
clock.Close(user,3300);
Check(friend.Paused&&clock.Read(5000)==1400,"second speaker keeps NPC paused");
friend.Close(guest,5400);
Check(!clock.Paused&&clock.Read(6400)==2400,"last close resumes from exact position");
clock.Talk(guest,6500);
Check(friend.Talk(guest,14500,true)&&clock.Read(32000)==2500,"keepalive");
Check(clock.Read(36000)==4000&&!clock.Paused,"timeout catches up only after expiry");
Check(!clock.Talk(guest,37000,true),"late renewal cannot restart");
string[] songs=["Dawn","Noon","Night"];
var heard=new HashSet<string>();
for(long t=0;t<125000;t+=500){
 var line=NpcPatrolClock.Remark("caroler",songs,t,false,out var slot);
 if(line==null)continue;
 if(slot<3)heard.Add(line);
 if(NpcPatrolClock.Remark("caroler",songs,t,true,out _)!=null)throw new Exception("paused speech");
}
Check(heard.Count==3,"full shuffled rotation and quiet conversation");

var room=Guid.NewGuid();var person=Guid.NewGuid();var session=Guid.NewGuid();
var seats=new Dictionary<Guid,DungeonChatSeat>{{person,new(user,session,room)}};
Check(DungeonChatScope.Accept(seats,room,user,person,session),"same session and room");
Check(!DungeonChatScope.Accept(seats,room,user,person,guest)&&
      !DungeonChatScope.Accept(seats,room,guest,person,session)&&
      !DungeonChatScope.Accept(seats,guest,user,person,session),"separate identity, session and room");
seats.Clear();
Check(!DungeonChatScope.Accept(seats,room,user,person,session),"left room");
long first=Enumerable.Range(0,5001).First(ms=>NpcPatrolClock.Remark("Christine",songs,ms,false,out _,12)!=null);
Check(NpcPatrolClock.Remark("Christine",songs,first+5500,false,out _,12)==null&&
    NpcPatrolClock.Remark("Christine",songs,first+12000,false,out var sequence,12)!=null&&sequence==1,"custom speech cadence");
Check(NpcPatrolClock.NearestStep(2,[500,2000],249)==0&&NpcPatrolClock.NearestStep(2,[500,2000],250)==1&&
      NpcPatrolClock.NearestStep(2,[500,2000],1499)==1&&NpcPatrolClock.NearestStep(2,[500,2000],1500)==0,"variable speed interaction");
var map=new TestDungeonLayout();
var lead=map.AmbientNpcs[0];var member=map.AmbientNpcs[1];
var run=new TestDungeonRun();
var patrol=EnemyPatrol.For(area,map,lead,0);
Check(ReferenceEquals(patrol,EnemyPatrol.For(area,map,member,0))&&
      !ReferenceEquals(patrol,EnemyPatrol.For(other,map,member,0)),"shared group simulation isolated by room");
System.Numerics.Vector2 Position(EnemyPatrol group,TestDungeonLayout.Placement actor,long ms){
    var row=System.Text.Json.JsonSerializer.SerializeToNode(group.Row(actor,ms))!;
    var p=row["pursuit"]![0]!;
    return new(p["x"]!.GetValue<float>(),p["y"]!.GetValue<float>());
}
var prior=Position(patrol,member,0);
for(int ms=100;ms<=24000;ms+=100){
    var point=Position(patrol,member,ms);
    if((point-prior).Length()>.36||(point-Position(patrol,lead,ms)).Length()>4)throw new Exception("Formation snapped");
    if(!map.CanWalk(new((int)Math.Round(point.X),(int)Math.Round(point.Y)),run.Open))throw new Exception("Wall");
    prior=point;
}
Check(true,"corners and reversals stay on floor and never snap to rotated offsets");
patrol=new EnemyPatrol(map,"chief",0);
run.XCm=750;run.YCm=-450;
Check(patrol.Tick(run,user,0,true)==null,"detect and approach before combat");
Check(patrol.Tick(run,guest,500,true)==null,"another viewer cannot steal a chase");
Check(patrol.Tick(run,user,1100,true)==null,"outside melee range at 1.36 tiles");
Check(patrol.Tick(run,user,1200,true)!=null,"stationary player caught");
patrol.Engage(1200);
var stopped=Position(patrol,lead,1200);
Check(Position(patrol,lead,2100)==stopped,"engaged group holds");
run.XCm=1750;
patrol.Tick(run,user,2200,false);
Check(Position(patrol,lead,3200).X<stopped.X,"group returns after encounter");
patrol=new EnemyPatrol(map,"chief",0);
run.XCm=350;run.YCm=-450;
Check(patrol.Near(run,lead,.1,0)&&!patrol.Near(run,lead,.1,3000),"aggro origin leaves spawn");
run.Defeated.UnionWith(["chief","member"]);
Check(patrol.Tick(run,user,3000,true)==null,"defeated enemies cannot acquire");

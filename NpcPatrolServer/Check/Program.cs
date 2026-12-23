using IRLMMO.Api.Endpoints;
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

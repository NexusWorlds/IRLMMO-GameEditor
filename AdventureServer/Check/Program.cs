using IRLMMO.Api.Endpoints;

var table=new AdventureSeats();
var now=DateTimeOffset.UtcNow;
var caps=new AdventureZone();
var ids=new List<Guid>();
var groups=new List<Guid>();
AdventureSeats.Room Add(string map,int n,params Guid[] friends)
{
    var group=Guid.NewGuid();
    var party=Enumerable.Range(0,n).Select(_=>Guid.NewGuid()).ToArray();
    var room=table.Join(map,caps,group,party,[..friends],now);
    foreach(var id in party)Check(table.Touch(group,id,now),"party was split");
    ids.AddRange(party);
    groups.Add(group);
    Check(room.Count<=50,"hard cap");
    return room;
}
static void Check(bool condition,string why){if(!condition)throw new Exception(why);}
for(int i=0;i<300;i++)Add("Village",1);
Check(table.Rooms==10,"soft cap");
for(int i=0;i<4;i++)Check(Add("Village",5,ids[0]).Groups.ContainsKey(groups[0]),"affinity");
Check(!Add("Village",1,ids[0]).Groups.ContainsKey(groups[0]),"hard cap override");
var remote=Add("Market",5,ids[0]);
Check(remote.Count==5&&!table.Others(groups.Last(),now).Any(),"cross-map leak");
Check(table.Others(groups[0],now).Count()==49,"same-map presence");
foreach(var id in ids.TakeLast(5))table.Leave(groups.Last(),id);
Check(table.Rooms==11,"empty map cleanup");
table.Touch(Guid.Empty,Guid.Empty,now.AddSeconds(31));
Check(table.Rooms==0,"abandoned rooms");
Console.WriteLine("PASS 326 synthetic players, soft and hard limits, group affinity, isolation, leave and expiry.");

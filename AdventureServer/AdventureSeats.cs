namespace IRLMMO.Api.Endpoints;

internal sealed record AdventureZone(int SoftCap=30,int HardCap=50,bool Entry=true);

// Serialized by the finder gate. Only IDs live here. Objectives, drops and combat stay party-owned.
internal sealed class AdventureSeats
{
    internal sealed record Room(string Map)
    {
        internal Dictionary<Guid,HashSet<Guid>> Groups {get;} = [];
        internal int Count => Groups.Values.Sum(group=>group.Count);
    }
    private readonly Dictionary<string,List<Room>> maps=[];
    private readonly Dictionary<Guid,Room> assignments=[];
    private readonly Dictionary<Guid,DateTimeOffset> seen=[];
    private DateTimeOffset nextSweep;
    internal int Rooms => maps.Values.Sum(list=>list.Count);

    private void Sweep(DateTimeOffset now)
    {
        if(now>=nextSweep)
        {
            nextSweep=now.AddSeconds(5);
            foreach(var pair in assignments.ToArray())
                if(!pair.Value.Groups[pair.Key].Any(id=>Active(id,now))) Leave(pair.Key);
        }
    }

    internal bool Touch(Guid group,Guid member,DateTimeOffset now)
    {
        Sweep(now);
        if(!assignments.TryGetValue(group,out var room)||!room.Groups[group].Contains(member))return false;
        seen[member]=now;
        return true;
    }

    internal Room Join(string map,AdventureZone caps,Guid group,Guid[] people,HashSet<Guid> social,DateTimeOffset now)
    {
        if(people.Length==0||people.Length>caps.HardCap||people.Distinct().Count()!=people.Length)
            throw new InvalidOperationException("Invalid party size.");
        Sweep(now);
        Leave(group);
        if(!maps.TryGetValue(map,out var rooms))maps[map]=rooms=[];
        // A group can cross the soft limit to follow friends or when the party alone exceeds it.
        var room=rooms.Where(r=>r.Count+people.Length<=caps.HardCap)
            .Select(r=>new {Room=r, Friends=r.Groups.Values.SelectMany(g=>g).Count(id=>social.Contains(id)&&Active(id,now))})
            .Where(r=>r.Friends>0||r.Room.Count+people.Length<=caps.SoftCap)
            .OrderByDescending(r=>r.Friends).ThenByDescending(r=>r.Room.Count).FirstOrDefault()?.Room;
        if(room==null)rooms.Add(room=new Room(map));
        assignments[group]=room;
        room.Groups.Add(group,[..people]);
        return room;
    }

    internal bool Active(Guid id,DateTimeOffset now)=>seen.TryGetValue(id,out var at)&&at>=now.AddSeconds(-30);

    internal IEnumerable<Guid> Others(Guid group,DateTimeOffset now)
    {
        if(!assignments.TryGetValue(group,out var room))yield break;
        foreach(var pair in room.Groups)
            if(pair.Key!=group)foreach(var id in pair.Value)if(Active(id,now))yield return id;
    }
    internal void Leave(Guid group,Guid? member=null)
    {
        if(!assignments.TryGetValue(group,out var room))return;
        var players=room.Groups[group];
        if(member is {} id)
        {
            players.Remove(id);
            seen.Remove(id);
            if(players.Count>0)return;
        }
        foreach(var player in players)seen.Remove(player);
        assignments.Remove(group);
        room.Groups.Remove(group);
        if(room.Groups.Count==0)
        {
            var list=maps[room.Map];
            list.RemoveAll(r=>ReferenceEquals(r,room));
            if(list.Count==0)maps.Remove(room.Map);
        }
    }
}

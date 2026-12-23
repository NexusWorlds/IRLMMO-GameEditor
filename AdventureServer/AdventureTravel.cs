using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static IRLMMO.Api.Endpoints.TestDungeonLayout;

namespace IRLMMO.Api.Endpoints;

internal static class AdventureTravel
{
    private static AdventureSeats seats=new();
    private static DateTimeOffset currentTime;
    internal static void Reset()=>seats=new();
    internal static void Remove(DungeonFinderInstance instance,Guid player)=>seats.Leave(instance.Id,player);

    internal static async Task Presence(IrlmmoDbContext db,DungeonFinderInstance instance,Guid player,
        DateTimeOffset now,CancellationToken ct)
    {
        currentTime=now;
        if(seats.Touch(instance.Id,player,now))return;
        var people=instance.Roster.Keys.ToArray();
        var friends=await db.SocialFriendships.AsNoTracking()
            .Where(f=>people.Contains(f.CharacterLowId)||people.Contains(f.CharacterHighId))
            .Select(f=>new {f.CharacterLowId,f.CharacterHighId}).ToListAsync(ct);
        var guilds=db.GuildMembers.Where(g=>people.Contains(g.CharacterId)).Select(g=>g.GuildId);
        var social=(await db.GuildMembers.AsNoTracking().Where(g=>guilds.Contains(g.GuildId))
            .Select(g=>g.CharacterId).ToListAsync(ct)).ToHashSet();
        foreach(var pair in friends)
        {
            social.Add(pair.CharacterLowId);
            social.Add(pair.CharacterHighId);
        }
        var map=instance.Dungeon;
        seats.Join($"{map.Id}/{map.Revision}/{map.Stage}",map.Layout.Map.Zone!,instance.Id,people,social,now);
        seats.Touch(instance.Id,player,now);
    }

    internal static object[]? Members(DungeonFinderInstance instance,Guid viewer,TestDungeonRun run,bool entering)
    {
        // Clients retain the last actors on omitted deltas. Movement can arrive much faster than idle polling.
        if(instance.Dungeon.Layout.Map.Zone!=null)
        {
            if(!entering && currentTime<run.NextVisitorsAt)return null;
            run.NextVisitorsAt=currentTime.AddMilliseconds(600);
        }
        var result=new List<object>();
        foreach(var member in instance.Arrived)
            if(member.Key!=viewer&&!member.Value.Completed)
                result.Add(Actor(member.Key,instance.Roster[member.Key],member.Value));
        if(instance.Dungeon.Layout.Map.Zone==null)return result.ToArray();

        var nearby=new List<(double Distance,Guid Id,DungeonFinderCharacter Character,TestDungeonRun Run)>();
        var radius=12d*(double)instance.Dungeon.Layout.Map.MetersPerTile*100;
        foreach(var id in seats.Others(instance.Id,currentTime))
        {
            if(!DungeonFinderRegistry.Assigned.TryGetValue(id,out var other)||other.Dungeon!=instance.Dungeon||
                !other.Arrived.TryGetValue(id,out var visitor)||visitor.Completed||!other.Roster.TryGetValue(id,out var actor))continue;
            var distance=Math.Pow(visitor.XCm-run.XCm,2)+Math.Pow(visitor.YCm-run.YCm,2);
            if(distance<=radius*radius)nearby.Add((distance,id,actor,visitor));
        }
        var remaining=24576;
        foreach(var item in nearby.OrderBy(x=>x.Distance).ThenBy(x=>x.Id).Take(12))
        {
            var bytes=System.Text.Encoding.UTF8.GetByteCount(item.Character.Appearance??"");
            if(bytes>remaining)continue;
            remaining-=bytes;
            result.Add(Actor(item.Id,item.Character,item.Run));
        }
        return result.ToArray();

        static object Actor(Guid id,DungeonFinderCharacter who,TestDungeonRun state)=>new
        {
            characterId=id,name=who.Name,appearance=who.Appearance,
            positionXCm=(int)Math.Round(state.XCm),positionYCm=(int)Math.Round(state.YCm),
            facingDegrees=state.FacingDegrees
        };
    }

    internal static async Task<string?> Cross(IrlmmoDbContext db,DungeonFinderInstance source,TestDungeonRun actor,
        Guid player,Placement portal,CancellationToken ct)
    {
        if(source.Leader!=player && source.Roster.Count>1)return "The party leader chooses the route.";
        if(!actor.CanCross(portal)||portal.Passage is not {ToMap:{} mapId} link)
            return "Move closer or check the passage requirements.";
        if(source.Claims.Offers.Count>0 || source.Arrived.Count!=source.Roster.Count ||
           source.Arrived.Values.Any(r=>r.Completed || r.CombatEncounterId!=null))
            return "Wait for the party and finish combat or loot rolls before travelling.";

        var people=source.Roster.Keys.OrderByDescending(id=>id==player).ToArray();
        var target=(await DungeonFinderEndpoints.UnlockedAsync(db,people,ct))
            .FirstOrDefault(d=>d.Id==mapId && d.Stage==source.Dungeon.Stage);
        if(target==null || (target.Layout.Map.Zone==null)!=(source.Dungeon.Layout.Map.Zone==null) ||
           !target.Layout.Markers.TryGetValue(link.Landing,out var back) || back.Kind!=7 ||
           back.Passage?.ToMap!=source.Dungeon.Id || back.Passage.Landing!=portal.Id)
            return "The destination must be available, linked back and unlocked for everyone.";
        if(target.Layout.Map.PartyPolicy is {} policy &&
            (people.Length+source.Assistants.Count>policy.Maximum || source.Assistants.Count>policy.MaxAssistants))
            return "This party is too large for the destination.";

        if(!source.Visits.TryGetValue(mapId,out var next))
        {
            if(!source.SavedClaims.ContainsKey(mapId)&&source.SavedClaims.Count>=7)
                return "This run already includes eight maps. Return to a visited map.";
            next=new DungeonFinderInstance(target,source.Roster,source.Id,source.Assistants.ToArray())
            {
                Visits=source.Visits, SavedClaims=source.SavedClaims, Leader=player
            };
            if(source.SavedClaims.TryGetValue(mapId,out var claims))next.Claims=claims;
            next.PremadeAssistants.UnionWith(source.PremadeAssistants);
            foreach(var entry in source.Humans)next.Humans[entry.Key]=entry.Value;
        }
        if(next.Dungeon.Revision!=target.Revision)return "Map updated. Start a fresh run.";
        var positions=new List<Cell>();
        foreach(var id in people)
        {
            var member=next.Enter(id);
            if(member==null || !member.FindLanding(back.Cell,positions))return "No safe party landing on the destination map.";
        }
        for(int i=0;i<people.Length;i++)next.Arrived[people[i]].Land(positions[i]);
        next.Leader=player;
        next.MapToken=Guid.NewGuid().ToString("N");
        next.Visits[source.Dungeon.Id]=source;
        next.Visits.Remove(target.Id);
        next.SavedClaims[source.Dungeon.Id]=source.Claims;
        next.SavedClaims.Remove(target.Id);
        foreach(var id in people)DungeonFinderRegistry.Assigned[id]=next;
        seats.Leave(source.Id);
        await DungeonFinderRegistry.SaveAsync(db,ct);
        return null;
    }
}

internal sealed partial class TestDungeonRun
{
    internal DateTimeOffset NextVisitorsAt {get;set;}
    internal bool CanCross(Placement marker)=>layout.Explore && !Completed && CombatEncounterId==null &&
        marker.Kind==7 && Usable(marker) && Ready(marker);

    internal bool FindLanding(Cell origin,List<Cell> partyCells)
    {
        if(Completed||CombatEncounterId!=null)return false;
        foreach(var delta in TestDungeonLayout.Cross)
        {
            var spot=new Cell(origin.X+delta.X,origin.Y+delta.Y);
            if(spot==layout.Map.Exit || partyCells.Contains(spot) ||
               !CanOccupy(layout.CenterX(spot),layout.CenterY(spot)))continue;
            if(layout.Map.Objects.Any(o=>
                o.IsHostileEnemy&&!Defeated.Contains(o.Id)&&layout.WithinReach(spot,o,o.AggroMeters,Open) ||
                o.Covers(spot)&&(o.Passage?.Automatic==true || layout.Map.Rules.Any(r=>r.Trigger==5&&r.SourceId==o.Id))))continue;
            partyCells.Add(spot);
            return true;
        }
        return false;
    }

    internal void Land(Cell cell)
    {
        XCm=layout.CenterX(cell);
        YCm=layout.CenterY(cell);
        Warp++;
        movementBudgetMs=0;
        Reveal();
    }
}

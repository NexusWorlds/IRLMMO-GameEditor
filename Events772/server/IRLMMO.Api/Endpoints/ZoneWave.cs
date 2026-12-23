using System.Text.Json;
using IRLMMO.Activities;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;
using Placement=IRLMMO.Api.Endpoints.TestDungeonLayout.Placement;

namespace IRLMMO.Api.Endpoints;

// Owned by AdventureSeats.Room via AdventureEnemies. All changes run under the finder gate.
internal sealed partial class AdventureEnemies
{
    readonly Dictionary<string,ZoneWave> events=[];
    readonly Dictionary<Guid,DateTimeOffset> visitors=[];
    DateTimeOffset nextScan;
    internal async Task EventsAsync(TestDungeonLayout layout,Guid player,DateTimeOffset now,
        IrlmmoDbContext db,IServiceProvider services,CancellationToken ct)
    {
        if(layout.Map.WorldEvents is not {Length:>0} sites)return;
        visitors[player]=now;
        if(now<nextScan)return;
        nextScan=now.AddMilliseconds(750);
        foreach(var id in visitors.Where(p=>now-p.Value>TimeSpan.FromSeconds(20)||
            !DungeonFinderRegistry.Assigned.TryGetValue(p.Key,out var run)||!run.Arrived.TryGetValue(p.Key,out var member)||
            !ReferenceEquals(member.RoomEnemies,this)).Select(p=>p.Key).ToArray())visitors.Remove(id);
        foreach(var site in sites){
            if(events.TryGetValue(site.Id,out var existing)){
                await existing.Advance(db,services,now,ct);
                if(now<existing.Opportunity.End||existing.Fighting)continue;
                events.Remove(site.Id);
            }
            if(!site.Enabled||visitors.Count<site.MinimumPlayers)continue;
            var open=layout.Clearings[site.Id];
            var opportunity=ZoneOpportunity.Choose(layout.Map.Id,site,open.Length,now);
            if(opportunity==null)continue;
            var wave=new ZoneWave(site,opportunity,open,layout.Map.MetersPerTile);
            if(await wave.Start(db,now,ct))events[site.Id]=wave;
        }
    }
    internal ZoneWave.Group? EventGroup(string id)=>id.StartsWith("@event/",StringComparison.Ordinal)?
        events.Values.SelectMany(e=>e.Available).FirstOrDefault(g=>g.Members.Any(p=>p.Id==id)):null;
    internal IEnumerable<Placement> EventActors()=>events.Values.SelectMany(e=>e.Available).SelectMany(g=>g.Members);
    internal object[]? EventView(int level)=>events.Count==0?null:
        events.Values.Where(e=>!e.Finished).Select(e=>e.Snapshot(Math.Max(1,level))).ToArray();
}

internal sealed class ZoneWave(ZoneEventSite site,ZoneOpportunity opportunity,(int X,int Y)[] clearing,double tile)
{
    internal ZoneOpportunity Opportunity=>opportunity;
    internal sealed class Group(Placement[] members,JsonElement record,string mechanic)
    {
        internal Placement[] Members=members;
        internal readonly JsonElement Record=record;
        internal readonly string Mechanic=mechanic;
        internal TestDungeonFight? Fight;
        internal bool Won;
        internal int Revivals;
    }
    readonly List<Group> groups=[];
    readonly Dictionary<Guid,(string ClassId,int Level)> earned=[];
    int index,pulses;
    DateTimeOffset expires,nextPulse;
    MinorWorldEventPhaseDefinition Phase=>opportunity.Definition.Phases[index];
    internal bool Finished {get;private set;}
    internal bool Fighting=>groups.Any(g=>g.Fight!=null);
    bool closed;
    internal IEnumerable<Group> Available=>groups.Where(g=>!Finished&&!g.Won&&(!closed||g.Fight!=null));
    readonly string roomKey=Guid.NewGuid().ToString("N");
    string Prefix=>"@event/"+roomKey+"/"+index+"/";
    internal async Task<bool> Start(IrlmmoDbContext db,DateTimeOffset now,CancellationToken ct){
        var phase=Phase;
        var creature=await db.CreatureDefinitions.AsNoTracking().Where(c=>c.Id==phase.CreatureDefinitionId&&c.IsEnabled)
            .Select(c=>new{c.Id,c.DisplayName,c.VisualAssetKey,c.AggroRadiusMeters,c.Rank}).SingleOrDefaultAsync(ct);
        if(creature==null)return false;
        var record=JsonSerializer.SerializeToElement(new{creatureDefinitionId=creature.Id,visualAssetKey=creature.VisualAssetKey,rank=creature.Rank});
        var formation=opportunity.Position(phase,clearing);
        groups.Clear();earned.Clear();pulses=0;closed=false;
        expires=now+phase.Lifetime;
        if(expires>opportunity.End)expires=opportunity.End;
        nextPulse=phase.ResolveReassemblyPulseInterval(0) is {} interval?now+interval:DateTimeOffset.MaxValue;
        for(int i=0;i<formation.Length;i++){
            var group=Prefix+i+"/";
            var actors=formation[i].Select((cell,n)=>new Placement(group+n,creature.DisplayName,0,
                new(cell.X,cell.Y),group+n,false,false,true,true,2,null,1,
                Math.Clamp(creature.AggroRadiusMeters,0,Math.Min(site.Width,site.Height)*tile*.14),0,null,default,
                Scale:phase.PresentationScale)).ToArray();
            groups.Add(new(actors,record,phase.CombatEncounterMechanicKey));
        }
        return true;
    }
    internal async Task Advance(IrlmmoDbContext db,IServiceProvider services,DateTimeOffset now,CancellationToken ct){
        if(Finished)return;
        closed=now>=expires;
        if(now>=expires+opportunity.Definition.ResolutionGrace){
            foreach(var group in groups)group.Fight=null;
            Finished=true;return;
        }
        var pending=groups.Where(g=>g.Fight!=null).ToArray();
        if(pending.Length>0){
            var ids=pending.Select(g=>g.Fight!.CombatSessionId).ToArray();
            var states=await db.CombatSessions.AsNoTracking().Where(s=>ids.Contains(s.Id))
                .Select(s=>new{s.Id,s.Status}).ToDictionaryAsync(s=>s.Id,s=>s.Status,ct);
            foreach(var g in pending){
                var fight=g.Fight!;
                if(states.TryGetValue(fight.CombatSessionId,out var status)&&CombatSessionStatus.Live.Contains(status))continue;
                if(status==CombatSessionStatus.Victory){
                    var characters=await db.CombatParticipants.AsNoTracking().Where(p=>p.CombatSessionId==fight.CombatSessionId&&
                        p.CharacterId!=null&&p.ParticipantKind=="character"&&
                        (p.ContributionDamage>0||p.ContributionHealing>0||p.ContributionProtection>0||p.ContributionSupport>0))
                        .Select(p=>new{p.CharacterId,p.ClassId,p.ActualLevel}).ToArrayAsync(ct);
                    foreach(var p in characters)earned.TryAdd(p.CharacterId!.Value,(p.ClassId,p.ActualLevel));
                    g.Won=true;
                }
                g.Fight=null;
            }
        }
        if(!closed&&now>=nextPulse&&groups.Any(g=>!g.Won)){
            foreach(var g in groups.Where(g=>g.Won&&(Phase.ReassemblyRepeatsWhileAnyAlive||g.Revivals<Phase.ReassemblyWavesPerGroup))){
                g.Won=false;g.Revivals++;
                g.Members=g.Members.Take(Phase.ReassemblyCreatureCountPerGroup??g.Members.Length)
                    .Select((p,n)=>p with{Id=Prefix+groups.IndexOf(g)+"/r"+g.Revivals+"/"+n}).ToArray();
            }
            nextPulse=Phase.ResolveReassemblyPulseInterval(++pulses) is {} delta?now+delta:DateTimeOffset.MaxValue;
        }
        if(groups.Any(g=>!g.Won)){
            if(closed&&!Fighting)Finished=true;
            return;
        }
        if(earned.Count>0){
            await using var scope=services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<MinorWorldEventService>().GrantZonePhaseAsync(
                opportunity.Definition.EventDefinitionId,opportunity.Id,Phase.PhaseNumber,earned,now,ct);
        }
        if(index+1>=opportunity.Definition.Phases.Count||now>=opportunity.End){Finished=true;return;}
        index++;
        try{if(!await Start(db,now,ct))Finished=true;}
        catch{index--;throw;}
    }
    internal object Snapshot(int level){
        string label=opportunity.Definition.DisplayName+" · "+Phase.Name;
        int seconds=Math.Max(0,(int)(expires-DateTimeOffset.UtcNow).TotalSeconds);
        string detail=$"{label}\n{groups.Count(g=>g.Won)}/{groups.Count} groups cleared · {seconds/60}:{seconds%60:00}";
        return new{site.Id,site.X,site.Y,site.Width,site.Height,label,detail,phase=Phase.PhaseNumber,
            definitionId=opportunity.Definition.EventDefinitionId,expires,
            props=groups.Where(g=>!string.IsNullOrEmpty(Phase.GroupObjectivePropVisualAssetKey)).Select(g=>new{
                visualAssetKey=Phase.GroupObjectivePropVisualAssetKey,x=g.Members[0].Cell.X,y=g.Members[0].Cell.Y,spent=g.Won}).ToArray(),
            actors=Available.SelectMany(g=>g.Members.Select(p=>new{p.Id,p.Name,p.Kind,p.Cell,p.ContentId,p.Scale,
                p.StartsAs,p.Interactable,p.AggroMeters,level,eventRecord=g.Record})).ToArray()};
    }
}

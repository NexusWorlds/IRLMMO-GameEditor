using IRLMMO.Activities;
using IRLMMO.Core.Gameplay;
using System.Security.Cryptography;
using System.Text;

namespace IRLMMO.Api.Endpoints;

public sealed record ZoneOpportunity(MinorWorldEventDefinition Definition,Guid Id,int Seed,DateTimeOffset Start,DateTimeOffset End)
{
    public static ZoneOpportunity? Choose(string map,ZoneEventSite site,int openTiles,DateTimeOffset now,
        IEnumerable<MinorWorldEventDefinition>? catalogue=null){
        if(!site.Enabled)return null;
        string key=$"zone/{map.Length}:{map}/{site.Id}";
        var choices=new List<ZoneOpportunity>();
        foreach(var d in catalogue??MinorWorldEventCatalog.All){
            if(!d.NaturalSchedulingEnabled||!site.Includes(d.EventDefinitionId)||d.Phases.Count==0||
                d.MaximumRequiredCreatureCount>openTiles/4||d.OpportunityCadence<=TimeSpan.Zero)continue;
            var start=MinorWorldEventPolicy.OpportunityStart(now,d.OpportunityCadence);
            int seed=MinorWorldEventPolicy.DeterministicSeed(d.EventDefinitionId,key,start);
            if(site.Frequency!="always"&&!MinorWorldEventPolicy.IsOpportunitySelected(d.EventDefinitionId,key,start,d.OpportunitySelectionDenominator))continue;
            if(site.Frequency=="half"&&!MinorWorldEventPolicy.IsOpportunitySelected(d.EventDefinitionId,key+"/half",start,2))continue;
            var id=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{key}/{d.EventDefinitionId}/{start.UtcTicks}")).AsSpan(0,16));
            var end=start+TimeSpan.FromTicks(Math.Min(d.OpportunityCadence.Ticks,d.Phases.Sum(p=>p.Lifetime.Ticks)));
            if(now<end)choices.Add(new(d,id,seed,start,end));
        }
        return choices.OrderBy(c=>c.Seed).ThenBy(c=>c.Id).FirstOrDefault();
    }

    // Spread group centres first, then fill each group from the nearest open cells.
    public (int X,int Y)[][] Position(MinorWorldEventPhaseDefinition phase,(int X,int Y)[] open){
        var sizes=phase.ResolveGroupSizes(Definition.EventDefinitionId,Seed);
        if(sizes.Count==0||sizes.Any(n=>n<=0)||sizes.Sum()>open.Length)throw new InvalidDataException("Insufficient space for event groups.");
        var rng=new Random(Seed^phase.PhaseNumber);
        var cells=open.ToList();
        static long D((int X,int Y) a,(int X,int Y) b)=>(long)(a.X-b.X)*(a.X-b.X)+(long)(a.Y-b.Y)*(a.Y-b.Y);
        var groups=new List<List<(int X,int Y)>>();
        foreach(var _ in sizes){
            var centre=groups.Count==0?cells[rng.Next(cells.Count)]:cells.MaxBy(c=>groups.Min(g=>D(g[0],c)));
            groups.Add([centre]);cells.Remove(centre);
        }
        for(int i=0;i<sizes.Count;i++){
            var g=groups[i];
            while(g.Count<sizes[i]){
                var spare=cells.Where(p=>groups.All(group=>group.All(c=>D(p,c)>=4)));
                var next=spare.DefaultIfEmpty(cells.MinBy(c=>D(g[0],c))).MinBy(c=>D(g[0],c));
                cells.Remove(next);g.Add(next);
            }
        }
        return groups.Select(g=>g.ToArray()).ToArray();
    }
}

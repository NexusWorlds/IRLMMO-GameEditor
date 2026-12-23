using IRLMMO.Authoring;
using DungeonRules = IRLMMO.Authoring.PartyPolicy;

namespace IRLMMO.Core.Party;

public static partial class DungeonFinderMatcher
{
    // A seat can accept either one role, healer/support, or any role. Keep the
    // lowest AI count per occupancy mask without splitting a human party.
    public static DungeonFinderMatch? SelectPolicy(IEnumerable<DungeonFinderTicket> source,
        IReadOnlyDictionary<string,DungeonRules?> policies, Guid? startOwner=null)
    {
        var tickets=source.Where(t=>t.WaitingReason==null && t.Members.Count is >0 and <=5)
            .OrderBy(t=>t.QueuedAt).ThenBy(t=>t.OwnerId).ToArray();
        var matches=new List<DungeonFinderMatch>();
        if(startOwner==null)
        {
            var legacy=tickets.Select(t=>t with { EligibleDungeons=t.Choices.Where(id=>
                policies.TryGetValue(id,out var p)&&p==null).ToArray() }).Where(t=>t.Choices.Any());
            if(Find(legacy) is {} old)matches.Add(old);
        }
        foreach(var (id,rules) in policies)
        {
            if(rules==null || rules.Error()!=null)continue;
            var allowed=tickets.Where(t=>t.Choices.Contains(id)).ToArray();
            if(allowed.Length==0)continue;
            for(int count=rules.Maximum;count>=(startOwner==null?rules.Maximum:rules.Minimum);count--)
            {
                if(FillSeats(allowed,rules,count,startOwner) is not {} result)continue;
                matches.Add(new(id,result.Tickets));
                break;
            }
        }
        // Randomize equally eligible dungeons only after protecting queue age and humans.
        return matches.OrderBy(m=>m.Tickets.Min(t=>t.QueuedAt))
            .ThenBy(m=>m.Tickets.Sum(t=>t.AssistantIds?.Length??0))
            .ThenBy(_=>Random.Shared.Next()).FirstOrDefault();
    }

    private static Fill? FillSeats(DungeonFinderTicket[] tickets,DungeonRules rules,int count,Guid? owner)
    {
        var seats=Enumerable.Repeat(1,rules.Tanks).Concat(Enumerable.Repeat(2,rules.Healers))
            .Concat(Enumerable.Repeat(4,rules.Support)).Concat(Enumerable.Repeat(8,rules.Damage))
            .Concat(Enumerable.Repeat(6,rules.HealerOrSupport)).ToList();
        while(seats.Count<count)seats.Add(15);
        var states=new Dictionary<(int Mask,bool Owner),Fill>{[(0,owner==null)]=new([],0)};
        foreach(var t in tickets)
        {
            var previous=states.ToArray();
            foreach(var group in WithOptionalAssistants(t))
            {
                foreach(var (key,fill) in previous)
                {
                    int bots=fill.Assistants+(group.AssistantIds?.Length??0);
                    if(bots>rules.MaxAssistants)continue;
                    var masks=new HashSet<int>{key.Mask};
                    foreach(var member in group.Members)
                    {
                        int role=1<<(int)member.PreferredRole;
                        if(member.SecondaryRole is {} alt)role|=1<<(int)alt;
                        var next=new HashSet<int>();
                        foreach(int mask in masks)
                        for(int i=0;i<seats.Count;i++)
                            if((role&seats[i])!=0 && (mask&(1<<i))==0)next.Add(mask|(1<<i));
                        masks=next;
                        if(masks.Count==0)break;
                    }
                    foreach(int mask in masks)
                    {
                        var k=(mask,key.Owner||t.OwnerId==owner);
                        if(states.TryGetValue(k,out var old) && old.Assistants<=bots)continue;
                        states[k]=new([..fill.Tickets,group],bots);
                    }
                }
            }
        }
        return states.GetValueOrDefault(((1<<count)-1,true));
    }
}

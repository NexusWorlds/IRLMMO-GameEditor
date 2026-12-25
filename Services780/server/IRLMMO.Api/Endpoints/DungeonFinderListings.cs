using IRLMMO.Authoring;
using DungeonRules = IRLMMO.Authoring.PartyPolicy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonFinderEndpoints
{
    private static string TypeOf(PublishedDungeon d)=>d.Layout.Map.PartyPolicy?.Type??"Classic";
    // Ephemeral consent is held only while this exact roster and run are available.
    private sealed record Offer(Guid Token,DungeonFinderTicket Ticket,DungeonFinderInstance Run,DateTimeOffset Until)
    {
        public HashSet<Guid> Accepted {get;}=[];
    }
    private static readonly Dictionary<Guid,Offer> Offers=[];
    private static readonly Dictionary<Guid,string> Starts=[];
    private static readonly Dictionary<(Guid Owner,Guid Run),DateTimeOffset> Declined=[];

    private static object? OfferView(DungeonFinderTicket t,Guid id)
    {
        if(!Offers.TryGetValue(t.OwnerId,out var o)||o.Ticket!=t||!o.Run.Listed)return null;
        return new {offerId=o.Token,dungeon=o.Run.Dungeon.Label,progress=o.Run.Progress,
            players=o.Run.Humans.Count,maximum=o.Run.Dungeon.Layout.Map.PartyPolicy!.Maximum,
            accepted=o.Accepted.Contains(id),expiresAt=o.Until};
    }

    internal static DungeonFinderTicket? Fit(DungeonFinderInstance run,DungeonFinderTicket t)
    {
        if (!run.Listed || !t.Choices.Contains(run.Dungeon.Id) || t.WaitingReason != null ||
            t.ReadyCheck?.Complete == false) return null;
        var rules = run.Dungeon.Layout.Map.PartyPolicy!;
        var retained = run.Assistants.ToList();
        int incoming = t.AssistantIds?.Length ?? 0;
        while (run.Humans.Count + retained.Count + t.Members.Count > rules.Maximum ||
               retained.Count + incoming > rules.MaxAssistants)
        {
            var removable = retained.LastOrDefault(a => !run.PremadeAssistants.Contains(a.Id));
            if (removable == null) return null;
            retained.Remove(removable);
        }
        var existing = run.Humans.Values.Concat(retained.Select(a => a.Candidate())).ToArray();
        if (!DungeonFinderMatcher.CanBackfill(rules, existing, t.Members) || !run.CanLand(t.HumanIds().Count()))
            return null;
        return t with { AssistantIds = retained.Select(a => a.Id).ToArray() };
    }

    private static void RefreshOffers(List<DungeonFinderTicket> ready,DateTimeOffset now,Dictionary<string,DungeonRules?> policies)
    {
        Starts.Clear();
        foreach(var pair in Declined.Where(p=>p.Value<=now).ToArray())Declined.Remove(pair.Key);
        foreach(var o in Offers.Values.ToArray())
        {
            if(o.Until<=now)Declined[(o.Ticket.OwnerId,o.Run.Id)]=now.AddMinutes(2);
            if(o.Until<=now||!ready.Contains(o.Ticket)||Fit(o.Run,o.Ticket)==null)Offers.Remove(o.Ticket.OwnerId);
        }
        var runs=DungeonFinderRegistry.Assigned.Values.Distinct().Where(r=>r.Listed).ToList();
        foreach(var t in ready)
        {
            if(t.Choices.Any(k=>policies.GetValueOrDefault(k) is { } policy && policy.Minimum<policy.Maximum)
                && DungeonFinderMatcher.SelectPolicy(ready,policies,t.OwnerId) is {} start)
            {
                var rule=policies[start.DungeonId]!;
                Starts[t.OwnerId]=$"{start.Tickets.Sum(x=>x.Members.Count)}/{rule.Maximum} ready • "+(rule.AllowLateJoin?"Keep recruiting":"Closed after start");
            }
            if(Offers.ContainsKey(t.OwnerId))continue;
            var run=runs.FirstOrDefault(r=>!Declined.ContainsKey((t.OwnerId,r.Id)) &&
                !Offers.Values.Any(o=>o.Run==r) && Fit(r,t)!=null);
            if(run!=null)Offers[t.OwnerId]=new(Guid.NewGuid(),t,run,now.AddSeconds(60));
        }
    }

    private static async Task<IResult> RespondAsync(Input input,Guid id,IrlmmoDbContext db,
        WorldBossLobbyPlayers players,DateTimeOffset now,CancellationToken ct)
    {
        var ticket=DungeonFinderRegistry.Ticket(id);
        if(ticket==null)return Results.Ok(View(id));
        if(input.Action=="start")
        {
            if(ticket.OwnerId!=id || ticket.ReadyCheck?.Complete == false || !Starts.ContainsKey(id))return Error("leader","Only a ready group leader can start.");
            DungeonFinderRegistry.Seen[id]=now;
            if(await MatchAsync(db,players,now,true,ct,id))await DungeonFinderRegistry.SaveAsync(db,ct);
            return DungeonFinderRegistry.Assigned.ContainsKey(id)?Results.Ok(View(id)):Error("not_ready","The roster changed. Check the queue.");
        }
        if(!Offers.TryGetValue(ticket.OwnerId,out var o)||o.Token!=input.OfferId||o.Ticket!=ticket||o.Until<=now)
            return Error("expired","That invitation has expired.");
        if(input.Action=="decline")
        {
            Offers.Remove(ticket.OwnerId);
            Declined[(ticket.OwnerId,o.Run.Id)]=now.AddMinutes(10);
            return Results.Ok(View(id));
        }
        var parties = new Dictionary<Guid, PlayerSet>();
        if (await RefreshTicketsAsync(db, now, ct, parties)) await DungeonFinderRegistry.SaveAsync(db, ct);
        if(DungeonFinderRegistry.Ticket(id)!=ticket || Fit(o.Run,ticket) is not {} fit ||
            !DungeonFinderRegistry.Assigned.ContainsValue(o.Run))
            return Error("changed","The party or run changed. Your queue will refresh.");
        var ids=ticket.HumanIds().ToArray();
        o.Accepted.Add(id);
        if(!ids.All(o.Accepted.Contains))return Results.Ok(View(id));
        if (await BlockerAsync(db, ticket, players, now, ct) is not null ||
            ids.Any(player => DungeonFinderRegistry.Seen.GetValueOrDefault(player) < now.AddSeconds(-15)))
        {
            Offers.Remove(ticket.OwnerId);
            return Error("blocked", "All invited players must be connected, updated and ready.");
        }
        var rows=await db.Characters.AsNoTracking().Where(c=>ids.Contains(c.Id))
            .ToDictionaryAsync(c=>c.Id,c=>new DungeonFinderCharacter(c.Name,c.AvatarAppearanceJson),ct);
        if(rows.Count!=ids.Length)return Error("missing","Party changed.");
        o.Run.Assistants.RemoveAll(a=>!fit.AssistantIds!.Contains(a.Id));
        var incoming = parties[ticket.OwnerId].Assistants;
        o.Run.Assistants.AddRange(incoming);
        o.Run.PremadeAssistants.UnionWith(incoming.Select(a => a.Id));
        foreach(var player in ids)
        {
            o.Run.Roster.Add(player,rows[player]);
            o.Run.Humans.Add(player,ticket.Members.Single(m=>m.CharacterId==player));
            o.Run.Late.Add(player);
            AssignDungeon(player,o.Run,ticket);
        }
        DungeonFinderRegistry.Tickets.Remove(ticket);
        ClearTicket(ticket);
        await DungeonFinderRegistry.SaveAsync(db,ct);
        return Results.Ok(View(id));
    }
}

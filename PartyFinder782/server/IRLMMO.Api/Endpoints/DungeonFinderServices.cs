using System.Security.Claims;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Party;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonFinderEndpoints
{
    // Accessed only while holding DungeonFinderRegistry.Gate. Talking to another NPC revokes the offer.
    private sealed record Invitation(string Placement, TestDungeonLayout.FinderLink Link, DateTimeOffset Until);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TestDungeonRun,Invitation> Invitations = new();

    private static bool Present(Guid id, string mapId) =>
        DungeonFinderRegistry.Assigned.TryGetValue(id,out var room) && room.Dungeon.Id == mapId &&
        room.Dungeon.Layout.Map.Zone != null && room.Arrived.TryGetValue(id,out var player) &&
        !player.Completed && player.CombatEncounterId == null && ArenaService.Active?.Busy(id) != true;

    private static Invitation? Recent(Guid id, string? destination, DateTimeOffset now)
    {
        if (!DungeonFinderRegistry.Assigned.TryGetValue(id,out var source) || !Present(id,source.Dungeon.Id) ||
            !Invitations.TryGetValue(source.Arrived[id],out var offer) || offer.Until <= now ||
            offer.Link.DungeonId != destination || !source.Dungeon.Layout.Map.Objects.Any(n =>
                n.Id == offer.Placement && n.FinderService == offer.Link && n.Interactable)) return null;
        return offer;
    }

    internal static async Task<object?> OfferServiceAsync(IrlmmoDbContext db, DungeonFinderInstance source, Guid id,
        TestDungeonLayout.Placement npc, DateTimeOffset now, ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!source.Arrived.TryGetValue(id,out var actor)) return null;
        Invitations.Remove(actor);
        if (npc.FinderService is not { } link || !Present(id,source.Dungeon.Id)) return null;
        var party = await RosterAsync(db,id,ct);
        var profile = party.Players.FirstOrDefault(p=>p.CharacterId==id);
        var entry = (await UnlockedAsync(db,party.HumanIds(),ct)).FirstOrDefault(d =>
            d.Id==link.DungeonId && d.Layout.Map.Zone==null &&
            ((!d.Private && SeasonPublication.Allowed(d,now,false)) ||
                (principal.HasClaim("mfa","true") && TestDungeonEndpoints.HasStaffRole(principal))));
        object Closed(string reason) => new {spawn=npc.Id,npc=npc.ContentId,link.Title,link.Introduction,reason};
        if (!party.IsValid || profile == null) return Closed("Check your active classes and party size.");
        if (entry == null) return Closed("The dungeon is closed or a party member still needs its unlock quest.");
        if (!link.Accepts(entry.Id,party.Players.Select(p=>p.Level)))
            return Closed($"Everyone needs an active class at level {link.MinimumLevel} or higher.");
        if (Choices([entry],entry.Id,null,party).Length != 1)
            return Closed("Check your party size and the limit on AI companions.");
        Invitations.Add(actor,new(npc.Id,link,now.AddMinutes(2)));
        return new {
            spawn=npc.Id, npc=npc.ContentId, link.Title, link.Introduction, link.MinimumLevel,
            roles=profile.Roles.Select(GroupFinderLobby.RoleKey),
            preferredRole=GroupFinderLobby.RoleKey(Candidate(profile).PreferredRole),
            canQueue=party.LeaderId==id, partySize=party.PartySize,
            dungeons=new[]{ new { entry.Id, entry.Stage, entry.Layout.Map.Name, entry.Description,
                entry.Layout.Map.MinimumRecommendedLevel, entry.Layout.Map.MaximumRecommendedLevel,
                entry.Layout.Map.TargetMinutes, partySummary=entry.Layout.Map.PartyPolicy?.Summary() } }
        };
    }

    internal static DungeonClaims.Registration? RegistrationFor(DungeonFinderTicket ticket)
    {
        var registration = DungeonFinderRegistry.Services.GetValueOrDefault(ticket.OwnerId);
        return registration!=null && MatchesRegistration(ticket,registration) ? registration : null;
    }

    internal static bool MatchesRegistration(DungeonFinderTicket ticket, DungeonClaims.Registration registration) =>
        registration.QueuedAt == ticket.QueuedAt && registration.Destination == ticket.SelectedDungeonId &&
        registration.Members.Contains(ticket.OwnerId);

    // The first assistant or invitation can create a party for a solo leader.
    // The registration belongs to the leader's ticket, not the initial party ID.
    internal static DungeonClaims.Registration? FollowGuideRoster(DungeonFinderTicket ticket,
        DungeonClaims.Registration registration, Guid leader, Guid[] humans)
    {
        if (leader != ticket.OwnerId || !MatchesRegistration(ticket,registration) ||
            !humans.Contains(leader)) return null;
        return registration.Members.SequenceEqual(humans) ? registration : registration with { Members=humans };
    }

    // Validate the current roster against the published service on every refresh.
    private static bool StillEligible(PublishedDungeon[] allowed, DungeonFinderTicket ticket,
        DungeonClaims.Registration registration, PlayerSet party)
    {
        if (!party.IsValid || party.LeaderId != ticket.OwnerId) return false;
        // Proximity and source membership are admission checks. Afterwards use the
        // published guide and this exact ticket, even if the entire village emptied.
        var guide = allowed.FirstOrDefault(d=>d.Id==registration.MapId && d.Layout.Map.Zone!=null);
        var npc = guide?.Layout.Map.Objects.FirstOrDefault(o=>o.Id==registration.Placement && o.Kind==1 && o.Interactable);
        return npc?.FinderService is { } link && link.Accepts(ticket.SelectedDungeonId,party.Players.Select(p=>p.Level)) &&
            allowed.Any(d=>d.Id==link.DungeonId && d.Layout.Map.Zone==null);
    }

    private static void AssignDungeon(Guid id, DungeonFinderInstance next, DungeonFinderTicket ticket)
    {
        if (DungeonFinderRegistry.Assigned.TryGetValue(id,out var source))
        {
            if (source.Dungeon.Layout.Map.Zone == null || next.Dungeon.Id != ticket.SelectedDungeonId)
                throw new InvalidOperationException("Dungeon service assignment changed.");
            next.Claims.ReturnRoutes[id]=new(source.Id,source.Dungeon.Id,ticket.PartyId ?? ticket.OwnerId,ticket.OwnerId);
            source.Depart(id);
        }
        DungeonFinderRegistry.Assigned[id]=next;
    }

    internal static async Task<DungeonFinderInstance?> ReturnFromServiceAsync(IrlmmoDbContext db,
        DungeonFinderInstance instance, Guid id, ClaimsPrincipal principal, Guid user, DateTimeOffset now, CancellationToken ct)
    {
        // Leaving a shared map does not withdraw the player's dungeon request.
        var origin=instance.Claims.ReturnRoutes.GetValueOrDefault(id);
        var player=instance.Roster[id];
        instance.Depart(id);
        DungeonFinderRegistry.Assigned.Remove(id);
        if (origin==null) return null;
        var destination=(await UnlockedAsync(db,[id],ct)).FirstOrDefault(d=>d.Id==origin.MapId && d.Layout.Map.Zone!=null);
        if (destination==null || !await SeasonPublication.Access(principal,db,user,destination,now,ct) ||
            (destination.Private && (!principal.HasClaim("mfa","true") || !TestDungeonEndpoints.HasStaffRole(principal)))) return null;
        var party=await RosterAsync(db,id,ct);
        var group=party.PartyId==origin.Group ? origin.Group : id;
        var room=DungeonFinderRegistry.Assigned.Values.FirstOrDefault(r=>r.Claims.ReturnGroup==group &&
            r.Claims.ArrivedFrom==instance.Id && r.Dungeon.Id==origin.MapId && r.Dungeon.Revision==destination.Revision &&
            r.Roster.Count<5 && r.Arrived.Values.All(a=>a.CombatEncounterId==null && !a.Completed));
        if(room==null){
            room=new DungeonFinderInstance(destination,new Dictionary<Guid,DungeonFinderCharacter>{{id,player}}){Leader=id};
            room.Claims.ReturnGroup=group;
            room.Claims.ArrivedFrom=instance.Id;
        } else room.Roster[id]=player;
        if(id==party.LeaderId) room.Leader=id;
        var member=party.Players.FirstOrDefault(p=>p.CharacterId==id);
        if(member!=null && member.Roles.Any())room.Humans[id]=Candidate(member);
        DungeonFinderRegistry.Assigned[id]=room;
        return room;
    }
}

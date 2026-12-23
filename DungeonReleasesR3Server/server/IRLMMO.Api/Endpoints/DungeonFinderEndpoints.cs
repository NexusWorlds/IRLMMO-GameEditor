using System.Security.Claims;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Housing;
using IRLMMO.Core.Party;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonFinderEndpoints
{
    internal static void Forget(string dungeon)
    {
        foreach(var key in DungeonFinderRegistry.Assigned.Where(p=>p.Value.Dungeon.Id==dungeon).Select(p=>p.Key).ToArray())
            DungeonFinderRegistry.Assigned.Remove(key);
        var owners=DungeonFinderRegistry.Tickets.Where(t=>t.SelectedDungeonId==dungeon)
            .Select(t=>t.OwnerId).ToHashSet();
        foreach(var owner in Offers.Where(p=>owners.Contains(p.Key)||p.Value.Run.Dungeon.Id==dungeon)
            .Select(p=>p.Key).ToArray())Offers.Remove(owner);
        foreach(var owner in owners)Starts.Remove(owner);
        DungeonFinderRegistry.Tickets.RemoveAll(t=>owners.Contains(t.OwnerId));
    }

    private static async Task<bool> Testers(IrlmmoDbContext db,Guid[] ids,CancellationToken ct)
    {
        var owners=await db.Characters.AsNoTracking().Where(c=>ids.Contains(c.Id)).Select(c=>c.UserId).ToListAsync(ct);
        if(ids.Length==0||owners.Count!=ids.Length)return false;
        foreach(var user in owners.Distinct())
            if(await DungeonReleases.For(db,user,ct)==DungeonReleases.Access.None)return false;
        return true;
    }

    private static async Task CheckAccess(ClaimsPrincipal principal,IrlmmoDbContext db, Guid id,CancellationToken ct)
    {
        var run=DungeonFinderRegistry.Assigned.GetValueOrDefault(id);
        var ticket=DungeonFinderRegistry.Ticket(id);
        var selected=ticket?.SelectedDungeonId;
        if(run?.Dungeon.Private!=true && !PublishedDungeonCatalog.All.Any(d=>d.Private&&d.Id==selected))return;
        if(principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)&&await Testers(db,[id],ct))return;
        if(run?.Dungeon.Private==true){run.Depart(id);DungeonFinderRegistry.Assigned.Remove(id);}
        if(ticket!=null){DungeonFinderRegistry.Tickets.Remove(ticket);Offers.Remove(ticket.OwnerId);}
        await DungeonFinderRegistry.SaveAsync(db,ct);
    }

    private sealed record Input(string Action, string? Role, string? DungeonId, string? DungeonType=null, Guid? OfferId=null);
    private sealed record PlayerSet(Guid? PartyId, Guid LeaderId, WorldBossFinderProfile[] Players,
        DungeonFinderAssistant[] Assistants, int HumanCount)
    {
        public int PartySize => HumanCount + Assistants.Length;
        public bool IsValid => Players.Length == HumanCount && Players.All(member => member.Level >= 1)
            && PartySize <= DungeonFinderMatcher.PartySize;
        public Guid[] HumanIds() => Players.Select(player => player.CharacterId).ToArray();
    }

    internal static void MapDungeonFinder(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/game/dungeon-finder").RequireAuthorization();
        group.MapGet("", StatusAsync);
        group.MapGet("/catalogue", CatalogueAsync);
        group.MapPost("", ChangeAsync);
        group.MapPost("/run", TestDungeonEndpoints.ActAsync);
    }

    private static async Task<IResult> StatusAsync(ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver,
        IrlmmoDbContext db, WorldBossLobbyPlayers players, TimeProvider clock, CancellationToken ct)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, ct);
        if (!resolved.Success) return Error(resolved.ErrorCode!, resolved.Message!, resolved.StatusCode);
        var id = resolved.Context!.Character.Id;
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try
        {
            await DungeonFinderRegistry.LoadAsync(db, ct);
            await CheckAccess(principal,db,id,ct);
            var now = clock.GetUtcNow();
            if (DungeonFinderRegistry.Tickets.Count > 0)
            {
                DungeonFinderRegistry.Seen[id] = now;
                if (await MatchAsync(db, players, now, false, ct))
                    await DungeonFinderRegistry.SaveAsync(db, ct);
            }
            return Results.Ok(View(id));
        }
        finally { DungeonFinderRegistry.Gate.Release(); }
    }

    private static async Task<IResult> CatalogueAsync(ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver,
        IrlmmoDbContext db, CancellationToken ct)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, ct);
        if (!resolved.Success) return Error(resolved.ErrorCode!, resolved.Message!, resolved.StatusCode);
        var character = resolved.Context!.Character;
        if (!await IsAtWantedBoardAsync(db, character.Id, ct))
            return Error("wanted_board_at_tavern", "Visit the Wanted Board in the Tavern.");
        var party = await RosterAsync(db, character.Id, ct);
        var accessible = party.IsValid
            ? await UnlockedAsync(db, party.HumanIds(), ct)
            : Array.Empty<PublishedDungeon>();
        if(!principal.HasClaim("mfa","true")||!TestDungeonEndpoints.HasStaffRole(principal))
            accessible=accessible.Where(d=>!d.Private).ToArray();
        var profile = party.Players.Single(player => player.CharacterId == character.Id);
        GroupFinderRole? preferred;
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try
        {
            await DungeonFinderRegistry.LoadAsync(db, ct);
            preferred = DungeonFinderRegistry.PreferredRoles.TryGetValue(character.Id, out var savedRole) ? savedRole : null;
        }
        finally { DungeonFinderRegistry.Gate.Release(); }
        return Results.Ok(new
        {
            dungeons = accessible.Select(entry => new
            {
                entry.Id, entry.Stage, entry.Layout.Map.Name, entry.Description, entry.Layout.Map.MinimumRecommendedLevel,
                entry.Layout.Map.MaximumRecommendedLevel, entry.Layout.Map.TargetMinutes,
                dungeonType = TypeOf(entry), partySummary=entry.Layout.Map.PartyPolicy?.Summary()
            }),
            roles = profile.Roles.Select(GroupFinderLobby.RoleKey),
            preferredRole = preferred is { } role && profile.Roles.Contains(role) ? GroupFinderLobby.RoleKey(role) : null,
            canQueue = party.LeaderId == character.Id,
            partySize = party.PartySize,
            rituals = WorldBossRitualCatalog.All,
            ritualDungeonLevel = WorldBossRitualCatalog.DungeonLevel,
            ritualQuestLevel = WorldBossRitualCatalog.QuestLevel
        });
    }

    private static async Task<IResult> ChangeAsync(Input input, ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver, IrlmmoDbContext db, WorldBossLobbyPlayers players,
        TimeProvider clock, CancellationToken ct)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, ct);
        if (!resolved.Success) return Error(resolved.ErrorCode!, resolved.Message!, resolved.StatusCode);
        var id = resolved.Context!.Character.Id;
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try
        {
            await DungeonFinderRegistry.LoadAsync(db, ct);
            await CheckAccess(principal,db,id,ct);
            var waiting = DungeonFinderRegistry.Ticket(id);
            if (input.Action == "leave")
            {
                if (DungeonFinderRegistry.Tickets.Count > 0)
                {
                    var changed = await RefreshTicketsAsync(db, clock.GetUtcNow(), ct);
                    waiting = DungeonFinderRegistry.Ticket(id);
                    if (waiting is not null) DungeonFinderRegistry.Tickets.Remove(waiting);
                    if (changed || waiting is not null) await DungeonFinderRegistry.SaveAsync(db, ct);
                }
                return Results.Ok(View(id));
            }
            if(input.Action is "start" or "accept" or "decline")
                return await RespondAsync(input,id,db,players,clock.GetUtcNow(),ct);
            if (input.Action is not ("queue" or "role"))
                return Error("dungeon_action", "Choose a dungeon queue action.", 400);
            if (waiting is not null || DungeonFinderRegistry.Assigned.ContainsKey(id)) return Results.Ok(View(id));
            if (!await IsAtWantedBoardAsync(db, id, ct))
                return Error("wanted_board_at_tavern", "Visit the Wanted Board in the Tavern.");

            var party = await RosterAsync(db, id, ct);
            if (input.Action == "queue" && party.LeaderId != id)
                return Error("party_leader_required", "Your party leader can queue at the Wanted Board.");
            if (!party.IsValid)
                return Error("dungeon_party_invalid", "Every member needs an active class and your party must fit in five seats.");
            var selected = party.Players.Single(member => member.CharacterId == id);
            if (!selected.Roles.Any(role => GroupFinderLobby.RoleKey(role) == input.Role))
                return Error("dungeon_role_unavailable", "Choose a role available to your active class.", 400);
            var preferred = selected.Roles.Single(role => GroupFinderLobby.RoleKey(role) == input.Role);
            if (input.Action == "role")
            {
                DungeonFinderRegistry.PreferredRoles[id] = preferred;
                await DungeonFinderRegistry.SaveAsync(db, ct);
                return Results.Ok(View(id));
            }
            var ids = party.HumanIds();
            if (ids.Any(member => DungeonFinderRegistry.Assigned.ContainsKey(member) || DungeonFinderRegistry.Ticket(member) is not null))
                return Error("party_already_queued", "A party member is already in the finder or a dungeon.");
            var unlocked = await UnlockedAsync(db, ids, ct);
            if(!principal.HasClaim("mfa","true")||!TestDungeonEndpoints.HasStaffRole(principal))
                unlocked=unlocked.Where(d=>!d.Private).ToArray();
            if (unlocked.Length == 0 || (input.DungeonId is { } requested && !unlocked.Any(entry => entry.Id == requested)))
                return Error("dungeon_locked", "Every party member must complete the selected dungeon's Unlock Quest.");

            var now = clock.GetUtcNow();
            DungeonFinderRegistry.PreferredRoles[id] = preferred;
            var choices = Choices(unlocked, input.DungeonId,input.DungeonType,party.HumanCount);
            if(choices.Length==0)return Error("dungeon_type","No unlocked dungeon of that type fits your party.");
            var ticket = new DungeonFinderTicket(id, party.PartyId, now, input.DungeonId, choices, [],DungeonType:input.DungeonType);
            DungeonFinderRegistry.Tickets.Add(ticket.FollowParty(id, party.PartyId, party.Players.Select(Candidate).ToArray(),
                party.Assistants, choices, null));
            DungeonFinderRegistry.Seen[id] = now;
            await MatchAsync(db, players, now, true, ct);
            await DungeonFinderRegistry.SaveAsync(db, ct);
            return Results.Ok(View(id));
        }
        finally { DungeonFinderRegistry.Gate.Release(); }
    }

    private static GroupFinderCandidate Candidate(WorldBossFinderProfile player)
    {
        if (DungeonFinderRegistry.PreferredRoles.TryGetValue(player.CharacterId, out var role) && player.Roles.Contains(role))
            return new(player.CharacterId, role);
        return new(player.CharacterId, player.Roles[0], player.Roles.Skip(1).Select(secondary => (GroupFinderRole?)secondary).FirstOrDefault());
    }

    private static async Task<bool> MatchAsync(IrlmmoDbContext db, WorldBossLobbyPlayers players,
        DateTimeOffset now, bool immediate, CancellationToken ct, Guid? startOwner=null)
    {
        if (!immediate && now < DungeonFinderRegistry.NextMatchAt) return false;
        DungeonFinderRegistry.NextMatchAt = now.AddMilliseconds(750);
        var cutoff = now.AddSeconds(-15);
        foreach (var id in DungeonFinderRegistry.Seen.Where(entry => entry.Value < cutoff).Select(entry => entry.Key).ToArray())
            DungeonFinderRegistry.Seen.Remove(id);

        var partyByOwner = new Dictionary<Guid, PlayerSet>();
        var changed = await RefreshTicketsAsync(db, now, ct, partyByOwner);
        var ready = new List<DungeonFinderTicket>();
        foreach (var ticket in DungeonFinderRegistry.Tickets)
        {
            if (ticket.WaitingReason is not null) continue;
            var ids = ticket.HumanIds().ToArray();
            if (ticket.Members.Count < DungeonFinderMatcher.PartySize
                && ids.Any(id => !DungeonFinderRegistry.Seen.ContainsKey(id))) continue;

            var blocked = false;
            foreach (var id in ids)
            {
                if (await players.ReadyBlockerAsync(id, ct) is null) continue;
                blocked = true;
                break;
            }
            if (!blocked) ready.Add(ticket);
        }

        var policies=PublishedDungeonCatalog.All.ToDictionary(d=>d.Id,d=>d.Layout.Map.PartyPolicy);
        while (DungeonFinderMatcher.SelectPolicy(ready,policies,startOwner) is { } match)
        {
            changed = true;
            var dungeon = PublishedDungeonCatalog.All.Single(entry => entry.Id == match.DungeonId);
            var ids = match.Tickets.SelectMany(ticket => ticket.HumanIds()).Distinct().ToArray();
            var names = await db.Characters.AsNoTracking().Where(row => ids.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => new DungeonFinderCharacter(row.Name, row.AvatarAppearanceJson), ct);
            if (names.Count == ids.Length)
            {
                var assistants = match.Tickets.SelectMany(ticket => partyByOwner[ticket.OwnerId].Assistants
                    .Where(assistant => ticket.AssistantIds?.Contains(assistant.Id) == true)).ToArray();
                var instance = new DungeonFinderInstance(dungeon, names, assistants: assistants){Leader=match.Tickets.First().OwnerId};
                foreach(var t in match.Tickets)
                    foreach(var human in t.Members.Where(m=>ids.Contains(m.CharacterId)))
                        instance.Humans[human.CharacterId]=human;
                foreach (var id in ids) DungeonFinderRegistry.Assigned.Add(id, instance);
            }
            foreach (var ticket in match.Tickets)
            {
                ready.RemoveAll(row => row.OwnerId == ticket.OwnerId);
                if (names.Count == ids.Length) DungeonFinderRegistry.Tickets.RemoveAll(row => row.OwnerId == ticket.OwnerId);
            }
            if(startOwner!=null)break;
        }
        RefreshOffers(ready,now,policies);
        return changed;
    }

    private static async Task<bool> RefreshTicketsAsync(IrlmmoDbContext db, DateTimeOffset now, CancellationToken ct,
        Dictionary<Guid, PlayerSet>? parties = null)
    {
        var changed = false;
        var groupIds = new HashSet<Guid>();
        var queuedOwners = DungeonFinderRegistry.Tickets.Select(ticket => ticket.OwnerId).ToHashSet();
        var current = new List<DungeonFinderTicket>();
        foreach (var ticket in DungeonFinderRegistry.Tickets.OrderBy(row => row.QueuedAt).ThenBy(row => row.OwnerId))
        {
            var party = await RosterAsync(db, ticket.OwnerId, ct);
            // Accepting an invite joins the leader's queue if that leader already queued.
            if ((party.LeaderId != ticket.OwnerId && queuedOwners.Contains(party.LeaderId))
                || !groupIds.Add(party.PartyId ?? ticket.OwnerId))
            {
                changed = true;
                continue;
            }
            var ids = party.HumanIds();
            var unlocked = party.IsValid ? Choices(await UnlockedAsync(db, ids, ct), ticket.SelectedDungeonId,ticket.DungeonType,party.HumanCount) : [];
            if(ticket.SelectedDungeonId is {} selected && PublishedDungeonCatalog.All.Any(d=>d.Id==selected&&d.Private)&&!unlocked.Contains(selected)){
                Offers.Remove(ticket.OwnerId);changed=true;continue;
            }
            var reason = !party.IsValid ? "Your party needs active classes and up to five seats."
                : ids.Any(DungeonFinderRegistry.Assigned.ContainsKey) ? "A party member is in a dungeon."
                : unlocked.Length == 0 ? "Waiting for a dungeon that fits the party and is unlocked by everyone." : null;
            if (reason is null && party.Assistants.Length > 0 && party.PartyId is Guid partyId
                && await db.PartyInvites.AsNoTracking().AnyAsync(invite => invite.PartyId == partyId
                    && invite.Status == PartyInviteStatus.Pending && invite.ExpiresAt > now, ct))
                reason = "Waiting for an invited player.";
            var updated = ticket.FollowParty(party.LeaderId, party.PartyId, party.Players.Select(Candidate).ToArray(),
                party.Assistants, unlocked, reason);
            current.Add(updated);
            parties?.Add(updated.OwnerId, party);
            changed |= !ReferenceEquals(ticket, updated);
        }
        if (changed)
        {
            DungeonFinderRegistry.Tickets.Clear();
            DungeonFinderRegistry.Tickets.AddRange(current);
        }
        return changed;
    }

    private static string[] Choices(IEnumerable<PublishedDungeon> unlocked, string? selected,string? type,int humans) =>
        unlocked.Where(d=>(selected!=null||!d.Private) && (type==null||type==TypeOf(d)) && humans<=(d.Layout.Map.PartyPolicy?.Maximum??5)).Select(entry => entry.Id).Where(id => selected is null || id == selected)
            .Order(StringComparer.Ordinal).ToArray();

    private static async Task<PlayerSet> RosterAsync(IrlmmoDbContext db, Guid id, CancellationToken ct)
    {
        var party = await (from member in db.PartyMembers.AsNoTracking()
                           join row in db.Parties.AsNoTracking() on member.PartyId equals row.Id
                           where member.CharacterId == id && row.Status == PartyStatus.Active
                           select row).SingleOrDefaultAsync(ct);
        var ids = party is null ? new[] { id } : await db.PartyMembers.AsNoTracking().Where(row => row.PartyId == party.Id)
            .Select(row => row.CharacterId).ToArrayAsync(ct);
        var players = await RosterPlayers(db, ids).ToArrayAsync(ct);
        var assistants = party is null ? [] : await db.PartyAssistants.AsNoTracking()
            .Where(row => row.PartyId == party.Id && ids.Contains(row.SummonerCharacterId)
                && (row.Origin != MercenaryRules.Origin || db.Set<MercenaryContractEntity>().Any(c => c.Id == row.Id && c.Remaining > 0)))
            .OrderBy(row => row.JoinedAt).ThenBy(row => row.RoleOrdinal).ThenBy(row => row.Id)
            .Select(row => new DungeonFinderAssistant(row.Id, row.PartyId, row.SummonerCharacterId,
                row.DisplayName, row.AssistantRoleKey, row.ClassId, row.Level, row.RoleOrdinal)).ToArrayAsync(ct);
        return new(party?.Id, party?.LeaderCharacterId ?? id, players, assistants, ids.Length);
    }

    internal static IQueryable<WorldBossFinderProfile> RosterPlayers(IrlmmoDbContext db, Guid[] ids) =>
        db.Characters.AsNoTracking().Where(row => ids.Contains(row.Id) && row.Status == "active")
            .OrderBy(row => row.Id)
            .Select(row => new WorldBossFinderProfile(row.Id, row.Name, row.CurrentClassId,
                db.CharacterClasses.Where(level => level.CharacterId == row.Id && level.ClassId == row.CurrentClassId)
                    .Select(level => level.Level).FirstOrDefault()));

    private static async Task<PublishedDungeon[]> UnlockedAsync(IrlmmoDbContext db, Guid[] ids, CancellationToken ct)
    {
        var keys = PublishedDungeonCatalog.All.Select(entry => entry.UnlockQuestId).Distinct().ToArray();
        var claims = await db.CharacterObjectives.AsNoTracking().Where(row => ids.Contains(row.CharacterId)
                && keys.Contains(row.ObjectiveDefinitionKey) && row.Status == "claimed")
            .Select(row => new { row.CharacterId, row.ObjectiveDefinitionKey }).ToListAsync(ct);
        var all=PublishedDungeonCatalog.All;
        var testing=all.Any(d=>d.Private)&&await Testers(db,ids,ct);
        return all.Where(d=>d.Allows(testing,ids.All(id=>claims.Any(row=>
            row.CharacterId==id&&row.ObjectiveDefinitionKey==d.UnlockQuestId)))).ToArray();
    }

    // Match the approach point used by Android's TavernWantedBoard.
    private const int WantedBoardX = -1230;
    private const int WantedBoardY = 1740;
    private const int WantedBoardRange = 350;

    private static Task<bool> IsAtWantedBoardAsync(IrlmmoDbContext db, Guid id, CancellationToken ct) =>
        db.HomeOccupants.AsNoTracking().AnyAsync(row => row.CharacterId == id && row.HomeId == TavernPlan.HomeId && row.LeftAt == null
            && (row.PositionXCm - WantedBoardX) * (row.PositionXCm - WantedBoardX)
                + (row.PositionYCm - WantedBoardY) * (row.PositionYCm - WantedBoardY) <= WantedBoardRange * WantedBoardRange, ct);


    private static object View(Guid id)
    {
        var ticket = DungeonFinderRegistry.Ticket(id);
        var assigned = DungeonFinderRegistry.Assigned.GetValueOrDefault(id);
        return new
        {
            queue = ticket is null ? null : new
            {
                ticket.QueuedAt, partySize = ticket.Members.Count, ticket.WaitingReason,
                ticket.DungeonType,
                maximum=ticket.Choices.Select(key=>PublishedDungeonCatalog.All.FirstOrDefault(d=>d.Id==key)?.Layout.Map.PartyPolicy?.Maximum??5).DefaultIfEmpty(5).Max(),
                canStart=ticket.OwnerId==id && Starts.ContainsKey(id),
                startSummary=ticket.OwnerId==id ? Starts.GetValueOrDefault(id) : null,
                offer=OfferView(ticket,id),
                dungeon = PublishedDungeonCatalog.All.FirstOrDefault(entry => entry.Id == ticket.SelectedDungeonId)?.Label
            },
            travel = assigned == null ? null : new { runId = assigned.Id, dungeon = assigned.Dungeon.Label }
        };
    }

    private static IResult Error(string error, string message, int status = 409) =>
        Results.Json(new { error, message }, statusCode: status);
}

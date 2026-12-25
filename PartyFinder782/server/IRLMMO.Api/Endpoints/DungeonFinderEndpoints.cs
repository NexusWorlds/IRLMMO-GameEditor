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
    internal static void Forget(string dungeon)
    {
        foreach(var key in DungeonFinderRegistry.Assigned.Where(p=>p.Value.Dungeon.Id==dungeon).Select(p=>p.Key).ToArray())
            DungeonFinderRegistry.Assigned.Remove(key);
        var owners=DungeonFinderRegistry.Tickets.Where(t=>t.SelectedDungeonId==dungeon)
            .Select(t=>t.OwnerId).ToHashSet();
        foreach(var owner in Offers.Where(p=>owners.Contains(p.Key)||p.Value.Run.Dungeon.Id==dungeon)
            .Select(p=>p.Key).ToArray())Offers.Remove(owner);
        foreach(var owner in owners){Starts.Remove(owner); DungeonFinderRegistry.Services.Remove(owner);}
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
        if (ticket != null)
        {
            Notify(ticket, "Queue cancelled. Everyone needs dungeon testing permission and a verified staff login.");
            DungeonFinderRegistry.Tickets.Remove(ticket);
        }
        await DungeonFinderRegistry.SaveAsync(db,ct);
    }

    internal sealed record Input(string Action, string? Role, string? DungeonId, string? DungeonType=null, Guid? OfferId=null, Guid? ReadyCheckId=null);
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
        ReadyEnabled = endpoints.ServiceProvider.GetRequiredService<IConfiguration>().GetValue<bool>("DungeonFinder:ReadyCheck");
        finderLog = endpoints.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DungeonFinder");
        var group = endpoints.MapGroup("/api/game/dungeon-finder").RequireAuthorization();
        group.MapGet("", StatusAsync);
        group.MapGet("/catalogue", CatalogueAsync);
        group.MapGet("/festival", FestivalAsync);
        group.MapPost("", ChangeAsync);
        group.MapPost("/run", TestDungeonEndpoints.ActAsync);
    }

    internal static async Task<IResult> StatusAsync(HttpRequest request, ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver,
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
                await PulseAsync(db, id, request, players, now, ct);
                if (await MatchAsync(db, players, now, false, ct))
                    await DungeonFinderRegistry.SaveAsync(db, ct);
            }
            return Results.Ok(View(id));
        }
        catch
        {
            DungeonFinderRegistry.ReloadRequired();
            throw;
        }
        finally { DungeonFinderRegistry.Gate.Release(); }
    }

    private const string FestivalVillage = "frostlight_bellrunner";

    private static string FestivalEntrance=>SeasonPublication.Festival(DateTimeOffset.UtcNow) is {} active
        ?SeasonPublication.Locations(active.Info).Entry??"":"";
    private static bool FestivalMember(string id)=>SeasonPublication.Festival(DateTimeOffset.UtcNow) is {} active&&
        SeasonPublication.Locations(active.Info).Contains(id);
    private static async Task<bool> FestivalParty(IrlmmoDbContext db,Guid[] ids,DateTimeOffset now,CancellationToken ct)=>
        SeasonPublication.Festival(now) is {} active&&(!active.Info.StaffOnly||await Testers(db,ids,ct));

    private static async Task<bool> FestivalOpenAsync(ClaimsPrincipal principal, IrlmmoDbContext db,
        DateTimeOffset now, CancellationToken ct) =>
        Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"), out var user) &&
        await SeasonPublication.FestivalVisible(principal, db, user, now, ct) &&
        PublishedDungeonCatalog.All.Any(d => d.Id == FestivalEntrance && d.Layout.Map.Zone!=null);

    // A reconnect can leave a solo character marked as arrived while its new client is outside.
    // Only reissue the existing run, with the same map revision, stage and access checks.
    private static DungeonFinderInstance? FestivalResume(Guid id, Guid[] people, IEnumerable<PublishedDungeon> allowed)
    {
        if(people.Length!=1 || people[0]!=id || DungeonFinderRegistry.Ticket(id)!=null ||
            !DungeonFinderRegistry.Assigned.TryGetValue(id,out var run) || run.Roster.Count!=1 ||
            !run.Roster.ContainsKey(id) || !run.Arrived.TryGetValue(id,out var player) || player.Completed ||
            !FestivalMember(run.Dungeon.Id) || run.Dungeon.Layout.Map.Zone==null ||
            !allowed.Any(d=>d.Id==run.Dungeon.Id && d.Stage==run.Dungeon.Stage && d.Revision==run.Dungeon.Revision))
            return null;
        return run;
    }

    private static async Task<IResult> FestivalAsync(ClaimsPrincipal principal, AuthenticatedCharacterContextResolver resolver,
        IrlmmoDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, ct);
        if (!resolved.Success) return Error(resolved.ErrorCode!, resolved.Message!, resolved.StatusCode);
        var id = resolved.Context!.Character.Id;
        var now = clock.GetUtcNow();
        bool staff = TestDungeonEndpoints.HasStaffRole(principal);
        IResult Hidden(string reason) => staff && SeasonPublication.Festival(now)!=null
            ? Results.Ok(new { available=false, reason }) : Results.Ok(new { available=false });
        if (!await FestivalOpenAsync(principal, db, now, ct))
            return Hidden(!principal.HasClaim("mfa","true") ? "Sign in again with staff MFA to test the festival." :
                "Check Dungeon Testing permission and the festival entrance map.");
        var party = await RosterAsync(db, id, ct);
        if (!party.IsValid || party.LeaderId != id) return Hidden("Only the leader of a valid party can enter the festival.");
        var ids = party.HumanIds();
        var unlocked = await UnlockedAsync(db, ids, ct);
        if (!principal.HasClaim("mfa","true") || !TestDungeonEndpoints.HasStaffRole(principal))
            unlocked = unlocked.Where(d => !d.Private && SeasonPublication.Allowed(d,now,false)).ToArray();
        if (!await FestivalParty(db,ids,now,ct)||Choices(unlocked, FestivalEntrance, null, party).Length != 1)
            return Hidden(!principal.HasClaim("mfa","true") ? "Check your staff MFA login for test maps." :
                "Check event map access, Dungeon Testing permission and party capacity.");
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try
        {
            await DungeonFinderRegistry.LoadAsync(db, ct);
            var available = ids.All(member => !DungeonFinderRegistry.Assigned.ContainsKey(member) &&
                DungeonFinderRegistry.Ticket(member) is null);
            if (!available && FestivalResume(id,ids,unlocked)==null)
                return Hidden("Finish the current dungeon or leave the queue before entering the festival.");
            return Results.Ok(new { available=true });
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
            accessible=accessible.Where(d=>!d.Private&&SeasonPublication.Allowed(d,DateTimeOffset.UtcNow,false)).ToArray();
        var profile = party.Players.Single(player => player.CharacterId == character.Id);
        GroupFinderRole? preferred;
        await DungeonFinderRegistry.Gate.WaitAsync(ct);
        try
        {
            await DungeonFinderRegistry.LoadAsync(db, ct);
            preferred = DungeonFinderRegistry.PreferredRoles.TryGetValue(character.Id, out var savedRole) ? savedRole : null;
        }
        catch
        {
            DungeonFinderRegistry.ReloadRequired();
            throw;
        }
        finally { DungeonFinderRegistry.Gate.Release(); }
        return Results.Ok(new
        {
            dungeons = accessible.Where(d=>d.Layout.Map.Zone?.Entry!=false).Select(entry => new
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

    internal static async Task<IResult> ChangeAsync(Input input, HttpRequest request, PartyService parties, ClaimsPrincipal principal,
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
            var now = clock.GetUtcNow();
            var compatible = await PulseAsync(db, id, request, players, now, ct);
            var waiting = DungeonFinderRegistry.Ticket(id);
            if (ReadyEnabled && !compatible && input.Action != "leave")
                return Error("finder_update", UpdateRequired, 426);
            if (input.Action is "ready" or "declineReady")
                return await ReadyAsync(input, resolved.Context, db, parties, players, now, ct);
            if (input.Action == "leave")
            {
                if (DungeonFinderRegistry.Tickets.Count > 0)
                {
                    var changed = await RefreshTicketsAsync(db, clock.GetUtcNow(), ct);
                    waiting = DungeonFinderRegistry.Ticket(id);
                    if (waiting is not null)
                    {
                        ClearTicket(waiting);
                        DungeonFinderRegistry.Tickets.Remove(waiting);
                    }
                    if (changed || waiting is not null) await DungeonFinderRegistry.SaveAsync(db, ct);
                }
                return Results.Ok(View(id));
            }
            if(input.Action is "start" or "accept" or "decline")
                return await RespondAsync(input,id,db,players,clock.GetUtcNow(),ct);
            // This shortcut never accepts a client-supplied map, role or queue options.
            var festival = input.Action == "festival";
            if(!festival&&input.Action=="queue"&&input.DungeonId!=null&&PublishedDungeonCatalog.All.Any(d=>d.Id==input.DungeonId&&d.Layout.Map.Zone?.Entry==false))
                return Error("dungeon_access","Use the festival entrance or a linked route to visit this map.",403);
            if (festival)
            {
                if (!await FestivalOpenAsync(principal, db, now, ct))
                    return Error("festival_closed", "The festival is unavailable.", 403);
                if (waiting==null && DungeonFinderRegistry.Assigned.ContainsKey(id))
                {
                    var roster=await RosterAsync(db,id,ct);
                    var peers=roster.HumanIds();
                    if(!roster.IsValid || roster.LeaderId!=id || peers.Length!=1)
                        return Error("festival_busy","Finish your current dungeon before entering the festival.");
                    var allowed=await UnlockedAsync(db,peers,ct);
                    if(!principal.HasClaim("mfa","true") || !TestDungeonEndpoints.HasStaffRole(principal))
                        allowed=allowed.Where(d=>!d.Private && SeasonPublication.Allowed(d,now,false)).ToArray();
                    var resume=FestivalResume(id,peers,allowed);
                    if(resume!=null && await FestivalParty(db,peers,now,ct) && Choices(allowed,FestivalEntrance,null,roster).Length==1)
                        return Results.Ok(new { queue=(object?)null, travel=new {runId=resume.Id,dungeon=resume.Dungeon.Label} });
                    return Error("festival_busy","Finish your current dungeon before entering the festival.");
                }
                input = new Input("queue", null, FestivalEntrance);
            }
            Invitation? invitation=null;
            if(input.Action is "serviceQueue" or "serviceRole")
            {
                invitation=Recent(id,input.DungeonId,now);
                if (invitation==null || input.DungeonType!=null || !compatible)
                    return Error("service_unavailable","Talk to the dungeon guide again to refresh this offer.",403);
                input=new Input(input.Action=="serviceQueue"?"queue":"role",input.Role,invitation.Link.DungeonId);
            }
            if (input.Action is not ("queue" or "role"))
                return Error("dungeon_action", "Choose a dungeon queue action.", 400);
            if (waiting is not null || (invitation==null && DungeonFinderRegistry.Assigned.ContainsKey(id))) return Results.Ok(View(id));
            if (invitation==null && !festival && !await IsAtWantedBoardAsync(db, id, ct))
                return Error("wanted_board_at_tavern", "Visit the Wanted Board in the Tavern.");

            var party = await RosterAsync(db, id, ct);
            if (input.Action == "queue" && party.LeaderId != id)
                return Error("party_leader_required", festival ? "Your party leader can enter the festival." : "Your party leader can queue at the Wanted Board.");
            if (!party.IsValid)
                return Error("dungeon_party_invalid", "Every member needs an active class and your party must fit in five seats.");
            var selected = party.Players.Single(member => member.CharacterId == id);
            if (festival && selected.Roles.Any())
                input = input with { Role = GroupFinderLobby.RoleKey(Candidate(selected).PreferredRole) };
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
            if (invitation!=null)
            {
                var source=DungeonFinderRegistry.Assigned[id];
                if(!invitation.Link.Accepts(input.DungeonId,party.Players.Select(p=>p.Level)) ||
                    ids.Any(member=>!Present(member,source.Dungeon.Id)))
                    return Error("finder_gather","Gather the whole party on this map, check levels and finish other activities.");
                if(!await SeasonPublication.Access(principal,db,resolved.Context.Character.UserId,source.Dungeon,now,ct))
                    return Error("finder_closed","The guide is unavailable.",403);
            }
            if (ids.Any(member => (invitation==null && DungeonFinderRegistry.Assigned.ContainsKey(member)) || DungeonFinderRegistry.Ticket(member) is not null))
                return Error("party_already_queued", "A party member is already in the finder or a dungeon.");
            if(festival&&!await FestivalParty(db,ids,now,ct))return Error("festival_closed","The festival is unavailable to this party.",403);
            var unlocked = await UnlockedAsync(db, ids, ct);
            if(!principal.HasClaim("mfa","true")||!TestDungeonEndpoints.HasStaffRole(principal))
                unlocked=unlocked.Where(d=>!d.Private&&SeasonPublication.Allowed(d,DateTimeOffset.UtcNow,false)).ToArray();
            if (input.DungeonId is { } requestedId && PublishedDungeonCatalog.All.Any(d => d.Id == requestedId && d.Private)
                && !unlocked.Any(d => d.Id == requestedId))
            {
                finderLog?.LogInformation("Finder denied {Dungeon} because staff verification or testing permission is missing",
                    requestedId);
                return Error("dungeon_access", "Everyone needs dungeon testing permission and a verified staff login.", 403);
            }
            if (unlocked.Length == 0 || (input.DungeonId is { } requested && !unlocked.Any(entry => entry.Id == requested)))
                return Error("dungeon_locked", "Every party member must complete the selected dungeon's Unlock Quest.");

            if (invitation!=null && !unlocked.Any(d=>d.Id==input.DungeonId && d.Layout.Map.Zone==null))
                return Error("service_closed","This guide can only offer an available dungeon.",403);
            var choices = Choices(unlocked, input.DungeonId,input.DungeonType,party);
            if(choices.Length==0)return Error("dungeon_type","Check the selected dungeon type, party capacity and AI limit.");
            if (!festival) DungeonFinderRegistry.PreferredRoles[id] = preferred;
            var ticket = new DungeonFinderTicket(id, party.PartyId, now, input.DungeonId, choices, [],DungeonType:input.DungeonType);
            ticket = ticket.FollowParty(id, party.PartyId, party.Players.Select(Candidate).ToArray(),
                party.Assistants, choices, null);
            if (invitation!=null)
            {
                var source=DungeonFinderRegistry.Assigned[id];
                DungeonFinderRegistry.Services[id]=new(now,source.Dungeon.Id,invitation.Placement,invitation.Link.DungeonId,ids);
                Invitations.Remove(source.Arrived[id]);
            }
            DungeonFinderRegistry.Tickets.Add(WithConsent(null, ticket, party, now));
            var dungeon = unlocked.FirstOrDefault(d => d.Id == input.DungeonId);
            finderLog?.LogInformation(
                "Finder queued {Dungeon} revision {Revision} rules {Rules} humans {Roles} assistants {Assistants}",
                dungeon?.Id ?? "random", dungeon?.Revision, dungeon?.Layout.Map.PartyPolicy?.Summary(),
                string.Join(",", party.Players.Select(p =>
                    $"{Candidate(p).PreferredRole} of {string.Join("/", p.Roles)}")),
                string.Join(",", party.Assistants.Select(bot => bot.Candidate().PreferredRole)));
            DungeonFinderRegistry.Seen[id] = now;
            await MatchAsync(db, players, now, true, ct);
            await DungeonFinderRegistry.SaveAsync(db, ct);
            return Results.Ok(View(id));
        }
        catch
        {
            DungeonFinderRegistry.ReloadRequired();
            throw;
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
        foreach (var id in DungeonFinderRegistry.Seen.Where(entry => entry.Value < now.AddSeconds(-90))
                     .Select(entry => entry.Key).ToArray())
        {
            DungeonFinderRegistry.Seen.Remove(id);
            Unsupported.Remove(id);
        }
        var partyByOwner = new Dictionary<Guid, PlayerSet>();
        var changed = await RefreshTicketsAsync(db, now, ct, partyByOwner);
        var ready = new List<DungeonFinderTicket>();
        foreach (var ticket in DungeonFinderRegistry.Tickets)
        {
            var blocker = await BlockerAsync(db, ticket, players, now, ct);
            SetBlocker(ticket, blocker);
            if (blocker == null) ready.Add(ticket);
        }
        // Public maps accept exactly the consenting party. Never fill spare seats with strangers.
        foreach(var ticket in ready.ToArray())
        {
            var zone=PublishedDungeonCatalog.All.FirstOrDefault(d=>d.Id==ticket.SelectedDungeonId && d.Layout.Map.Zone!=null);
            if(zone==null)continue;
            ready.Remove(ticket);
            if (zone.Layout.Map.Zone?.Entry != true && !SeasonPublication.IsEntry(zone.Id) || !ticket.Choices.Contains(zone.Id) ||
                ticket.ReadyCheck is not { Complete: true } consent) continue;
            var people=ticket.HumanIds().Distinct().ToArray();
            if(!SeasonPublication.Allowed(zone,now,false)&&!SeasonPublication.Allowed(zone,now,await Testers(db,people,ct)))continue;
            if (people.Length is < 1 or > 5 || people.Any(DungeonFinderRegistry.Assigned.ContainsKey) ||
                !people.ToHashSet().SetEquals(consent.Players.Select(p => p.Id))) continue;
            var roster=await db.Characters.AsNoTracking().Where(c=>people.Contains(c.Id))
                .ToDictionaryAsync(c=>c.Id,c=>new DungeonFinderCharacter(c.Name,c.AvatarAppearanceJson),ct);
            if(roster.Count!=people.Length)continue;
            var hires=partyByOwner[ticket.OwnerId].Assistants.Where(a=>ticket.AssistantIds?.Contains(a.Id)==true).ToArray();
            var room=new DungeonFinderInstance(zone,roster,assistants:hires){Leader=ticket.OwnerId};
            room.PremadeAssistants.UnionWith(hires.Select(a=>a.Id));
            foreach(var candidate in ticket.Members.Where(m=>roster.ContainsKey(m.CharacterId)))room.Humans[candidate.CharacterId]=candidate;
            foreach(var player in people)DungeonFinderRegistry.Assigned.Add(player,room);
            ClearTicket(ticket);
            DungeonFinderRegistry.Tickets.RemoveAll(t=>t.OwnerId==ticket.OwnerId);
            changed=true;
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
                instance.PremadeAssistants.UnionWith(assistants.Select(a => a.Id));
                foreach(var t in match.Tickets)
                    foreach(var human in t.Members.Where(m=>ids.Contains(m.CharacterId)))
                        instance.Humans[human.CharacterId]=human;
                foreach (var item in match.Tickets)
                    foreach (var humanId in item.HumanIds().Distinct()) AssignDungeon(humanId,instance,item);
                foreach (var item in match.Tickets) ClearTicket(item);
                finderLog?.LogInformation("Assigned {Dungeon} run {Run} to {Humans} humans and {AI} AI",
                    dungeon.Id, instance.Id, ids.Length, assistants.Length);
            }
            else
            {
                foreach (var item in match.Tickets) SetBlocker(item, "A party member is unavailable.");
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
                ClearTicket(ticket);
                changed = true;
                continue;
            }
            var ids = party.HumanIds();
            var registration = RegistrationFor(ticket);
            var available = party.IsValid ? await UnlockedAsync(db, ids, ct) : [];
            if (registration != null)
            {
                var revised = FollowGuideRoster(ticket,registration,party.LeaderId,ids);
                if (revised == null || !StillEligible(available,ticket,revised,party))
                {
                    Notify(ticket,"Queue cancelled. Check the guide, party leader, level and dungeon availability.");
                    changed=true;
                    continue;
                }
                if (!ReferenceEquals(revised,registration))
                {
                    DungeonFinderRegistry.Services[ticket.OwnerId]=revised;
                    changed=true;
                }
            }
            var unlocked = party.IsValid ? Choices(available, ticket.SelectedDungeonId,ticket.DungeonType,party) : [];
            if(ticket.SelectedDungeonId is {} selected && PublishedDungeonCatalog.All.Any(d=>d.Id==selected&&d.Private)&&!available.Any(d=>d.Id==selected)){
                Notify(ticket, "Queue cancelled. Check dungeon testing permission and availability.");
                changed = true;
                continue;
            }
            var reason = !party.IsValid ? "Your party needs active classes and up to five seats."
                : registration==null && ids.Any(DungeonFinderRegistry.Assigned.ContainsKey) ? "A party member is in a dungeon."
                : unlocked.Length == 0 ? "Check dungeon unlocks, party capacity and AI limits for everyone." : null;
            if (reason is null && party.Assistants.Length > 0 && party.PartyId is Guid partyId
                && await db.PartyInvites.AsNoTracking().AnyAsync(invite => invite.PartyId == partyId
                    && invite.Status == PartyInviteStatus.Pending && invite.ExpiresAt > now, ct))
                reason = "Waiting for an invited player.";
            var updated = ticket.FollowParty(party.LeaderId, party.PartyId, party.Players.Select(Candidate).ToArray(),
                party.Assistants, unlocked, reason);
            updated = WithConsent(ticket, updated, party, now);
            if (!ReferenceEquals(ticket, updated))
            {
                Starts.Remove(ticket.OwnerId);
                Offers.Remove(ticket.OwnerId);
            }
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

    private static string[] Choices(IEnumerable<PublishedDungeon> unlocked, string? selected,string? type, PlayerSet party) =>
        unlocked.Where(d=> (d.Layout.Map.Zone==null || (selected==d.Id && (d.Layout.Map.Zone.Entry||SeasonPublication.IsEntry(d.Id)))) && (selected!=null||!d.Private) && (type==null||type==TypeOf(d)) && party.PartySize <= (d.Layout.Map.PartyPolicy?.Maximum ?? 5)
                && party.Assistants.Length <= (d.Layout.Map.PartyPolicy?.MaxAssistants ?? 4)).Select(entry => entry.Id).Where(id => selected is null || id == selected)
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

    internal static async Task<PublishedDungeon[]> UnlockedAsync(IrlmmoDbContext db, Guid[] ids, CancellationToken ct)
    {
        var keys = PublishedDungeonCatalog.All.Select(entry => entry.UnlockQuestId).Distinct().ToArray();
        var claims = await db.CharacterObjectives.AsNoTracking().Where(row => ids.Contains(row.CharacterId)
                && keys.Contains(row.ObjectiveDefinitionKey) && row.Status == "claimed")
            .Select(row => new { row.CharacterId, row.ObjectiveDefinitionKey }).ToListAsync(ct);
        var all=PublishedDungeonCatalog.All;
        var testing=(all.Any(d=>d.Private)||SeasonPublication.NeedsStaff)&&await Testers(db,ids,ct);
        return all.Where(d=>SeasonPublication.Allowed(d,DateTimeOffset.UtcNow,testing)&&d.Allows(testing,ids.All(id=>claims.Any(row=>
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


    internal static object View(Guid id)
    {
        var ticket = DungeonFinderRegistry.Ticket(id);
        var assigned = DungeonFinderRegistry.Assigned.GetValueOrDefault(id);
        Dictionary<string, object?>? queue = null;
        if (ticket != null)
        {
            var offer = OfferView(ticket, id);
            bool canStart = ticket.OwnerId == id && Starts.ContainsKey(id) && ticket.ReadyCheck?.Complete != false
                && !Blockers.ContainsKey(id) && ticket.WaitingReason == null;
            queue = new()
            {
                ["queuedAt"] = ticket.QueuedAt, ["partySize"] = ticket.Members.Count,
                ["waitingReason"] = ticket.WaitingReason ?? Blockers.GetValueOrDefault(ticket.OwnerId),
                ["dungeonType"] = ticket.DungeonType,
                ["maximum"] = (ticket.SelectedDungeonId is { } chosen ? new[] { chosen } : ticket.Choices).Select(key => PublishedDungeonCatalog.All
                    .FirstOrDefault(d => d.Id == key)?.Layout.Map.PartyPolicy?.Maximum ?? 5).DefaultIfEmpty(5).Max(),
                ["canStart"] = canStart, ["startSummary"] = canStart ? Starts[id] : null,
                ["offer"] = offer,
                ["dungeon"] = PublishedDungeonCatalog.All.FirstOrDefault(entry => entry.Id == ticket.SelectedDungeonId)?.Label
            };
            if (offer == null && ReadyView(ticket, id) is { } check) queue["readyCheck"] = check;
        }
        else if ((assigned == null || assigned.Dungeon.Layout.Map.Zone != null) && Notices.Remove(id, out var notice))
        {
            queue = new()
            {
                ["waitingReason"] = notice.Reason, ["expired"] = true, ["canStart"] = false,
                ["queuedAt"] = notice.QueuedAt, ["partySize"] = notice.PartySize, ["maximum"] = DungeonFinderMatcher.PartySize
            };
        }
        return new
        {
            queue,
            travel = assigned == null || assigned.Arrived.ContainsKey(id) ? null :
                new { runId = assigned.Id, dungeon = assigned.Dungeon.Label }
        };
    }

    private static IResult Error(string error, string message, int status = 409) =>
        Results.Json(new { error, message }, statusCode: status);
}

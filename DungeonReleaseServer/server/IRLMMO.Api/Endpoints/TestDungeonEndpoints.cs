
using System.Security.Claims;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Party;
using IRLMMO.Core.Security;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static class TestDungeonEndpoints
{
    private static SemaphoreSlim Gate => DungeonFinderRegistry.Gate;
    private static readonly Dictionary<Guid, DungeonFinderInstance> Runs = [];

    internal static IEnumerable<DungeonFinderInstance> PrivateRuns => Runs.Values;
    internal static void Forget(string id)
    {
        foreach(var key in Runs.Where(p=>p.Value.Dungeon.Id==id).Select(p=>p.Key).ToArray())Runs.Remove(key);
    }

    internal static void MapTestDungeon(this IEndpointRouteBuilder endpoints)
    {
        DungeonReleases.Map(endpoints);
        var group = endpoints.MapGroup("/api/game/staff/test-dungeon").RequireAuthorization(policy => policy
            .RequireAuthenticatedUser().RequireClaim("mfa", "true")
            .RequireAssertion(context => HasStaffRole(context.User)));
        group.MapPost("", ActAsync);
    }

    internal static bool HasStaffRole(ClaimsPrincipal principal) =>
        principal.FindAll(ClaimTypes.Role).Any(claim => AccountRoleNames.IsStaffRole(claim.Value));

    public sealed record Request(string Action, string LayoutSha256, int Dx = 0, int Dy = 0, string? TargetId = null,
        Guid? RunId = null, double DirectionX = 0, double DirectionY = 0, int ElapsedMs = 0, long Sequence = 0,
        Guid? ClientActionId = null, Guid? InteractionSessionId = null, int? HarvestIndex = null,
        ProfessionInteractionEvidence? InteractionEvidence = null, bool DownloadTestDungeon = false);

    internal static async Task<IResult> ActAsync(Request request, HttpContext http, ClaimsPrincipal principal,
        AuthenticatedCharacterContextResolver resolver, IrlmmoDbContext db, EncounterService encounters,
        CombatSessionService combat, TimeProvider clock, ILoggerFactory loggerFactory, CancellationToken ct)
    {
        var resolved = await resolver.ResolveSelectedAsync(principal, ct);
        if (!resolved.Success) return Results.Json(new { error = resolved.ErrorCode, resolved.Message }, statusCode: resolved.StatusCode);
        var character = resolved.Context!.Character;
        var publicRun = http.Request.Path.StartsWithSegments("/api/game/dungeon-finder");
        await Gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (!publicRun && request.Action == "enter" && !request.DownloadTestDungeon)
                return Error("Update your client to download the current Test Dungeon.");
            await DungeonFinderRegistry.LoadAsync(db, ct);
            var instance = publicRun ? DungeonFinderRegistry.Assigned.GetValueOrDefault(character.Id)
                : Runs.GetValueOrDefault(character.Id);
            if(request.Action=="leave" && (instance==null||request.RunId!=instance.Id))return Results.Ok(new {left=true});
            if (publicRun && (instance is null || request.RunId != instance.Id))
                return Error("The finder has no current dungeon for this character.");
            if (instance is null)
            {
                if (request.Action == "leave") return Results.Ok(new { left = true });
                if (request.Action != "enter") return Error("The test run expired. Leave and enter again.");
                // Keep staff progress and claims separate from public matchmaking.
                instance = new DungeonFinderInstance(PublishedDungeonCatalog.TestDungeon,
                    new Dictionary<Guid, DungeonFinderCharacter> { [character.Id] = new(character.Name, "{}") })
                    { Leader = character.Id };
            }
            var access=DungeonReleases.Access.None;
            if(request.Action!="leave" && (!publicRun||instance.Dungeon.Private||request.Action=="release")){
                if(!principal.HasClaim("mfa","true")||!HasStaffRole(principal)||
                   (access=await DungeonReleases.For(db,character.UserId,ct))==DungeonReleases.Access.None)
                    return Error("Dungeon testing requires a verified staff session with Dungeon testing permission.");
            }
            var layout = instance.Dungeon.Layout;
            if (request.Action != "enter" && (request.RunId != instance.Id ||
                !string.Equals(request.LayoutSha256, DungeonPresentation.Fingerprint(instance.Dungeon.Package, layout.Sha256), StringComparison.OrdinalIgnoreCase)))
                return Error("This dungeon session has changed. Leave and enter again.");

            TestDungeonRun? run;
            if (request.Action == "enter")
            {
                if (await encounters.GetActiveAsync(character.Id, ct) is not null &&
                    !instance.Arrived.ContainsKey(character.Id))
                    return Error("Finish your active combat before entering.");
                run = instance.Enter(character.Id);
                if (run == null) return Error("Waiting for a safe entrance. Try again after combat.");
                if (!publicRun) Runs[character.Id] = instance;
            }
            else if (!instance.Arrived.TryGetValue(character.Id, out run))
                return Error("Enter your assigned dungeon first.");

            run.Viewer=character.Id;
            if(request.Action=="release"){
                if(run.Completed||run.CombatEncounterId!=null)return Error("Finish combat or start a new run first.");
                var error=await DungeonReleases.Change(db,instance.Dungeon,character.UserId,request.TargetId,loggerFactory,ct);
                if(error!=null)return Error(error);
            }
            run.ReleaseInfo=instance.Dungeon.Private?new {instance.Dungeon.Stage,instance.Dungeon.Revision,
                canManage=access==DungeonReleases.Access.Manage}:null;
            if(instance!=null&&layout.Missions.Count>0&&(request.Action=="enter"||
                request.Action=="state"&&now>=run.RefreshWorldTasksAt))
                await DungeonQuestCredit.Apply(db,instance,run,now,ct,entering:true);
            if(layout.Explore)
            {
                if(layout.HarvestNodes.Length>0 && (request.Action=="enter" || now>=run.RefreshRadarAt))
                    await run.RefreshHarvestRadar(db,now,ct);
                var paths=layout.Markers.Values.Select(o=>o.Passage).OfType<TestDungeonLayout.Passage>().ToArray();
                if(paths.Any(p=>!string.IsNullOrEmpty(p.Key)))
                    run.Keys=(await db.InventoryItems.AsNoTracking().Where(i=>i.CharacterId==character.Id&&i.Quantity>0&&i.ContainerType=="inventory")
                        .Select(i=>i.ItemDefinitionId).ToListAsync(ct)).ToHashSet();
                if(paths.Any(p=>!string.IsNullOrEmpty(p.Quest)))
                    run.Quests=(await db.CharacterObjectives.AsNoTracking().Where(i=>i.CharacterId==character.Id&&i.Status=="claimed")
                        .Select(i=>i.ObjectiveDefinitionKey).ToListAsync(ct)).ToHashSet();
                run.UpdateExploration(now,instance is null?[run]:instance.Arrived.Values);
            }
            if(instance!=null&&instance.Claims.Offers.Count>0){
                await new DungeonDelivery(db,http.RequestServices,instance,now).Advance(character.Id,request.Action,request.TargetId,ct);
            }
            var active = await TestDungeonCombatBridge.RefreshAsync(db, run, ct);
            await DungeonQuestCredit.Flush(db,instance,run,now,ct);
            Guid[]? activeHires = null;
            if (publicRun && instance != null && request.Action is ("enter" or "state"))
            {
                if(instance.Dungeon.Layout.Map.PartyPolicy!=null)activeHires=[];
                var ids = instance.Assistants.Where(x => x.Name.StartsWith("[ai] ", StringComparison.Ordinal))
                    .Select(x => x.Id).ToArray();
                if (ids.Length > 0)
                    activeHires = await db.PartyAssistants.AsNoTracking().Where(x => ids.Contains(x.Id))
                        .Select(x => x.Id).ToArrayAsync(ct);
            }
            if (request.Action == "leave")
            {
                if (active is not null) return Error("Finish or retreat from combat before leaving.");
                if(instance is {Arrived.Count:1} && instance.Claims.Offers.Count>0){
                    // Nobody remains to poll. Retain actual answers and pass all outstanding choices.
                    while(instance.Claims.Offers.Count>0)
                        await new DungeonDelivery(db,http.RequestServices,instance,instance.Claims.Offers[0].ReadyAt)
                            .Advance(character.Id,"leave",null,ct);
                }
                if (!publicRun) Runs.Remove(character.Id);
                else
                {
                    instance.Depart(character.Id);
                    DungeonFinderRegistry.Assigned.Remove(character.Id);
                    await DungeonFinderRegistry.SaveAsync(db, ct);
                }
                return Results.Ok(new { left = true });
            }
            if (active is not null && instance is not null && !await db.CombatParticipants.AsNoTracking()
                    .AnyAsync(row => row.CombatSessionId == active.CombatSessionId && row.CharacterId == character.Id, ct))
            {
                return Snapshot(layout, run, null, instance, character.Id, request.Action == "enter", true, activeHires);
            }
            if (active is not null || run.Completed || request.Action is "enter" or "state" or "release" or "roll" or "pass")
                return Snapshot(layout, run, active, instance, character.Id, request.Action == "enter", false, activeHires);

            if (await encounters.GetActiveAsync(character.Id, ct) is not null)
                return Error("Finish your active combat before continuing.");
            var life = await db.CharacterWorldStates.AsNoTracking().Where(row => row.CharacterId == character.Id)
                .Select(row => row.LifeState).FirstOrDefaultAsync(ct);
            if (life is not null && life != CharacterLifeState.Alive)
                return Error("Return to the world and revive before continuing.");

            TestDungeonLayout.Placement? target = null;
            switch (request.Action)
            {
                // Only server-budgeted movement is accepted for authored dungeons.
                case "move":
                    int finished=instance?.Claims.Done.Count??0;
                    if (run.Move(request.DirectionX, request.DirectionY, request.ElapsedMs, request.Sequence, now))
                        target = run.AggroTarget();
                    if(instance!=null&&finished!=instance.Claims.Done.Count&&run.Events.Count==0)await DungeonFinderRegistry.SaveAsync(db,ct);
                    break;
                case "beginHarvest":
                case "finishHarvest":
                {
                    if(instance==null || request.TargetId is not {} nodeId ||
                       !layout.Markers.TryGetValue(nodeId,out var node) || node.Kind!=10)
                        return Error("Select an available dungeon harvest node.");
                    var result=await DungeonGathering.Act(request,resolved.Context!,db,http.RequestServices,instance,run,node,now,ct);
                    if(result.Error!=null)return Error(result.Error);
                    return Snapshot(layout,run,null,instance,character.Id,gather:result.Data);
                }
                case "use":
                    if(instance!=null && request.TargetId is {} id && layout.Markers.TryGetValue(id,out var objectAt)&&objectAt.Kind>=9){
                        var problem=await new DungeonDelivery(db,http.RequestServices,instance,now).Open(run,objectAt,ct);
                        if(problem!=null)return Error(problem);
                        return Snapshot(layout,run,null,instance,character.Id);
                    }
                    if(!run.Use(request.TargetId))return Error("Move closer or check the passage requirements.");
                    target=run.AggroTarget();
                    break;
                case "checkpoint":
                    if(!run.Recall())return Error("No safe checkpoint is available.");
                    break;
                case "engage":
                    target = layout.Map.Objects.FirstOrDefault(obj => obj.Id == request.TargetId && obj.IsHostileEnemy &&
                        obj.Interactable && !run.Defeated.Contains(obj.Id) &&
                        run.CanReach(obj, Math.Max(layout.Map.MetersPerTile, obj.AggroMeters)));
                    if (target is null) return Error("Move into range with a clear path to engage.");
                    break;
                case "talk":
                case "quest":
                case "acceptQuest":
                case "turnInQuest":
                    var npc = layout.Map.Objects.FirstOrDefault(obj => obj.Id == request.TargetId && obj.Kind == 1 &&
                        (request.Action == "talk" || obj.ContentId == layout.Quest.OfferNpcId) && obj.Interactable &&
                        run.CanReach(obj, layout.Map.MetersPerTile * 1.5));
                    if (npc is null) return Error("Move closer to the NPC with a clear path.");
                    if (request.Action == "acceptQuest" || (request.Action == "quest" && !run.QuestAccepted))
                        run.AcceptQuest();
                    else if ((request.Action is "turnInQuest" or "quest") && !run.TryTurnInQuest())
                        return Error("The quest objective is still in progress.");
                    break;
                default:
                    return Results.BadRequest(new { error = "unknown_test_dungeon_action", message = "Unknown dungeon action." });
            }

            await DungeonQuestCredit.Flush(db,instance,run,now,ct);
            if (target is not null)
            {
                var combatParty = publicRun ? instance : null;
                var start = await TestDungeonCombatBridge.StartAsync(db, encounters, combat, layout, run,
                    character.Id, character.CurrentClassId, target, now, ct,
                    combatParty?.Arrived.Where(member => member.Key != character.Id && !member.Value.Completed)
                        .Select(member => member.Key).ToArray(),
                    combatParty?.Arrived.Where(member => member.Value.HasActiveLocalQuest).Select(member => member.Key).ToArray(),
                    combatParty?.PresentAssistants(), publicRun);
                if (start.Error is not null) return Error(start.Error);
                active = start.Active;
            }
            return Snapshot(layout, run, active, instance, character.Id);
        }
        catch (DbUpdateException exception)
        {
            if (!publicRun) Runs.Remove(character.Id);
            loggerFactory.CreateLogger("IRLMMO.TestDungeon").LogError(exception,
                "Could not persist Test Dungeon encounter for {CharacterId}", character.Id);
            return Error("The dungeon change could not be saved. Refresh the run and check the API log.");
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IResult Snapshot(TestDungeonLayout layout, TestDungeonRun run, TestDungeonFight? combat,
        DungeonFinderInstance? instance, Guid characterId, bool includePackage = false, bool encounterInProgress = false,
        Guid[]? activeHires = null, object? gather = null) => Results.Ok(new
    {
        release=run.ReleaseInfo, runId = run.Id, layoutSha256 = DungeonPresentation.Fingerprint(instance?.Dungeon.Package, layout.Sha256), package = includePackage ? DungeonPresentation.For(instance?.Dungeon.Package) : null,
        members = instance?.Arrived.Where(member => member.Key != characterId && !member.Value.Completed)
            .Select(member => new { characterId = member.Key, name = instance.Roster[member.Key].Name, appearance = instance.Roster[member.Key].Appearance,
                positionXCm = (int)Math.Round(member.Value.XCm), positionYCm = (int)Math.Round(member.Value.YCm),
                facingDegrees = member.Value.FacingDegrees }),
        activeHires,
        assistants = includePackage || (activeHires!=null && instance?.Dungeon.Layout.Map.PartyPolicy!=null) ? instance?.Assistants.Select(assistant => new
        {
            characterId = assistant.Id, displayName = assistant.Name, currentClassId = assistant.ClassId, assistant.Level,
            memberKind = PartyAssistantPolicy.MemberKind, assistantRoleKey = assistant.Role, connectionState = "online",
            assistantSummonerCharacterId = assistant.SummonerCharacterId, assistantFormationIndex = assistant.RoleOrdinal,
            effectiveAppearance = assistant.Name.StartsWith("[ai] ", StringComparison.Ordinal)
                ? MercenaryRules.Current.Roster.First(x => x.Definition.ClassId == assistant.ClassId).Appearance()
                : PartyAssistantAppearancePolicy.CreateBaseAppearance(assistant.Id)
        }) : null,
        encounterInProgress, gather,
        position = run.Position, positionXCm = (int)Math.Round(run.XCm),
        positionYCm = (int)Math.Round(run.YCm), facingDegrees = run.FacingDegrees, movementSequence = run.MoveSequence,
        exploration=run.ExplorationState(), open = run.PublicOpen(), defeated = run.Defeated.ToArray(),
        quest = new
        {
            layout.Quest.Id, layout.Quest.Name, layout.Quest.Description, layout.Quest.OfferNpcId,
            required = layout.Required, progress = run.QuestProgress, steps=run.QuestRows()
        },
        dungeonQuests=run.WorldTasks.Values,
        completed = run.Completed, questAccepted = run.QuestAccepted, questTurnedIn = run.QuestTurnedIn, combat
    });

    private static IResult Error(string message) => Results.Conflict(new { error = "test_dungeon_unavailable", message });
}


using System.Security.Claims;
using IRLMMO.Infrastructure.Chat;
using System.Runtime.CompilerServices;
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

    private sealed class ChatPresence{
        internal Guid User,Session;
        internal long LastSeen;
    }
    private sealed class RoomKey{ internal readonly Guid Value=Guid.NewGuid(); }
    private static readonly ConditionalWeakTable<TestDungeonRun,ChatPresence> Speakers=new();
    private static readonly ConditionalWeakTable<object,RoomKey> ChatRooms=new();

    // Resolve the active room under the same gate as arrival, crossing, splitting and departure.
    // Never expose a party's private finder ID as a shared adventure-zone channel.
    private static async Task<Dictionary<Guid,DungeonChatSeat>> ChatSeats(Guid[] subscribers,CancellationToken ct){
        var seats=new Dictionary<Guid,DungeonChatSeat>();
        await Gate.WaitAsync(ct);
        try{
            long now=Environment.TickCount64;
            foreach(var id in subscribers){
                long latest=long.MinValue;
                void Include(DungeonFinderInstance? instance){
                    if(instance==null||!instance.Arrived.TryGetValue(id,out var run)||
                        !Speakers.TryGetValue(run,out var speaker)||speaker.LastSeen<=latest)return;
                    object? arena=ArenaService.Active?.ChatRoom(id);
                    if(arena==null&&now-speaker.LastSeen>30000)return;
                    object room=arena??(object?)run.RoomEnemies??instance;
                    latest=speaker.LastSeen;
                    seats[id]=new(speaker.User,speaker.Session,ChatRooms.GetValue(room,_=>new RoomKey()).Value);
                }
                Include(DungeonFinderRegistry.Assigned.GetValueOrDefault(id));
                Include(Runs.GetValueOrDefault(id));
            }
        }finally{Gate.Release();}
        return seats;
    }
    internal static void MapTestDungeon(this IEndpointRouteBuilder endpoints)
    {
        DungeonChatScope.Snapshot=ChatSeats;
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
        ProfessionInteractionEvidence? InteractionEvidence = null, bool DownloadTestDungeon = false, int MapLinks = 0, string? MapToken = null, string? MarketChoice = null, bool ReviewClear = false, string? ObjectiveKey = null, bool MarketCurrencies = false);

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
            if (publicRun && instance != null && request.RunId is Guid previous && previous != instance.Id &&
                (instance.Claims.ReturnRoutes.GetValueOrDefault(character.Id)?.RunId == previous ||
                 instance.Claims.ArrivedFrom == previous))
                return Results.Ok(new { travel = new { runId = instance.Id } });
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
            if(publicRun && ArenaService.Active?.Busy(character.Id)==true &&
                request.Action is not ("enter" or "state" or "leave"))
                return Error("Leave the Snowgrounds before resuming village actions.");
            var layout = instance.Dungeon.Layout;
            if(request.Action is not ("leave" or "release") &&
                !await SeasonPublication.Access(principal,db,character.UserId,instance.Dungeon,now,ct))
                return Error("This event map is closed. Leave to return to the world.");
            if(publicRun && instance.Linked && request.Action!="leave")
            {
                if(request.MapLinks!=1)return Error("Update your client to visit linked maps.");
                if(request.Action!="enter" && request.MapToken!=instance.MapToken)
                    return Results.Ok(new {runId=instance.Id,mapChanged=true});
            }
            if ((request.Action != "enter" && !(publicRun && instance.Linked && request.Action=="leave")) && (request.RunId != instance.Id ||
                !string.Equals(request.LayoutSha256, DungeonPresentation.Fingerprint(instance.Dungeon.Package, layout.Sha256), StringComparison.OrdinalIgnoreCase)))
                return Error("This dungeon session has changed. Leave and enter again.");

            TestDungeonRun? run;
            if (request.Action == "enter")
            {
                if (await encounters.GetActiveAsync(character.Id, ct) is not null &&
                    !instance.Arrived.ContainsKey(character.Id))
                    return Error("Finish your active combat before entering.");
                run = instance.Enter(character.Id);
                if (run == null)
                {
                    if (publicRun) loggerFactory.CreateLogger("DungeonFinder").LogInformation(
                        "Finder enter blocked for run {Run}. No safe arrival position available", instance.Id);
                    return Error("Waiting for a safe entrance. Try again after combat.");
                }
                if (!publicRun) Runs[character.Id] = instance;
                else loggerFactory.CreateLogger("DungeonFinder").LogInformation(
                    "Finder enter run {Run} arrived {Arrived}/{Humans}", instance.Id, instance.Arrived.Count, instance.Roster.Count);
            }
            else if (!instance.Arrived.TryGetValue(character.Id, out run))
                return Error("Enter your assigned dungeon first.");

            run.Viewer=character.Id;
            run.StoryNotice=null;
            async Task PayIfReady(){
                if((layout.Map.FrostlightTokens>0||!string.IsNullOrEmpty(layout.Map.FirstClearItem))&&
                    !instance!.Claims.ClearReceipts.ContainsKey(character.Id)&&run.ClearReady)
                    await new DungeonDelivery(db,http.RequestServices,instance,now).ClearRewards(run,ct);
            }
            async Task DiscoverAsync(){
                await PayIfReady();
                await run.DiscoverStoriesAsync(db,!publicRun||instance.Dungeon.Private,ct);
            }
            run.ShowFrostlight=SeasonPublication.FrostlightLocation(layout.Map.Id)&&request.Action is not ("leave" or "release")&&
                (!SeasonPublication.Allowed(instance.Dungeon,now,false)||await SeasonPublication.Visible(principal,db,character.UserId,now,ct));

            var adventureGiver=publicRun && run.ShowFrostlight ? TestDungeonRun.GiverForMap(layout.Map.Id) : null;
            if(request.Action is "enter" or "state" or "talk")
                await run.RefreshOffersAsync(db,http.RequestServices,character.Id,adventureGiver,now,request.Action=="enter",ct);

            if(request.Action!="leave"){
                var speaker=Speakers.GetValue(run,_=>new ChatPresence());
                speaker.User=character.UserId;
                speaker.Session=resolved.Context!.SessionId;
                speaker.LastSeen=Environment.TickCount64;
            }
            if(publicRun && request.Action!="leave")
                await AdventureTravel.RefreshLook(http.RequestServices,run,character.Id,now,request.Action=="enter",ct);
            if (layout.HandIn != null && (layout.Map.Id!="frostlight_bellrunner"||run.ShowFrostlight) && (request.Action == "enter" ||
                request.Action == "state" && now >= run.NextReset))
            {
                var dailyError = await run.VisitGiver(http.RequestServices, character.Id, "view", now, ct);
                if (dailyError != null) return Error(dailyError);
            }
            if(publicRun && layout.Map.Zone!=null && request.Action!="leave")
            {
                if(request.Action=="enter"&&run.ShowFrostlight&&FestivalJournal.Open(now)?.Entry==layout.Map.Id)
                    await FestivalJournal.Record(db,character.Id,"visit",IRLMMO.Authoring.VancouverClock.Day(now),now,ct);
                await AdventureTravel.Presence(db,instance,character.Id,now,ct);
                await run.ProjectEnemies(db,AdventureTravel.Enemies(instance.Id),now,request.Action=="enter",ct);
                await run.RoomEnemies!.EventsAsync(layout,character.Id,now,db,http.RequestServices,ct);
                if(layout.Map.WorldEvents!=null)EnemyPatrol.PruneEvents(run.RoomEnemies,run.RoomEnemies.EventActors());
            }
            if(request.Action is "npcKeep" or "npcClose"){
                var actor=layout.AmbientNpcs.FirstOrDefault(o=>o.Kind==1&&o.Id==request.TargetId);
                if(actor==null)return Error("This NPC has left.");
                var stamp=Environment.TickCount64;
                var watch=NpcPatrolClock.For((object?)run.RoomEnemies??instance,actor.Id,stamp);
                if(request.Action=="npcClose")watch.Close(character.Id,stamp);
                else if(!run.InInteractionRange(At(actor,watch.Read(stamp)))||!watch.Talk(character.Id,stamp,true))
                    return Error("The conversation has ended.");
                return Results.Ok(new{ok=true});
            }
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
                if(layout.HasTimedChests && request.Action != "leave")
                    await run.LoadChestTimersAsync(db,now,request.Action=="enter",ct);
                if(layout.HasPersonalHarvests && request.Action!="leave")
                    await run.LoadHarvestTimersAsync(db,now,request.Action=="enter",ct);
                run.UpdateExploration(now,instance is null?[run]:instance.Arrived.Values);
            }
            if(instance!=null&&instance.Claims.Offers.Count>0){
                await new DungeonDelivery(db,http.RequestServices,instance,now).Advance(character.Id,request.Action,request.TargetId,ct);
            }
            var active = await TestDungeonCombatBridge.RefreshAsync(db, run, ct, now);
            await DungeonQuestCredit.Flush(db,instance,run,now,ct);
            // Resolve victory before any early return, including a direct leave.
            if(active==null)await PayIfReady();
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
                if(request.ReviewClear&&run.ClearNotice is {Length:>0} notice)
                    return Results.Ok(new {reviewClear=true,clearNotice=notice});
                if(instance is {Arrived.Count:1} && instance.Claims.Offers.Count>0){
                    // Nobody remains to poll. Retain actual answers and pass all outstanding choices.
                    while(instance.Claims.Offers.Count>0)
                        await new DungeonDelivery(db,http.RequestServices,instance,instance.Claims.Offers[0].ReadyAt)
                            .Advance(character.Id,"leave",null,ct);
                }
                if (!publicRun) Runs.Remove(character.Id);
                else
                {
                    var next = await DungeonFinderEndpoints.ReturnFromServiceAsync(db, instance, character.Id, principal, character.UserId, now, ct);
                    await DungeonFinderRegistry.SaveAsync(db, ct);
                    if (next != null) return Results.Ok(new {left = true, travel = new {runId = next.Id}});
                }
                return Results.Ok(new { left = true });
            }
            // Project the village's existing daily into the normal tracked-quest list on linked maps.
            // Never grant, turn in, or charge inventory through a remote NPC.
            async Task RefreshLinked()
            {
                if (!publicRun || instance==null || layout.HandIn!=null || !run.ShowFrostlight||!SeasonPublication.FrostlightLocation("frostlight_bellrunner")) return;
                // Visits is an in-memory cache. A restored forest run can predate this process.
                var village = PublishedDungeonCatalog.All.FirstOrDefault(d => d.Id=="frostlight_bellrunner" &&
                    d.Stage==instance.Dungeon.Stage);
                if (village!=null)
                    await run.RefreshLinkedObjective(http.RequestServices,character.Id,village.Layout,request.Action,now,ct);
            }
            if (request.Action is "enter" or "state") await RefreshLinked();
            if (active is not null && instance is not null && !await db.CombatParticipants.AsNoTracking()
                    .AnyAsync(row => row.CombatSessionId == active.CombatSessionId && row.CharacterId == character.Id, ct))
            {
                return Snapshot(layout, run, null, instance, character.Id, request.Action == "enter", true, activeHires);
            }
            object roomKey=(object?)run.RoomEnemies??instance!;
            EnemyPatrol Patrol(TestDungeonLayout.Placement actor,long time)=>
                EnemyPatrol.For(roomKey,layout,actor,time,run,instance!.Arrived.Values);
            IEnumerable<TestDungeonLayout.Placement> AllHostiles()=>run.RoomEnemies==null||layout.Map.WorldEvents==null
                ?layout.Map.Objects:layout.Map.Objects.Concat(run.RoomEnemies.EventActors());
            TestDungeonLayout.Placement? Detect(){
                if(run.Completed||active!=null)return null;
                var time=Environment.TickCount64;
                TestDungeonLayout.Placement? contact=null;
                foreach(var actor in AllHostiles()){
                    if(!actor.IsHostileEnemy||actor.PatrolLeader!=null||run.EnemyGone(actor.Id))continue;
                    // Keep distant idle placements cheap. Previously started approaches
                    // keep their own coordinates, including during return and assist.
                    var patrol=EnemyPatrol.Existing(roomKey,actor);
                    if(patrol==null&&actor.WalkPath==null&&!EnemyPatrol.Reinforcement(layout,actor)
                        &&(actor.AggroMeters<=0||!run.CanReach(actor,actor.AggroMeters)))continue;
                    patrol??=Patrol(actor,time);
                    var hit=patrol.Tick(run,character.Id,time,true,party:instance!.Arrived.Values);
                    if(hit==null&&patrol.Settled(time)&&!EnemyPatrol.Reinforcement(layout,actor))
                        EnemyPatrol.ResetSpawn(roomKey,actor.Id);
                    contact??=hit;
                }
                return contact;
            }
            var walkingTarget=request.Action=="state"&&ArenaService.Active?.Busy(character.Id)!=true?Detect():null;
            if (active is not null || run.Completed || (request.Action=="state"&&walkingTarget==null) || request.Action is "enter" or "release" or "roll" or "pass")
            {
                if(request.Action is "enter" or "state")await DiscoverAsync();
                var response = Snapshot(layout, run, active, instance, character.Id, request.Action == "enter", false, activeHires);
                return publicRun && request.Action == "state" && !http.Request.QueryString.HasValue
                    ? GameResponseCompression.DungeonState(response)
                    : response;
            }

            if (await encounters.GetActiveAsync(character.Id, ct) is not null)
                return Error("Finish your active combat before continuing.");
            var life = await db.CharacterWorldStates.AsNoTracking().Where(row => row.CharacterId == character.Id)
                .Select(row => row.LifeState).FirstOrDefaultAsync(ct);
            if (life is not null && life != CharacterLifeState.Alive)
                return Error("Return to the world and revive before continuing.");

            async Task<string?> CrossLink(TestDungeonLayout.Placement link)
            {
                if(!publicRun || instance==null)return "Use the finder to test linked maps.";
                var targetMap=PublishedDungeonCatalog.All.FirstOrDefault(m=>m.Id==link.Passage!.ToMap);
                if(targetMap==null||!await SeasonPublication.Access(principal,db,character.UserId,targetMap,now,ct))
                    return "This destination is unavailable.";
                return await AdventureTravel.Cross(db,instance,run,character.Id,link,now,ct);
            }

            object? market = null, projectBook=null, finderService=null, selectedQuest=null;
            TestDungeonLayout.Placement? target = null;
            switch (request.Action)
            {
                case "projectSeen":
                case "project":
                    if(!publicRun||!run.ShowFrostlight||!SeasonPublication.TreeLocation(layout.Map.Id)||layout.Map.ProjectSite is not {} projectMarker||
                        !ProjectService.Active(projectMarker,now))return Error("The project is closed.");
                    if(request.Action=="projectSeen"){
                        await ProjectService.Seen(db,character.Id,request.TargetId,now,ct);break;
                    }
                    if(!projectMarker.Near(run.Position.X,run.Position.Y))return Error("Move closer to the tree.");
                    try{
                        projectBook=await ProjectService.Visit(db,http.RequestServices,character,resolved.Context!.SessionId,request.TargetId,request.ClientActionId,now,ct);
                    }catch(InvalidDataException issue){return Error(issue.Message);}
                    break;
                case "state":
                    target=walkingTarget;
                    break;
                // Only server-budgeted movement is accepted for authored dungeons.
                case "move":
                    int finished=instance?.Claims.Done.Count??0;
                    if (run.Move(request.DirectionX, request.DirectionY, request.ElapsedMs, request.Sequence, now, out var enteredLink))
                    {
                        target=Detect();
                        if(target==null && enteredLink!=null && publicRun && instance is { Linked:true })
                        {
                            var denied=await CrossLink(enteredLink);
                            if(denied==null)return Results.Ok(new {runId=instance.Id,mapChanged=true});
                            // A denied crossing must not turn normal movement into a reconnect error.
                            run.Notice(denied);
                        }
                    }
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
                    if(request.Action=="finishHarvest") await RefreshLinked();
                    return Snapshot(layout,run,null,instance,character.Id,gather:result.Data);
                }
                case "use":
                    if(request.TargetId is {} marker && layout.Markers.TryGetValue(marker,out var portal) &&
                       portal.Kind==7 && portal.Passage?.ToMap!=null)
                    {
                        if(!publicRun || instance==null)return Error("Use the finder to test linked maps.");
                        var issue=await CrossLink(portal);
                        if(issue!=null)return Error(issue);
                        return Results.Ok(new {runId=instance.Id,mapChanged=true});
                    }
                    if(instance!=null && request.TargetId is {} id && layout.Markers.TryGetValue(id,out var objectAt)&&objectAt.Kind>=9){
                        var problem=await new DungeonDelivery(db,http.RequestServices,instance,now).Open(run,objectAt,ct);
                        if(problem!=null)return Error(problem);
                        await PayIfReady();
                        await RefreshLinked();
                        return Snapshot(layout,run,null,instance,character.Id);
                    }
                    if(!run.Use(request.TargetId))return Error("Move closer or check the passage requirements.");
                    target=Detect();
                    break;
                case "checkpoint":
                    if(!run.Recall())return Error("No safe checkpoint is available.");
                    break;
                case "assist":
                case "engage":
                    target = AllHostiles().FirstOrDefault(obj => obj.Id == request.TargetId && obj.IsHostileEnemy &&
                        obj.Interactable && !run.EnemyGone(obj.Id) &&
                        Patrol(obj,Environment.TickCount64).Near(run,obj,
                            Math.Max(layout.Map.MetersPerTile * (layout.Map.Zone==null ? 1 : 2),obj.AggroMeters),Environment.TickCount64));
                    if (target is null) return Error("Move into range with a clear path to engage.");
                    if(request.Action=="assist"){
                        if(!publicRun || instance==null || layout.Map.Zone==null ||
                            run.RoomEnemies?.At(target.Id) is not { } tag)
                            return Error("That fight has ended. Select the enemy again.");
                        var problemJoining=await run.AssistAdventure(combat,tag,character.Id,now,ct);
                        if(problemJoining!=null)return Error(problemJoining);
                        return Snapshot(layout,run,tag.Fight,instance,character.Id);
                    }
                    var chaseAt=Environment.TickCount64;
                    target=Patrol(target,chaseAt).Tick(run,character.Id,chaseAt,true,requested:true,party:instance!.Arrived.Values);
                    break;
                case "talk":
                case "quest":
                case "acceptQuest":
                case "turnInQuest":
                    bool worldSelection=!string.IsNullOrWhiteSpace(request.ObjectiveKey) && request.ObjectiveKey!=layout.Quest.Id;
                    var npc = layout.Map.Objects.FirstOrDefault(obj => obj.Id == request.TargetId && obj.Kind == 1 &&
                        (request.Action == "talk" || obj.ContentId == layout.Quest.OfferNpcId || (worldSelection && obj.ContentId == adventureGiver)) && obj.Interactable &&
                        run.InInteractionRange(At(obj,obj.WalkPath==null?0:
                            NpcPatrolClock.For((object?)run.RoomEnemies??instance,obj.Id,Environment.TickCount64).Read(Environment.TickCount64))));
                    if (npc is null) return Error("Move closer to the NPC with a clear path.");
                    if(worldSelection)
                    {
                        if (adventureGiver==null || npc.ContentId!=adventureGiver || request.MarketChoice!=null)
                            return Error("Speak to the correct quest giver.");
                        selectedQuest=await run.VisitAdventureObjectiveAsync(db,http.RequestServices,character.Id,
                            adventureGiver,request.ObjectiveKey!,request.Action,now,ct);
                        break;
                    }
                    if(request.Action=="talk"&&publicRun){
                        finderService=await DungeonFinderEndpoints.OfferServiceAsync(db,instance,character.Id,npc,now,principal,ct);
                        run.OfferedArena=null;
                        if(ArenaDirectory.Live is {} directory){
                            bool staff=principal.HasClaim("mfa","true")&&HasStaffRole(principal)&&
                                await DungeonReleases.For(db,character.UserId,ct)!=DungeonReleases.Access.None;
                            run.OfferedArena=directory.Offer(instance.Dungeon,npc,staff);
                        }
                    }
                    if(request.Action=="talk" && (npc.WalkPath!=null || npc.SayLines!=null))
                        NpcPatrolClock.For((object?)run.RoomEnemies??instance,npc.Id,Environment.TickCount64).Talk(character.Id,Environment.TickCount64);
                    if(request.Action=="talk" && layout.Map.Id=="frostlight_market_preview" &&
                        FestivalStock.Vendor(npc.ContentId)){
                        if(!publicRun||!run.ShowFrostlight)return Error("Visit Merry in the public Frostlight Market to trade.");
                        market=await FrostlightShop.Visit(db,http.RequestServices,character,request.MarketChoice,now,ct,npc.ContentId!,request.MarketCurrencies);
                        break;
                    }
                    if (layout.HandIn is { } daily)
                    {
                        if (npc.ContentId != daily.GrantNpcDefinitionId) break;
                        if(layout.Map.Id=="frostlight_bellrunner"&&!run.ShowFrostlight)return Error("This seasonal quest is closed.");
                        if (request.Action == "quest") return Error("Select Accept Quest or Turn In Quest.");
                        var alreadyClaimed=run.DailyView?.Claimed==true;
                        var dailyError = await run.VisitGiver(http.RequestServices, character.Id, request.Action, now, ct);
                        if (dailyError != null) return Error(dailyError);
                        if (layout.Quest.Id==IRLMMO.Authoring.FestivalBook.Heart && run.DailyView is {} view &&
                            (request.Action!="talk" || request.ObjectiveKey==layout.Quest.Id))
                        {
                            var book=WorldObjectiveCatalog.FestivalContent;
                            var lines=book.Pages[layout.Quest.Id];
                            int required=daily.RequiredCount, progress=view.Count;
                            string Render(string value)=>book.Text(layout.Quest.Id,value,progress,required);
                            var line=request.Action=="acceptQuest"?lines.Accepted:!view.Accepted?lines.Offer:
                                progress>=required?lines.Ready:lines.Progress;
                            selectedQuest=new {layout.Quest.Id,layout.Quest.Name,layout.Quest.OfferNpcId,
                                description=Render(line),required,progress,steps=view.Rows,accepted=view.Accepted,
                                turnedIn=view.Claimed,receipt=Render(alreadyClaimed?lines.Replay:lines.Completed)};
                        }
                        break;
                    }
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
                if(run.RoomEnemies is {} room && (room.EventGroup(target.Id)?.Members??run.GroupFor(target)).Any(o=>room.At(o.Id)!=null))
                    return Error("That enemy is already fighting. Select it again to assist.");
                var combatParty = publicRun ? instance : null;
                var start = await TestDungeonCombatBridge.StartAsync(db, encounters, combat, layout, run,
                    character.Id, character.CurrentClassId, target, now, ct,
                    combatParty?.Arrived.Where(member => member.Key != character.Id && !member.Value.Completed)
                        .Select(member => member.Key).ToArray(),
                    combatParty?.Arrived.Where(member => member.Value.HasActiveLocalQuest).Select(member => member.Key).ToArray(),
                    combatParty?.PresentAssistants(), publicRun, instance!.Dungeon.Stage);
                if (start.Error is not null) return Error(start.Error);
                active = start.Active;
                if(active!=null){
                    var stamp=Environment.TickCount64;
                    foreach(var enemy in run.RoomEnemies?.EventGroup(target.Id)?.Members??run.GroupFor(target))
                        Patrol(enemy,stamp).Engage(stamp);
                }
            }
            await DiscoverAsync();
            return Snapshot(layout, run, active, instance, character.Id, market:market,projectBook:projectBook,finderService:finderService,selectedQuest:selectedQuest);
        }
        catch (ObjectiveNotGrantedException exception) { return Error(exception.Message); }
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

    internal static TestDungeonLayout.Placement At(TestDungeonLayout.Placement o,long elapsed)=>
        o.WalkPath is {Length:>0} path ? o with {Cell=path[NpcPatrolClock.NearestStep(path.Length,o.WalkTimes,elapsed)]} : o;

    private static object[]? Patrols(TestDungeonLayout map,TestDungeonRun run,DungeonFinderInstance? instance){
        if(instance==null)return null;
        var stamp=Environment.TickCount64;
        var rows=new List<object>();
        foreach(var npc in map.AmbientNpcs){
            if(npc.Kind==0){
                if(!run.EnemyGone(npc.Id)){
                    var group=EnemyPatrol.For((object?)run.RoomEnemies??instance,map,npc,stamp);
                    rows.Add(group.Row(npc,stamp,run.RoomEnemies==null?null:run.Viewer));
                }
                continue;
            }
            var watch=NpcPatrolClock.For((object?)run.RoomEnemies??instance,npc.Id,stamp);
            bool escort=ReferenceEquals(npc,map.Map.Escort);
            var elapsed=watch.Observe(stamp,npc,run,instance.Arrived.Values,escort);
            if(escort){
                var stop=watch.Speaking;
                // Story speech belongs to the party. Keep ambient NPC speech local.
                rows.Add(new {npc.Id,elapsed,paused=watch.Paused,stopAt=watch.StopAt,point=stop?.Point,escortLine=stop?.Wait.Line});
                continue;
            }
            var line=NpcPatrolClock.Remark(npc.Id,npc.SayLines,elapsed,watch.Paused,out var slot,npc.SayEvery??35);
            if(line!=null && !run.CanReach(At(npc,elapsed) with {RequiresLineOfSight=true},map.Map.MetersPerTile*6))line=null;
            if(npc.WalkPath!=null||line!=null||watch.Paused)rows.Add(new {npc.Id,elapsed,paused=watch.Paused,line,slot,stopAt=watch.StopAt});
        }
        var room=(object?)run.RoomEnemies??instance;
        IEnumerable<TestDungeonLayout.Placement> actors=map.Map.Objects;
        if(run.RoomEnemies!=null&&map.Map.WorldEvents!=null)actors=actors.Concat(run.RoomEnemies.EventActors());
        foreach(var actor in actors){
            if(!actor.IsHostileEnemy||actor.WalkPath!=null||actor.PatrolLeader!=null||run.EnemyGone(actor.Id))continue;
            if(EnemyPatrol.Existing(room,actor) is {} moving)rows.Add(moving.Row(actor,stamp,run.RoomEnemies==null?null:run.Viewer));
        }
        return rows.Count==0?null:rows.ToArray();
    }

    private static IResult Snapshot(TestDungeonLayout layout, TestDungeonRun run, TestDungeonFight? combat,
        DungeonFinderInstance? instance, Guid characterId, bool includePackage = false, bool encounterInProgress = false,
        Guid[]? activeHires = null, object? gather = null, object? market=null,object? projectBook=null,object? finderService=null,object? selectedQuest=null) => Results.Ok(new
    {
        project=run.ShowFrostlight?ProjectService.View(layout,characterId):null, projectBook,
        finderService, finderPending = layout.Map.Zone != null && DungeonFinderRegistry.Ticket(characterId) != null,
        storyNotice=run.StoryNotice,clearNotice=run.ClearNotice,
        npcClocks=Patrols(layout,run,instance),
        zoneEvents=run.RoomEnemies?.EventView(run.AdventureViewerLevel),
        adventureLevels=run.AdventureLevels, adventureTags=run.RoomEnemies?.Locks(),
        arenaCatalogue=ArenaDirectory.Live!=null,arenaService=run.LiveOffer?.View,
        arenaTitle=ArenaDirectory.Live!=null?run.LiveOffer?.Pool.Queue.Title:run.ShowFrostlight&&instance?.Dungeon.Id=="frostlight_bellrunner"?ArenaService.Current?.Title:null,
        arenaModes=ArenaDirectory.Live!=null?run.LiveOffer?.Pool.Modes:run.ShowFrostlight&&instance?.Dungeon.Id=="frostlight_bellrunner"?ArenaService.Current?.Modes:null,
        arenaAvailable=ArenaDirectory.Live!=null?run.LiveOffer!=null:run.ShowFrostlight&&instance?.Dungeon.Id=="frostlight_bellrunner" && ArenaService.Current!=null && Frostlight.Active(DateTimeOffset.UtcNow,true),
        market, release=run.ReleaseInfo, runId = run.Id, layoutSha256 = DungeonPresentation.Fingerprint(instance?.Dungeon.Package, layout.Sha256), package = includePackage ? DungeonPresentation.For(instance?.Dungeon.Package) : null,
        mapToken = instance?.Linked==true ? instance.MapToken : null,
        members = instance==null ? null : AdventureTravel.Members(instance,characterId,run,includePackage),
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
        exploration=run.ExplorationState(), open = run.PublicOpen(), defeated = run.HiddenEnemies(),
        quest = new
        {
            layout.Quest.Id, layout.Quest.Name, layout.Quest.Description, layout.Quest.OfferNpcId,
            required = layout.HandIn?.RequiredCount ?? layout.Required,
            progress = run.DailyView?.Count ?? run.QuestProgress,
            steps = run.DailyView?.Rows ?? run.QuestRows()
        },
        npcQuests=run.ShowFrostlight ? run.AdventureOffers : null, selectedQuest,
        dungeonQuests=run.WorldTasks.Values,
        completed = run.Completed,
        questAccepted = run.DailyView?.Accepted ?? run.QuestAccepted,
        questTurnedIn = run.DailyView?.Claimed ?? run.QuestTurnedIn,
        combat
    });

    private static IResult Error(string message) => Results.Conflict(new { error = "test_dungeon_unavailable", message });
}

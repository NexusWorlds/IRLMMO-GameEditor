using VancouverClock = IRLMMO.Authoring.VancouverClock;
using System.Security.Claims;
using System.Text.Json;
using IRLMMO.Activities;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Dungeons;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Guilds;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace IRLMMO.Api.Endpoints;

// Keep provider translation under test. EF cannot translate the live-status set's
// instance Contains method. Bind plain arrays of matching scalar types instead.
public static class GuildRaidQueries
{
    public static IQueryable<Guid> Fighting(IrlmmoDbContext db, Guid[] ready)
    {
        var participants=ready.Select(id=>(Guid?)id).ToArray();
        var statuses=CombatSessionStatus.Live.ToArray();
        return from p in db.CombatParticipants.AsNoTracking()
               join f in db.CombatSessions.AsNoTracking() on p.CombatSessionId equals f.Id
               where p.CharacterId!=null && Enumerable.Contains(participants,p.CharacterId)
                   && Enumerable.Contains(statuses,f.Status)
                   && p.State!=CombatParticipantState.Retreated && p.State!=CombatParticipantState.Withdrawn
               select p.Id;
    }
}

internal static partial class GuildSite
{
    internal sealed record Season(string Key,GuildProjectRules Rules,SeasonPublication.Published Publication);
    static volatile Season? current;
    internal static Season? Open=>current is {} c && c.Publication.Calendar.Open(DateTimeOffset.UtcNow)?c:null;
    internal static bool Temporary=>Open?.Rules.TemporaryCourt==true;
    internal static void Configure(SeasonPublication.Published p){
        current=p.Info.Enabled && p.GuildProject is {} r ? new($"{p.Info.Id}:{r.Key}:{r.Edition}:"+(p.Info.StaffOnly?"staff":"live"),r,p):null;
        GuildRaid.CourtyardOpen=()=>Temporary;
    }
    internal static void Schema(IrlmmoDbContext db)=>db.Database.ExecuteSqlRaw("""
        CREATE TABLE IF NOT EXISTS guild_season_attempts(encounter uuid PRIMARY KEY,created timestamptz NOT NULL);
        CREATE TABLE IF NOT EXISTS guild_season_sites(
            guild uuid NOT NULL, edition text NOT NULL, data text NOT NULL, PRIMARY KEY(guild,edition));
        CREATE TABLE IF NOT EXISTS guild_season_claims(
            edition text NOT NULL, player uuid NOT NULL, reason text NOT NULL, PRIMARY KEY(edition,player,reason));
        CREATE TABLE IF NOT EXISTS guild_season_trophies(
            guild uuid NOT NULL, edition text NOT NULL, title text NOT NULL, won timestamptz NOT NULL,
            spot int NOT NULL DEFAULT 0, PRIMARY KEY (guild,edition));
        ALTER TABLE guild_season_trophies ADD COLUMN IF NOT EXISTS art text NOT NULL DEFAULT 'item.home.furniture.frostlight_snowman';
        CREATE UNIQUE INDEX IF NOT EXISTS guild_trophy_slot ON guild_season_trophies(guild,spot) WHERE spot>0;
        """);
    public sealed class Site
    {
        public int[]? Goal {get;set;}
        public int[] Have {get;set;}=new int[5];
        public int Accounts {get;set;}
        public Dictionary<Guid,int> Builders {get;set;}=new();
        public Dictionary<Guid,int> Seen {get;set;}=new();
        public Dictionary<Guid,DateTimeOffset> Snow {get;set;}=new();
        public HashSet<Guid> Ready {get;set;}=new();
        public DateTimeOffset Until {get;set;}
        public Guid? Encounter {get;set;}
        public string Note {get;set;}="";
        public int Wins {get;set;}
    }
    public sealed class Trophy {
        public string Edition {get;set;}="";
        public string Title {get;set;}="";
        public string Art {get;set;}="";
        public int Spot {get;set;}
    }
    public sealed record Command(Guid InstanceId,string Action,Guid Nonce,string? Edition=null,int Index=0,int Amount=0);
    static async Task<Site> Read(IrlmmoDbContext db,Guid guild,string edition,CancellationToken ct){
        var data=await db.Database.SqlQuery<string>($"""SELECT data AS "Value" FROM guild_season_sites WHERE guild={guild} AND edition={edition}""").SingleOrDefaultAsync(ct);
        return data==null?new():JsonSerializer.Deserialize<Site>(data)!;
    }
    static async Task Save(IrlmmoDbContext db,Guid guild,string edition,Site site,CancellationToken ct){
        var data=JsonSerializer.Serialize(site);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO guild_season_sites(guild,edition,data) VALUES({guild},{edition},{data})
            ON CONFLICT(guild,edition) DO UPDATE SET data=EXCLUDED.data
            """,ct);
    }
    static async Task<bool> Claim(IrlmmoDbContext db,string edition,Guid id,string reason,CancellationToken ct)=>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO guild_season_claims(edition,player,reason) VALUES({edition},{id},{reason}) ON CONFLICT DO NOTHING
            """,ct)==1;
    static async Task<List<Trophy>> Cabinet(IrlmmoDbContext db,Guid guild,bool staff,CancellationToken ct)=>
        await db.Database.SqlQuery<Trophy>($"""
           SELECT edition AS "Edition",title AS "Title",art AS "Art",spot AS "Spot" FROM guild_season_trophies
           WHERE guild={guild} AND (edition NOT LIKE '%:staff' OR {staff}) ORDER BY won DESC
           """).ToListAsync(ct);
    static async Task<int> Population(IrlmmoDbContext db,Guid guild,int days,DateTimeOffset now,CancellationToken ct){
        var since=now.AddDays(-days);
        return Math.Max(1,await db.GuildMembers.AsNoTracking().Where(m=>m.GuildId==guild&&
            db.AuthSessions.Any(a=>a.UserId==m.UserId&&a.LastUsedAt>=since)&&db.Characters.Any(c=>c.Id==m.CharacterId&&c.Status=="active"))
            .Select(m=>m.UserId).Distinct().CountAsync(ct));
    }
    internal static async Task<IResult> Handle(Command cmd,ClaimsPrincipal principal,AuthenticatedCharacterContextResolver resolver,
        IrlmmoDbContext db,IServiceProvider services,CancellationToken ct){
        var who=await resolver.ResolveSelectedAsync(principal,ct);
        if(!who.Success || who.Context is not {} context)return Results.Unauthorized();
        var id=context.Character.Id;var now=DateTimeOffset.UtcNow;
        var season=Open;
        bool staff=principal.HasClaim("mfa","true")&&TestDungeonEndpoints.HasStaffRole(principal)&&
            await DungeonReleases.For(db,context.UserId,ct)!=DungeonReleases.Access.None;
        if(season?.Publication.Info.StaffOnly==true&&!staff)season=null;
        var member=await db.GuildMembers.AsNoTracking().SingleOrDefaultAsync(x=>x.CharacterId==id&&x.UserId==context.UserId,ct);
        if(member==null)return Results.Forbid();
        var guild=member.GuildId;
        bool action=cmd.Action!="view";
        try{
            if(action&&cmd.Nonce==Guid.Empty)throw new InvalidDataException("Refresh this project.");
            await using var tx=await db.Database.BeginTransactionAsync(ct);
            if(action)await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({guild.ToString()},759))",ct);
            now=DateTimeOffset.UtcNow; // A queued launch must still be ready after the guild lock.
            var g=await db.Guilds.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==guild&&x.Status==GuildStatus.Active,ct);
            var place=await db.HomeOccupants.AsNoTracking().SingleOrDefaultAsync(o=>o.InstanceId==cmd.InstanceId&&o.HomeId==guild&&o.CharacterId==id
                &&o.SessionId==context.SessionId&&o.ZoneKey==GuildHallPlan.Yard&&o.LeftAt==null&&o.ConnectionState==HomeOccupantConnectionState.Connected,ct);
            if(action)member=await db.GuildMembers.AsNoTracking().SingleOrDefaultAsync(m=>m.GuildId==guild&&m.CharacterId==id&&m.UserId==context.UserId,ct);
            if(g==null||place==null||member==null)return Results.Forbid();
            var access=GuildBankPolicy.For(g,member);
            var manage=access?.CanManage==true;
            var trophies=await Cabinet(db,guild,staff,ct);
            if(cmd.Action=="place"){
                if(!manage||cmd.Edition==null||cmd.Edition.EndsWith(":staff",StringComparison.Ordinal)||cmd.Amount is <0 or >4||!trophies.Any(x=>x.Edition==cmd.Edition))return Results.Forbid();
                if(cmd.Amount>0&&trophies.Any(x=>x.Spot==cmd.Amount&&x.Edition!=cmd.Edition))
                    throw new InvalidDataException("Store the trophy in that spot first.");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE guild_season_trophies SET spot={cmd.Amount} WHERE guild={guild} AND edition={cmd.Edition}",ct);
                trophies=await Cabinet(db,guild,staff,ct);
            }
            if(season==null){
                if(cmd.Action is not ("view" or "place"))throw new InvalidDataException("The project is closed.");
                await tx.CommitAsync(ct);
                return Results.Ok(new{active=false,trophies,manage});
            }
            var r=season.Rules;var key=season.Key;
            if(action&&cmd.Action is not ("place" or "open")&&(cmd.Edition!=key || season!=Open))throw new InvalidDataException("The project changed. Refresh it.");
            var site=await Read(db,guild,key,ct);
            var fresh=site.Goal==null;
            if(fresh && cmd.Action!="view")site.Accounts=await Population(db,guild,r.ActiveDays,now,ct);
            var goal=site.Goal??r.Goals(Math.Max(1,site.Accounts));
            var inventory=services.GetRequiredService<InventoryItemMutationAuthority>();
            var actor=new EconomyActor(context.UserId,context.SessionId,id);
            var near=Math.Pow(place.PositionXCm,2)+Math.Pow(place.PositionYCm-85,2)<=900*900;
            var note="";
            if(cmd.Action is "snow" or "give"){
                if(!near)throw new InvalidDataException("Move closer to the courtyard star.");
                if(!await Claim(db,key,id,"order:"+cmd.Nonce,ct))note="Already delivered.";
                else{
                    var locks=services.GetRequiredService<EconomyRowLockService>();
                    await locks.LockInventoryStatesAsync([id],ct);
                    await locks.LockDestinationStacksAsync([id],ct);
                    var ops=services.GetRequiredService<EconomyOperationAuthority>();
                    var op=await ops.AcquireAsync(actor,"guild_project",cmd.Nonce,EconomyRequestHasher.Hash(new{key,guild,cmd}),now,ct);
                    if(op.HashMismatch||!op.Acquired)throw new InvalidDataException("Refresh before making another delivery.");
                    if(cmd.Action=="snow"){
                        var next=site.Snow.GetValueOrDefault(id);
                        if(next>now)throw new InvalidDataException($"Fresh snow in {Math.Ceiling((next-now).TotalSeconds)}s.");
                        var snow=await db.ItemDefinitions.SingleAsync(i=>i.Id==GuildProjectRules.Materials[0]&&i.IsEnabled,ct);
                        var added=await inventory.AddAsync(id,snow,2,now,op.Operation.Id,ct);
                        if(!added.Success)throw new InvalidDataException("Make room for snow in your bag.");
                        site.Snow[id]=now.AddMinutes(2);note="Packed two snowballs. Deliver them or trade them.";
                        await Xp(db,id,2,"snow",cmd.Nonce,now,ct);
                    }else{
                        int i=cmd.Index;int amount=cmd.Amount;
                        if(i<0||i>=5||amount<1||amount>goal[i]-site.Have[i])throw new InvalidDataException("The requested amount no longer fits. Nothing was taken.");
                        var result=await inventory.ConsumeDefinitionAsync(id,GuildProjectRules.Materials[i],amount,now,op.Operation.Id,ct);
                        if(!result.Success)throw new InvalidDataException("Check your bag before delivering.");
                        site.Goal=goal;site.Have[i]+=amount;site.Builders[id]=site.Builders.GetValueOrDefault(id)+amount;
                        note=$"Delivered {amount}.";
                        if(await Claim(db,key,context.UserId,"builder",ct)){
                            await Pay(db,id,r.BuildTokens,cmd.Nonce,key,now,ct);
                            note+=$" +{r.BuildTokens} builder tokens.";
                        }
                        await FestivalJournal.Record(db,id,"build",cmd.Nonce.ToString("D"),now,ct);
                        await Xp(db,id,amount*r.DeliveryXp,"guild_build",cmd.Nonce,now,ct);
                        if(r.Stage(site.Have,goal)==6)site.Note="Construction complete! Gather at the star to awaken the guardian.";
                    }
                    EconomyOperationAuthority.Complete(op.Operation,"guild_project",JsonSerializer.Serialize(new{note}),now);
                }
            }
            // Phase one is scenery from the moment the season opens. No automatic
            // delivery, population lock or builder payout. These start on a real hand-in.
            int stage=Math.Max(1,r.Stage(site.Have,goal));
            var prior=Math.Max(1,site.Seen.GetValueOrDefault(id));
            if(cmd.Action=="seen")site.Seen[id]=Math.Max(prior,Math.Min(stage,cmd.Index));
            if(site.Until<=now)site.Ready.Clear();
            Guid? launch=null;
            TestDungeonFight? fight=null;
            if(site.Encounter is Guid encounter){
                var live=await db.CombatSessions.AsNoTracking().FirstOrDefaultAsync(x=>x.EncounterId==encounter,ct);
                if(live!=null&&CombatSessionStatus.Live.Contains(live.Status)){
                    if(await db.CombatParticipants.AnyAsync(x=>x.CombatSessionId==live.Id&&x.CharacterId==id&&x.State!=CombatParticipantState.Retreated&&x.State!=CombatParticipantState.Withdrawn,ct))
                        fight=new(encounter,live.Id,encounter,r.Enemy,r.Visual,r.Level);
                }else if(live!=null || site.Until<now.AddMinutes(-1) ||
                    !await db.CombatEncounters.AsNoTracking().AnyAsync(e=>e.Id==encounter &&
                        (e.Status==CombatEncounterStatus.Locked||e.Status==CombatEncounterStatus.CombatPending||
                         e.Status==CombatEncounterStatus.InCombat),ct)){
                    if(live?.Status==CombatSessionStatus.Victory){
                        site.Wins++;
                        site.Note="Victory! Your Snowman awaits another challenge.";
                    }else site.Note="The guardian has settled. You can try again.";
                    site.Encounter=null;site.Ready.Clear();site.Until=now;
                }
            }
            if(cmd.Action is "ready" or "leave" or "begin"){
                if(!near||stage!=6||site.Encounter!=null)throw new InvalidDataException("Gather by the completed Snowman when no raid is active.");
                if(cmd.Action=="ready"){
                    if(site.Ready.Count==0)site.Until=now.AddSeconds(r.ReadySeconds);
                    site.Ready.Add(id);
                }
                if(cmd.Action=="leave")site.Ready.Remove(id);
                if(cmd.Action=="begin"){
                    if(!site.Ready.Contains(id))throw new InvalidDataException(site.Ready.Count==0
                        ?"The ready check expired. Select Ready for battle to start another one."
                        :"Select Ready for battle before awakening the guardian.");
                    var ready=site.Ready.ToArray();
                    if(await GuildRaidQueries.Fighting(db,ready).AnyAsync(ct))
                        throw new InvalidDataException("A ready member is already fighting.");
                    var present=await (from o in db.HomeOccupants.AsNoTracking()
                        join m in db.GuildMembers.AsNoTracking() on o.CharacterId equals m.CharacterId
                        join w in db.CharacterWorldStates.AsNoTracking() on o.CharacterId equals w.CharacterId
                        where w.ActiveHomeInstanceId==cmd.InstanceId && w.WorldState==CharacterWorldState.InHome && w.ActiveEncounterId==null
                            && o.InstanceId==cmd.InstanceId && o.HomeId==guild && m.GuildId==guild && Enumerable.Contains(ready,o.CharacterId)
                            && o.ZoneKey==GuildHallPlan.Yard&&o.LeftAt==null&&o.ConnectionState==HomeOccupantConnectionState.Connected
                        select new{o.CharacterId,o.PositionXCm,o.PositionYCm}).ToListAsync(ct);
                    if(present.Count!=ready.Length||present.Any(o=>Math.Pow(o.PositionXCm,2)+Math.Pow(o.PositionYCm-85,2)>810000))
                        throw new InvalidDataException("A ready member left the star. Regroup before starting.");
                    launch=site.Encounter=Guid.NewGuid();site.Until=now;
                    await Prepare(db,season,guild,id,launch.Value,ready,now,ct);
                }
            }
            if(action)await Save(db,guild,key,site,ct);
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
            if(launch is Guid start){
                var combat=services.GetRequiredService<CombatSessionService>();
                var result=await combat.StartOrResumeAsync(id,start,now,ct);
                if(!result.Success||result.Session==null){
                    // The reservation was committed before combat startup. Recover independently
                    // of a disconnected HTTP caller. Never clear a replacement or a saved fight.
                    using var recovery=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var token=recovery.Token;
                    db.ChangeTracker.Clear();
                    await services.GetRequiredService<EncounterService>().ReleaseFailedLockAsync(start,DateTimeOffset.UtcNow,result.ResultCode,token);
                    await using var repair=await db.Database.BeginTransactionAsync(token);
                    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({guild.ToString()},759))",token);
                    var currentSite=await Read(db,guild,key,token);
                    if(currentSite.Encounter==start&&!await db.CombatSessions.AsNoTracking().AnyAsync(x=>x.EncounterId==start,token)){
                        currentSite.Encounter=null;
                        currentSite.Ready.Clear();
                        currentSite.Until=DateTimeOffset.UtcNow;
                        currentSite.Note="The guardian could not awaken. Ready again to retry.";
                        await Save(db,guild,key,currentSite,token);
                        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM guild_season_attempts WHERE encounter={start}",token);
                    }
                    await repair.CommitAsync(token);
                    throw new InvalidDataException(result.Message);
                }
                fight=new(start,result.Session.CombatSessionId,start,r.Enemy,r.Visual,r.Level);
            }
            var bag=new int[5];
            if(cmd.Action!="view")for(int i=0;i<5;i++)bag[i]=await inventory.GetAvailableDefinitionQuantityAsync(id,GuildProjectRules.Materials[i],now,ct);
            var sent=DateTimeOffset.UtcNow;
            if(site.Until<=sent||site.Encounter!=null)site.Ready.Clear();
            var deadline=site.Ready.Count==0?0L:site.Until.ToUnixTimeMilliseconds();
            return Results.Ok(new{active=true,edition=key,title=r.Title,art=r.StageArt[site.Encounter==null?stage:7],stage=site.Encounter==null?stage:7,previous=prior,caption=r.Stages[site.Encounter==null?stage:7],
                have=site.Have,goal,bag,accounts=site.Accounts,locked=!fresh||site.Goal!=null,builders=site.Builders.Count,mine=site.Builders.GetValueOrDefault(id),
                ready=site.Ready.Count,joined=site.Ready.Contains(id),serverTimeMs=sent.ToUnixTimeMilliseconds(),
                readyUntilMs=deadline,seconds=deadline==0?0:(int)Math.Ceiling((site.Until-sent).TotalSeconds),
                busy=site.Encounter!=null,fight,manage,trophies,guardian=r.Enemy,level=r.Level,wins=site.Wins,temporary=access==null,
                note=note.Length>0?note:site.Note,near});
        }catch(InvalidDataException ex){return Results.Conflict(new{message=ex.Message});}
    }
    static async Task Xp(IrlmmoDbContext db,Guid player,int amount,string kind,Guid nonce,DateTimeOffset now,CancellationToken ct){
        if(amount>0)await new GuildProgressionService(db).StageExperienceContributionAsync(player,5L*amount,kind,nonce.ToString(),nonce,now,ct);
    }
    static async Task Pay(IrlmmoDbContext db,Guid id,int amount,Guid nonce,string edition,DateTimeOffset now,CancellationToken ct){
        if(amount<=0)return;
        var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency,ct);
        if(wallet==null){
            wallet=new CharacterCurrencyBalanceEntity{CharacterId=id,CurrencyType=Frostlight.Currency};
            db.CharacterCurrencyBalances.Add(wallet);
        }
        FrostlightWallet.Stage(db,wallet,amount,nonce,"guild_project",edition,now);
    }
    static async Task Prepare(IrlmmoDbContext db,Season season,Guid guild,Guid id,Guid encounter,Guid[] ready,DateTimeOffset now,CancellationToken ct){
        var r=season.Rules;
        var cell=Guid.Parse("22b80187-df0b-45a3-be5b-26e6b01b8cbf");
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7592120)",ct);
        if(!await db.WorldCells.AnyAsync(x=>x.Id==cell,ct))
            db.WorldCells.Add(new WorldCellEntity{Id=cell,CellKey="staff-test-dungeon:"+cell.ToString("N"),
                Bounds=WorldCellGridPolicy.BuildPolygon(WorldCellGridPolicy.Resolve(0,0)),GeneratedAt=now});
        var definition="guild_"+r.Visual.Replace('.','_');
        if(!await db.CreatureDefinitions.AnyAsync(x=>x.Id==definition,ct))
            db.CreatureDefinitions.Add(new CreatureDefinitionEntity{Id=definition,DisplayName=r.Enemy,Description="Seasonal guild guardian",
                VisualAssetKey=r.Visual,Level=r.Level,DefaultDisposition="hostile",EncounterArchetypeId="boss",DifficultyProfileId="standard_open_world",
                MaxHealth=1,IsEnabled=true,IsWorldSpawnEligible=false,CreatedAt=now,UpdatedAt=now,DetectionRadiusMeters=1,
                InteractionRadiusMeters=1,EncounterTriggerRadiusMeters=1,LeashRadiusMeters=1,PursuitSpeedMetersPerSecond=1,ReturnSpeedMetersPerSecond=1,
                RespawnSeconds=5,SpawnWeight=1});
        await db.SaveChangesAsync(ct);
        var attempt=new TestDungeonCombat.GuildAttempt(guild,season.Key,r.Trophy,r.VictoryTokens,r.DailyTokens,r.VictoryXp,season.Publication.Info.StaffOnly,r.TrophyArt);
        var spec=new TestDungeonCombat.Placement(r.Enemy,r.Level,(r.Health+r.PerFighter*ready.Length)/100m,r.Power/100m,r.Power/100m,1,1,
            null,Roster:ready,IsBoss:true,GuildRaid:attempt);
        db.CreatureSpawns.Add(new CreatureSpawnEntity{Id=encounter,CreatureDefinitionId=definition,WorldCellId=cell,
            HomeLocationPoint=new Point(0,0){SRID=4326},GenerationVersion="guild-"+encounter.ToString("N"),GenerationSlot=0,
            Seed=spec.Encode(),IsEnabled=false,CreatedAt=now});
        db.CombatEncounters.Add(new CombatEncounterEntity{Id=encounter,CreatureSpawnId=encounter,InitiatingCharacterId=id,
            Status=CombatEncounterStatus.Locked,EncounterLevel=r.Level,CreatureLevel=r.Level,ScalingMode=TestDungeonCombat.ScalingMode,
            LockedAt=now,UpdatedAt=now,ExpiresAt=now.AddMinutes(1)});
        db.CombatEncounterCreatures.Add(new CombatEncounterCreatureEntity{EncounterId=encounter,CreatureSpawnId=encounter,SlotNumber=1,IsPrimary=true,CreatedAt=now});
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO guild_season_attempts(encounter,created) VALUES({encounter},{now})",ct);
    }

    // Settle only committed combat results, including attempts completed during shutdown.
    internal static async Task Settle(IrlmmoDbContext db,DateTimeOffset now,CancellationToken ct){
        var pending=await db.Database.SqlQueryRaw<Guid>("""SELECT encounter AS "Value" FROM guild_season_attempts ORDER BY created LIMIT 128""").ToListAsync(ct);
        if(pending.Count==0)return;
        foreach(var encounter in pending){
            var fight=await db.CombatSessions.AsNoTracking().SingleOrDefaultAsync(x=>x.EncounterId==encounter,ct);
            if(fight==null){
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM guild_season_attempts WHERE encounter={encounter} AND created<{now.AddMinutes(-5)}",ct);
                continue;
            }
            if(CombatSessionStatus.Live.Contains(fight.Status))continue;
            await using var tx=await db.Database.BeginTransactionAsync(ct);
            if(await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM guild_season_attempts WHERE encounter={encounter}",ct)!=1)continue;
            if(fight.Status==CombatSessionStatus.Victory){
                var seed=await db.CreatureSpawns.AsNoTracking().Where(x=>x.Id==encounter).Select(x=>x.Seed).SingleAsync(ct);
                var spec=TestDungeonCombat.Placement.Read(true,seed)!;
                if(spec.GuildRaid is {} raid)await SettleWin(db,fight,raid,now,ct);
            }
            await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);db.ChangeTracker.Clear();
        }
    }
    static async Task SettleWin(IrlmmoDbContext db,CombatSessionEntity fight,TestDungeonCombat.GuildAttempt raid,DateTimeOffset now,CancellationToken ct){
        var guild=raid.Guild;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({guild.ToString()},759))",ct);
        var g=await db.Guilds.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==guild&&x.Status==GuildStatus.Active,ct);
        if(g==null)return;
        var actors=await db.CombatParticipants.AsNoTracking().Where(x=>x.CombatSessionId==fight.Id).ToListAsync(ct);
        var players=actors.Where(WorldBossLootTable.IsPresentHuman).Where(x=>
            x.ContributionDamage+x.ContributionHealing+x.ContributionProtection+x.ContributionSupport>0).Select(x=>x.CharacterId!.Value).Distinct().ToArray();
        if(players.Length==0)return;
        var at=fight.ClosedAt??now;
        var first=await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO guild_season_trophies(guild,edition,title,won,art) VALUES({guild},{raid.Edition},{raid.Trophy},{at},{raid.Art}) ON CONFLICT DO NOTHING
            """,ct)==1;
        var credits=await db.GuildMembers.AsNoTracking().Where(m=>m.GuildId==guild&&Enumerable.Contains(players,m.CharacterId)&&m.JoinedAt<=fight.StartedAt).ToListAsync(ct);
        if(first){
            if(credits.Count>0)await Xp(db,credits[0].CharacterId,raid.Experience,"guild_victory",fight.Id,now,ct);
            if(!GuildBankPolicy.Unlocked(g)&&!raid.Staff){
                var leader=await db.Characters.AsNoTracking().SingleAsync(c=>c.Id==g.OwnerCharacterId,ct);
                db.PlayerMailMessages.Add(new PlayerMailMessageEntity{Id=Guid.NewGuid(),MailKind="system",SourceType="guild_trophy",SourceKey=fight.Id.ToString(),
                    SenderCharacterNameSnapshot="Festival Guildmaster",RecipientUserId=g.OwnerUserId,RecipientCharacterId=g.OwnerCharacterId,
                    RecipientCharacterNameSnapshot=leader.Name,Subject="Your guild earned a trophy!",
                    Body=$"{g.Name} earned {raid.Trophy}. It is saved permanently in the guild collection. Once housing unlocks, tap the courtyard star and choose Trophies to place it. This letter can be safely deleted.",
                    SentAt=now,UpdatedAt=now,ExpiresAt=now.AddDays(30)});
            }
        }
        foreach(var member in credits){
            var id=member.CharacterId;
            await FestivalJournal.Record(db,id,"yeti",fight.Id.ToString("D"),at,ct);
            if(!await Claim(db,raid.Edition,member.UserId,"win:"+VancouverClock.Day(at),ct))continue;
            if(!first)await Xp(db,id,10,"guild_repeat",fight.Id,now,ct);
            var prize=await Claim(db,raid.Edition,member.UserId,"victory",ct)?raid.First:raid.Daily;
            await Pay(db,id,prize,GuildProgressionService.DeterministicOperationId(id,"guild_raid",fight.Id.ToString()),raid.Edition,now,ct);
        }
    }
}

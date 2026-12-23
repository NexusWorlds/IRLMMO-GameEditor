using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Security;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

public static partial class ModerationAdminEndpoints
{
    internal static async Task<bool> VerifyDungeonAdmin(ClaimsPrincipal principal,IrlmmoDbContext db,TimeProvider clock,CancellationToken ct)
        => await HasFreshMfaAsync(principal,db,clock,ct);
}

internal sealed partial class TestDungeonRun { internal object? ReleaseInfo {get;set;} }

internal static class DungeonReleases
{
    const string Claim="irlmmo:dungeon-release";
    internal enum Access { None, Test, Manage }
    internal sealed record Permission(Guid RoleId, bool Test, bool Manage);
    sealed record UploadSession(Guid User, DateTimeOffset Until);
    static readonly ConcurrentDictionary<string,UploadSession> Keys = new();
    static readonly SemaphoreSlim UploadSlot=new(1,1);

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        using var scope=endpoints.ServiceProvider.CreateScope();
        var db=scope.ServiceProvider.GetService<IrlmmoDbContext>();
        var entries=PublishedDungeonCatalog.Load();
        if(db!=null && db.Database.ProviderName=="Npgsql.EntityFrameworkCore.PostgreSQL"){
            db.Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS authored_dungeon_current (
                    id text PRIMARY KEY, archive bytea NOT NULL, revision text NOT NULL,
                    stage text NOT NULL CHECK(stage IN ('Test','Pre-Release','Published')),
                    actor uuid NOT NULL, changed_at timestamptz NOT NULL DEFAULT now())
                """);
            var first=entries.Single(d=>d.Id==PublishedDungeonCatalog.TestId);
            using var seed=typeof(DungeonReleases).Assembly.GetManifestResourceStream("IRLMMO.Api.TestDungeonContent.DungeonSeed.json")!;
            var archive=System.Text.Json.JsonSerializer.Deserialize<byte[]>(seed)!;
            db.Database.ExecuteSqlInterpolated($"""
                insert into authored_dungeon_current(id,archive,revision,stage,actor)
                values ({first.Id},{archive},{first.Revision},{first.Stage},{Guid.Empty})
                on conflict(id) do nothing
                """);
            foreach(var row in db.Database.SqlQueryRaw<Stored>("select id as \"Id\", archive as \"Archive\", stage as \"Stage\", revision as \"Revision\" from authored_dungeon_current").ToList()){
                var d=PublishedDungeonCatalog.Parse(row.Archive);
                if(row.Id!=d.Id||row.Revision!=d.Revision)throw new InvalidDataException("Stored dungeon revision mismatch.");
                d.Stage=row.Stage;
                entries=PublishedDungeonCatalog.Replace(entries,d);
            }
        }
        PublishedDungeonCatalog.Activate(entries);
        var admin=endpoints.MapGroup("/admin/dungeon-releases").RequireAuthorization(p=>p.RequireAuthenticatedUser().RequireClaim("mfa","true"));
        admin.MapGet("",Options);
        admin.MapPost("/permissions",SetPermission);
        admin.MapPost("/key",Issue);
        endpoints.MapPost("/api/editor/dungeons",Upload).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(PublishedDungeonCatalog.Limit));
    }

    public sealed class Stored {
        public string Id {get;set;}="";
        public byte[] Archive {get;set;}=[];
        public string Stage {get;set;}="";
        public string Revision {get;set;}="";
    }

    internal static async Task<Access> For(IrlmmoDbContext db,Guid user,CancellationToken ct)
    {
        var grants=await (from member in db.UserRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking() on member.RoleId equals role.Id
            where member.UserId==user
            select new {role.Name, Mode=db.RoleClaims.Where(c=>c.RoleId==role.Id&&c.ClaimType==Claim)
                .Select(c=>c.ClaimValue).FirstOrDefault()}).ToListAsync(ct);
        if(grants.Any(g=>g.Name==AccountRoleNames.Owner))return Access.Manage;
        var staff=grants.Where(g=>AccountRoleNames.IsStaffRole(g.Name));
        return staff.Any(g=>g.Mode=="manage")?Access.Manage:staff.Any(g=>g.Mode=="test")?Access.Test:Access.None;
    }

    static Guid Actor(ClaimsPrincipal p)=>Guid.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:Guid.Empty;
    static async Task<bool> Owner(IrlmmoDbContext db,Guid id,CancellationToken ct)=>
        (await StaffRolePolicyStore.GetAccountRoleKeysAsync(db,id,ct)).Contains(AccountRoleNames.Owner);
    static async Task<IResult> Options(ClaimsPrincipal principal,IrlmmoDbContext db,CancellationToken ct)
    {
        var actor=Actor(principal);
        var mode=await For(db,actor,ct);
        var owner=await Owner(db,actor,ct);
        if(!owner && mode==Access.None)return Results.Forbid();
        var roles=new List<object>();
        if(owner){
            var catalog=await StaffRolePolicyStore.LoadAsync(db,ct);
            var rows=await db.Roles.AsNoTracking().ToListAsync(ct);
            var permissions=await db.RoleClaims.AsNoTracking().Where(c=>c.ClaimType==Claim).ToListAsync(ct);
            foreach(var role in rows.Where(r=>r.Name!=AccountRoleNames.Owner&&AccountRoleNames.IsStaffRole(r.Name))){
                var grant=permissions.FirstOrDefault(p=>p.RoleId==role.Id)?.ClaimValue;
                roles.Add(new {role.Id,name=catalog.DisplayName(role.Name!),test=grant is "test" or "manage",manage=grant=="manage"});
            }
        }
        return Results.Ok(new { owner,manage=mode==Access.Manage,roles });
    }

    static async Task<IResult> SetPermission(Permission input,ClaimsPrincipal principal,IrlmmoDbContext db,ILoggerFactory logs,TimeProvider clock,CancellationToken ct)
    {
        var actor=Actor(principal);
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await Owner(db,actor,ct))return Results.Forbid();
        if(!await ModerationAdminEndpoints.VerifyDungeonAdmin(principal,db,clock,ct))
            return Results.Json(new {error="fresh_mfa_required",message="Verify MFA before editing roles."},statusCode:403);
        var role=await db.Roles.SingleOrDefaultAsync(r=>r.Id==input.RoleId,ct);
        if(role==null||role.Name==AccountRoleNames.Owner||!AccountRoleNames.IsStaffRole(role.Name))return Results.BadRequest();
        var old=await db.RoleClaims.Where(c=>c.RoleId==role.Id&&c.ClaimType==Claim).ToListAsync(ct);
        db.RoleClaims.RemoveRange(old);
        if(input.Test||input.Manage)db.RoleClaims.Add(new(){RoleId=role.Id,ClaimType=Claim,ClaimValue=input.Manage?"manage":"test"});
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        logs.CreateLogger("DungeonReleases").LogInformation("Owner {Actor} changed dungeon role {Role} testing {Test} management {Manage}",actor,role.Id,input.Test||input.Manage,input.Manage);
        return Results.Ok(new {saved=true});
    }

    static async Task<IResult> Issue(ClaimsPrincipal principal,IrlmmoDbContext db,TimeProvider clock,CancellationToken ct)
    {
        var id=Actor(principal);
        if(await For(db,id,ct)!=Access.Manage)return Results.Forbid();
        if(!await ModerationAdminEndpoints.VerifyDungeonAdmin(principal,db,clock,ct))
            return Results.Json(new {error="fresh_mfa_required",message="Verify MFA before generating a key."},statusCode:403);
        var now=DateTimeOffset.UtcNow;
        foreach(var pair in Keys)if(pair.Value.Until<=now||pair.Value.User==id)Keys.TryRemove(pair.Key,out _);
        string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Keys[key]=new(id,now.AddHours(1));
        return Results.Ok(new {key});
    }

    static IResult Problem(string message)=>Results.Conflict(new{message});
    static async Task<IResult> Upload(HttpRequest request,IrlmmoDbContext db,ILoggerFactory logs,CancellationToken ct)
    {
        string auth=request.Headers.Authorization.ToString();
        if(!auth.StartsWith("Bearer ",StringComparison.Ordinal)||!Keys.TryGetValue(auth[7..],out var session)||
            session.Until<=DateTimeOffset.UtcNow||await For(db,session.User,ct)!=Access.Manage)
            return Results.Json(new {message="Get a new dungeon upload key from the staff portal."},statusCode:403);
        if(request.ContentLength is not (>0 and <=PublishedDungeonCatalog.Limit))return Problem("Send a dungeon ZIP of at most 40 MiB.");
        if(!await UploadSlot.WaitAsync(0,ct))return Problem("Another upload is running. Retry shortly.");
        try{
            var bytes=new byte[checked((int)request.ContentLength.Value)];
            await request.Body.ReadExactlyAsync(bytes,ct);
            PublishedDungeon item;
            try{item=PublishedDungeonCatalog.Parse(bytes);}
            catch(Exception e) when(e is not OutOfMemoryException and not OperationCanceledException){
                return Problem("Invalid dungeon export. "+e.Message);
            }
            await DungeonFinderRegistry.Gate.WaitAsync(ct);
            try{
                if(await For(db,session.User,ct)!=Access.Manage||session.Until<=DateTimeOffset.UtcNow||!Keys.ContainsKey(auth[7..]))return Results.Forbid();
                await DungeonFinderRegistry.LoadAsync(db,ct);
                var prior=PublishedDungeonCatalog.All.FirstOrDefault(d=>d.Id==item.Id);
                if(prior?.Revision==item.Revision)return Receipt(prior);
                if(!string.IsNullOrEmpty(item.UnlockQuestId)&&!WorldObjectiveCatalog.TryGet(item.UnlockQuestId,out _))
                    return Problem("The selected unlock quest is unknown to the server.");
                var runs=DungeonFinderRegistry.Assigned.Values.Concat(TestDungeonEndpoints.PrivateRuns)
                    .Where(r=>r.Dungeon.Id==item.Id).Distinct().ToArray();
                if(runs.Any(r=>r.Claims.Offers.Count!=0||r.Arrived.Values.Any(v=>v.CombatEncounterId!=null)))
                    return Problem("Finish combat or pending loot rolls in this dungeon, then retry.");
                var next=PublishedDungeonCatalog.Replace(PublishedDungeonCatalog.All,item);
                await using var tx=await db.Database.BeginTransactionAsync(ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into authored_dungeon_current(id,archive,revision,stage,actor)
                    values ({item.Id},{bytes},{item.Revision},{item.Stage},{session.User})
                    on conflict(id) do update set archive=excluded.archive,revision=excluded.revision,
                    stage=excluded.stage,actor=excluded.actor,changed_at=now()
                    """,ct);
                try{
                    DungeonFinderEndpoints.Forget(item.Id);
                    await DungeonFinderRegistry.SaveAsync(db,ct);
                    await tx.CommitAsync(ct);
                }catch{DungeonFinderRegistry.ReloadRequired();throw;}
                TestDungeonEndpoints.Forget(item.Id);
                PublishedDungeonCatalog.Activate(next);
                logs.CreateLogger("DungeonReleases").LogInformation("Editor {Actor} uploaded {Dungeon} revision {Revision} for testing",session.User,item.Id,item.Revision);
                return Receipt(item);
            }finally{DungeonFinderRegistry.Gate.Release();}
        }finally{UploadSlot.Release();}
    }
    static IResult Receipt(PublishedDungeon d)=>Results.Ok(new {d.Id,d.Layout.Map.Name,d.Stage,d.Revision});

    internal static async Task<string?> Change(IrlmmoDbContext db,PublishedDungeon dungeon,Guid actor,
        string? command,ILoggerFactory logs,CancellationToken ct)
    {
        if(!dungeon.CanChange(command,await For(db,actor,ct)==Access.Manage,out var next))
            return "Release permission, status or revision changed. Refresh the dungeon.";
        if(next=="Published"){
            if(!string.IsNullOrEmpty(dungeon.UnlockQuestId)&&!WorldObjectiveCatalog.TryGet(dungeon.UnlockQuestId,out _))
                return "The unlock quest is unavailable.";
            var keys=WorldObjectiveCatalog.StarterDefinitions.Select(d=>d.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if(dungeon.Layout.Missions.Values.Any(m=>!keys.Add(m.Definition.Key)))return "A dungeon quest ID is already in use.";
        }
        int rows=await db.Database.ExecuteSqlInterpolatedAsync($"""
            update authored_dungeon_current set stage={next},actor={actor},changed_at=now()
            where id={dungeon.Id} and revision={dungeon.Revision} and stage={dungeon.Stage}
            """,ct);
        if(rows!=1)return "This revision is no longer current. Leave and re-enter.";
        dungeon.Stage=next;
        PublishedDungeonCatalog.Activate(PublishedDungeonCatalog.All);
        logs.CreateLogger("DungeonReleases").LogInformation("Staff {Actor} changed {Dungeon} revision {Revision} to {Stage}",actor,dungeon.Id,dungeon.Revision,next);
        return null;
    }
}

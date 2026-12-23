using System.Collections.Concurrent;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Core.Gameplay;
using IRLMMO.Authoring;
using IRLMMO.Core.Security;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Publishing;
using Microsoft.EntityFrameworkCore;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("IRLMMO.Tests")]
namespace IRLMMO.Api.Endpoints;

internal static class WorldPublishing
{
    internal const string Claim="irlmmo:world-publish";
    private static readonly SemaphoreSlim Gate = new(1,1);
    private static readonly ConcurrentDictionary<string,Session> Sessions = new();
    private static readonly JsonSerializerOptions Json=JsonSerializerOptions.Web;
    private const int Limit=4*1024*1024;
    private static long loaded;
    private sealed record Session(Guid User,DateTimeOffset Until)
    {
        public WorldPreview? Pending { get; set; }
        public long? Reverts { get; set; }
    }

    public sealed class Entry
    {
        public long Number {get;set;}
        public string Note {get;set;}="";
        public Guid Actor {get;set;}
        public DateTimeOffset Published {get;set;}
        public int Count {get;set;}
        public long? Reverts {get;set;}
        public string Payload {get;set;}="";
        public string Overrides {get;set;}="";
    }

    private const string HeadSql="""
        SELECT number AS "Number", note AS "Note", actor AS "Actor", published AS "Published",
               count_fields AS "Count", reverts AS "Reverts", payload AS "Payload", overrides AS "Overrides"
          FROM editor_world_releases ORDER BY number DESC LIMIT 1
        """;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        using var scope=endpoints.ServiceProvider.CreateScope();
        var db=scope.ServiceProvider.GetService<IrlmmoDbContext>();
        if(db?.Database.ProviderName=="Npgsql.EntityFrameworkCore.PostgreSQL")
        {
            db.Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS editor_world_releases(
                    number bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                    published timestamptz NOT NULL DEFAULT now(),
                    actor uuid NOT NULL, note text NOT NULL, count_fields integer NOT NULL,
                    reverts bigint REFERENCES editor_world_releases(number),
                    payload text NOT NULL, overrides text NOT NULL)
                """);
            var head=db.Database.SqlQueryRaw<Entry>(HeadSql).ToList().SingleOrDefault();
            if(head!=null)
            {
                var world=JsonSerializer.Deserialize<PublishedWorld>(head.Overrides,Json)!;
                world.Prepare();
                world.Activate();
                loaded=head.Number;
            }
        }
        PackAccess.Map(endpoints);
        endpoints.MapPost("/admin/editor/world-key",Issue).RequireAuthorization("AdministratorMfa");
        endpoints.MapPost("/api/editor/world",Handle).AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(Limit));
    }

    internal static byte[] Decorate(byte[] data)
    {
        var root=JsonNode.Parse(data)!.AsObject();
        var number=Interlocked.Read(ref loaded);
        root["worldRelease"]=number;
        root["worldAwards"]=JsonSerializer.SerializeToNode(PublishedWorld.Current.ActiveAwards,Json);
        root["revision"]=root["revision"]!.GetValue<string>()+"-w"+number;
        return JsonSerializer.SerializeToUtf8Bytes(root,Json);
    }

    internal static async Task<bool> Allowed(IrlmmoDbContext db,Guid id,CancellationToken ct,string permission=Claim)
    {
        return await (from user in db.Users
            join member in db.UserRoles on user.Id equals member.UserId
            join role in db.Roles on member.RoleId equals role.Id
            where user.Id==id && (user.LockoutEnd==null || user.LockoutEnd<=DateTimeOffset.UtcNow)
                && (role.Name==AccountRoleNames.Owner || (role.Name==AccountRoleNames.Administrator &&
                    db.RoleClaims.Any(c=>c.RoleId==role.Id && c.ClaimType==permission && c.ClaimValue=="publish")))
            select member.UserId).AnyAsync(ct);
    }

    internal static WorldEdit Reverse(WorldEdit change)
    {
        if(change.Kind!="achievement")return change.Inverse();
        var original=change.Before.Deserialize<List<Award>>(Json)!;
        var published=Award.Validate(change.After.Deserialize<List<Award>>(Json)!);
        foreach(var extra in published.Where(a=>original.All(old=>old.Key!=a.Key)))
            original.Add(new Award {
                Key=extra.Key, Title=extra.Title, Scope=extra.Scope, Category=extra.Category,
                Description=extra.Description, Icon=extra.Icon, Order=extra.Order, Hidden=extra.Hidden,
                Match=extra.Match, Requirements=extra.Requirements, Prerequisites=extra.Prerequisites,
                Gold=extra.Gold, ItemId=extra.ItemId, Quantity=extra.Quantity, Enabled=false
            });
        return change with { Before=JsonSerializer.SerializeToElement(published,Json),
            After=JsonSerializer.SerializeToElement(Award.Validate(original),Json) };
    }

    private static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static IResult Denied() => Results.Json(new {error="world_access_required",
        message="Get a fresh publishing code under Editor snapshot. Check Publish world content in Roles."},statusCode:403);

    private static async Task<IResult> Issue(HttpContext context, IrlmmoDbContext db,TimeProvider clock,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="no-store";
        if(!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier),out var user) ||
            !await Allowed(db,user,ct))return Denied();
        if(!await ModerationAdminEndpoints.VerifyDungeonAdmin(context.User,db,clock,ct))
            return Results.Json(new {error="fresh_mfa_required",message="Verify MFA before issuing a code."},statusCode:403);
        await Gate.WaitAsync(ct);
        try
        {
            var now=clock.GetUtcNow();
            foreach(var pair in Sessions)
                if(pair.Value.User==user || pair.Value.Until<=now)Sessions.TryRemove(pair.Key,out _);
            var key=Secret();
            Sessions[key]=new(user,now.AddMinutes(10));
            return Results.Ok(new {key});
        }
        finally { Gate.Release(); }
    }

    private static async Task<IResult> Handle(HttpContext context,IrlmmoDbContext db,TimeProvider clock,
        ILoggerFactory logs,CancellationToken ct)
    {
        context.Response.Headers.CacheControl="no-store";
        var request=context.Request;
        var key=request.Headers["X-World-Key"].ToString();
        if(key.Length!=64 || !Sessions.ContainsKey(key))return Denied();
        if(request.ContentLength is not (>0 and <=Limit) || !request.HasJsonContentType())
            return Results.BadRequest(new {message="Send at most 4 MiB of world changes per review."});
        if(!await Gate.WaitAsync(0,ct))return Results.Conflict(new {message="Another world review is running. Try again."});
        try
        {
            if(!Sessions.TryGetValue(key,out var session) || session.Until<=clock.GetUtcNow())return Denied();
            var input=await request.ReadFromJsonAsync<WorldRequest>(ct) ?? throw new InvalidDataException("Empty review.");
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            if(!await Allowed(db,session.User,ct))return Denied();
            if(input.Action=="history")
            {
                var history=await db.Database.SqlQueryRaw<Entry>("""
                    SELECT number AS "Number", note AS "Note", actor AS "Actor", published AS "Published",
                        count_fields AS "Count", reverts AS "Reverts", '' AS "Payload", '' AS "Overrides"
                    FROM editor_world_releases ORDER BY number DESC LIMIT 25
                    """).ToListAsync(ct);
                return Results.Ok(history.Select(r=>new WorldHistory(r.Number,r.Note,r.Actor,r.Published,r.Count,r.Reverts)));
            }
            var head=(await db.Database.SqlQueryRaw<Entry>(HeadSql).ToListAsync(ct)).SingleOrDefault();
            if((head?.Number??0)!=loaded)
                return Results.Conflict(new {message="The active catalogue changed on another API instance. Reload the API before publishing."});
            if(input.Action=="snapshot")
                return Results.Bytes(await EditorSnapshotEndpoints.ReadAsync(db,null,ct),"application/json");
            var rows=new List<object>();
            var snapshot=await EditorSnapshotEndpoints.ReadAsync(db,rows,ct);
            using var live=JsonDocument.Parse(snapshot);
            var revision=live.RootElement.GetProperty("revision").GetString()!;
            WorldEdit[] changes;
            string note;
            long? undo=null;
            bool commit=input.Action=="publish";
            if(commit)
            {
                var pending=session.Pending;
                if(pending==null || input.Ticket!=pending.Ticket || pending.Revision!=revision)
                    throw new InvalidDataException("The review expired or the live world changed. Refresh and review again.");
                session.Pending=null;
                changes=pending.Changes;
                note=pending.Note;
                undo=session.Reverts;
            }
            else if(input.Action=="rollback" && head!=null)
            {
                changes=JsonSerializer.Deserialize<WorldEdit[]>(head.Payload,Json)!.Select(Reverse).ToArray();
                note="Revert world release "+head.Number;
                undo=head.Number;
            }
            else if(input.Action=="preview")
            {
                if(revision!=input.Revision)throw new InvalidDataException("The world changed. Connect to server to merge the current snapshot, then review again.");
                changes=input.Changes ?? [];
                note=input.Note?.Trim()??"";
                if(note.Length is <1 or >240 || note.Any(char.IsControl))
                    throw new InvalidDataException("Enter a single release note of 1–240 characters.");
            }
            else throw new InvalidDataException("Unknown action or no release to roll back.");

            var next=head==null ? new PublishedWorld() : JsonSerializer.Deserialize<PublishedWorld>(head.Overrides,Json)!;
            var plan=new WorldMutation(rows,next,session.User);
            var bosses=live.RootElement.GetProperty("enemies").EnumerateArray()
                .Where(r=>!string.IsNullOrEmpty(r.GetProperty("encounterKey").GetString()))
                .Select(r=>r.GetProperty("id").GetString()).ToHashSet();
            if(changes.Any(c=>c?.Kind=="enemy" && bosses.Contains(c.Id)))
                throw new InvalidDataException("Raid bosses use dedicated combat and reward profiles. Use Individual exports.");
            plan.Apply(changes);
            if(!commit)
            {
                session.Reverts=undo;
                session.Pending=new(Secret(),revision,changes,note);
                return Results.Ok(session.Pending);
            }
            if(session.Until<=clock.GetUtcNow())return Denied();
            await db.SaveChangesAsync(ct);
            if(plan.Inserts.Count!=0)
            {
                db.AddRange(plan.Inserts);
                await db.SaveChangesAsync(ct);
            }
            var payload=JsonSerializer.Serialize(changes,Json);
            var state=JsonSerializer.Serialize(next,Json);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO editor_world_releases(actor,note,count_fields,reverts,payload,overrides)
                VALUES({session.User},{note},{changes.Length},{undo},{payload},{state})
                """,ct);
            var receipt=(await db.Database.SqlQueryRaw<Entry>(HeadSql).ToListAsync(ct)).Single();
            await tx.CommitAsync(ct);
            next.Activate();
            Interlocked.Exchange(ref loaded,receipt.Number);
            return Results.Ok(new WorldHistory(receipt.Number,note,session.User,receipt.Published,changes.Length,undo));
        }
        catch(InvalidDataException ex) { return Results.Conflict(new {message=ex.Message}); }
        catch(JsonException) { return Results.BadRequest(new {message="Invalid field format. Check IDs, text and numbers."}); }
        catch(Exception ex) when(ex is not OperationCanceledException)
        {
            logs.CreateLogger("WorldPublishing").LogError(ex,"World release operation failed");
            return Results.Conflict(new {message="Could not confirm the operation. Check release history and the API log before retrying."});
        }
        finally { Gate.Release(); }
    }
}

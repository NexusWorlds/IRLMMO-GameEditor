using IRLMMO.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static partial class DungeonReleases
{
    // Return only authored archives, never the player's reduced layout or a procedural instance.
    static async Task<IResult> Download(HttpRequest request, IrlmmoDbContext db, CancellationToken ct)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        string auth = request.Headers.Authorization.ToString();
        if (!auth.StartsWith("Bearer ", StringComparison.Ordinal) ||
            (!Keys.TryGetValue(auth[7..],out var session) && !WorkspaceDownloads.TryGetValue(auth[7..],out session)) || session.Until <= DateTimeOffset.UtcNow ||
            await For(db,session.User,ct) != Access.Manage)
            return Results.StatusCode(403);
        var id = request.Query["id"].ToString();
        var revision = request.Query["revision"].ToString();
        var maps = PublishedDungeonCatalog.All;
        if (id.Length == 0 && revision.Length == 0)
            return Results.Ok(maps.Where(d => d.Revision.Length == 64).Select(d => new {
                d.Id, d.Layout.Map.Name, d.Stage, d.Revision,
                routes = d.Layout.Map.Objects.Where(o=>o.Passage?.ToMap != null)
                    .Select(o=>new {to=o.Passage!.ToMap, o.Cell.X, o.Cell.Y,
                        edge=o.Cell.X==0 || o.Cell.Y==0 || o.Cell.X==d.Layout.Map.Width-1 || o.Cell.Y==d.Layout.Map.Height-1}),
                hostiles=d.Layout.Map.Objects.Count(o=>o.IsHostileEnemy),
                selectable=d.Layout.Map.Objects.Count(o=>o.IsHostileEnemy && o.Interactable)
            }).ToArray());
        if (id.Length == 0 || revision.Length != 64 ||
            !maps.Any(d=>d.Id==id && d.Revision==revision)) return Results.StatusCode(409);
        var bytes = await db.Database.SqlQuery<byte[]>($"""
            SELECT archive AS "Value" FROM authored_dungeon_current WHERE id={id} AND revision={revision}
            """).SingleOrDefaultAsync(ct);
        // Some legacy maps ship inside the API and have never been replaced through the portal.
        if (bytes is null) {
            var assembly=typeof(PublishedDungeonCatalog).Assembly;
            foreach(var resource in assembly.GetManifestResourceNames().Where(n=>
                n.StartsWith("IRLMMO.Api.PublishedDungeons.",StringComparison.Ordinal) && n.EndsWith(".zip",StringComparison.Ordinal))) {
                using var file=assembly.GetManifestResourceStream(resource)!;
                if(file.Length>PublishedDungeonCatalog.Limit)continue;
                var hash=Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(file,ct));
                if(hash!=revision)continue;
                using var original=assembly.GetManifestResourceStream(resource)!;
                bytes=new byte[checked((int)original.Length)];
                await original.ReadExactlyAsync(bytes,ct);
                break;
            }
        }
        if (bytes is null || bytes.Length > PublishedDungeonCatalog.Limit) return Results.StatusCode(409);
        return Results.File(bytes, "application/zip");
    }
}
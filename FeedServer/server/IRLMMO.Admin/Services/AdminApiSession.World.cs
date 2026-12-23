using IRLMMO.Admin.Models;

namespace IRLMMO.Admin.Services;

public sealed partial class AdminApiSession
{
    public Task<AdminApiResult<DungeonKey>> PackCodeAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonKey>(context,HttpMethod.Post,"/admin/editor/pack-key",new {},ct);

    public Task<AdminApiResult<DungeonKey>> WorldCodeAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonKey>(context,HttpMethod.Post,"/admin/editor/world-key",new {},ct);
}

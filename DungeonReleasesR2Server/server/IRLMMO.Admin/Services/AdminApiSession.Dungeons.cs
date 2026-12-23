using IRLMMO.Admin.Models;
namespace IRLMMO.Admin.Services;

public sealed record DungeonOptions(bool Manage);
public sealed record DungeonKey(string Key);

public sealed partial class AdminApiSession
{
    public Task<AdminApiResult<DungeonOptions>> DungeonOptionsAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonOptions>(context,HttpMethod.Get,"/admin/dungeon-releases",null,ct);
    public Task<AdminApiResult<DungeonKey>> DungeonKeyAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonKey>(context,HttpMethod.Post,"/admin/dungeon-releases/key",new {},ct);
}

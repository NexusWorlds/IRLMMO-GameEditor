using IRLMMO.Admin.Models;
namespace IRLMMO.Admin.Services;

public sealed record DungeonRole(Guid Id,string Name,bool Test,bool Manage);
public sealed record DungeonOptions(bool Owner,bool Manage,DungeonRole[] Roles);
public sealed record DungeonKey(string Key);

public sealed partial class AdminApiSession
{
    public Task<AdminApiResult<DungeonOptions>> DungeonOptionsAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonOptions>(context,HttpMethod.Get,"/admin/dungeon-releases",null,ct);
    public Task<AdminApiResult<DungeonKey>> DungeonKeyAsync(HttpContext context,CancellationToken ct) =>
        SendAsync<DungeonKey>(context,HttpMethod.Post,"/admin/dungeon-releases/key",new {},ct);
    public Task<AdminApiResult<System.Text.Json.JsonElement>> DungeonPermissionAsync(HttpContext context,Guid roleId,bool test,bool manage,CancellationToken ct) =>
        SendAsync<System.Text.Json.JsonElement>(context,HttpMethod.Post,"/admin/dungeon-releases/permissions",new {roleId,test,manage},ct);
}

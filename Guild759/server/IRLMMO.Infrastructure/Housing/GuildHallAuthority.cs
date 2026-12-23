using IRLMMO.Core.Entities;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Housing;

internal static class GuildHallAuthority
{
    // Guild halls share a primary key with their guild. An instance id is never a grant of access.
    internal static async Task<GuildHallAccess?> ResolveAsync(
        IrlmmoDbContext db, Guid guildId, Guid userId, Guid characterId, CancellationToken ct)
    {
        var current = await (from member in db.GuildMembers.AsNoTracking()
            join guild in db.Guilds.AsNoTracking() on member.GuildId equals guild.Id
            where member.GuildId == guildId && member.UserId == userId && member.CharacterId == characterId
            select new { Guild = guild, Member = member }).SingleOrDefaultAsync(ct);
        if (current==null) return null;
        var access=GuildBankPolicy.For(current.Guild,current.Member);
        if(access!=null || current.Guild.Status!=GuildStatus.Active || GuildBankPolicy.Unlocked(current.Guild)
           || !GuildBankPolicy.Known(current.Member.Role) || !GuildRaid.CourtyardOpen())return access;
        return new GuildHallAccess(false,false,false,false,new GuildBankRules("owner","owner","owner",1));
    }

    internal static async Task<bool> MayStayAsync(IrlmmoDbContext db, HomeInstanceEntity instance,
        HomeOccupantEntity occupant, CancellationToken ct)
    {
        if (instance.ActiveFloorPlanDefinitionKey == TavernPlan.Key)
            return TavernAuthority.IsSeat(instance, occupant);

        return instance.ActiveFloorPlanDefinitionKey != GuildHallPlan.Key ||
            (occupant.HomeId == instance.HomeId && occupant.JoinAuthority == HomeJoinAuthority.Guild &&
             await ResolveAsync(db, instance.HomeId, occupant.UserId, occupant.CharacterId, ct) is not null);
    }

    internal static async Task DepartedAsync(IrlmmoDbContext db, HomeInstanceEntity instance,
        HomeOccupantEntity occupant, DateTimeOffset now, CancellationToken ct)
    {
        if (instance.ActiveFloorPlanDefinitionKey == TavernPlan.Key)
        {
            await TavernAuthority.CloseIfEmptyAsync(db, instance, occupant.Id, now, ct);
            return;
        }
        if (instance.ActiveFloorPlanDefinitionKey != GuildHallPlan.Key) return;
        var lease = await db.HomeEditorLeases.SingleOrDefaultAsync(l => l.InstanceId == instance.Id &&
            l.CharacterId == occupant.CharacterId && l.State == HomeEditorLeaseState.Active, ct);
        if (lease is not null)
        {
            lease.State = HomeEditorLeaseState.Released;
            lease.ReleasedAt = now;
            lease.ReleaseReason = "guild_hall_departure";
            lease.RowVersion++;
        }
        if (await db.HomeOccupants.AnyAsync(o => o.InstanceId == instance.Id && o.Id != occupant.Id && o.LeftAt == null, ct))
            return;
        instance.State = HomeInstanceStatus.Closed;
        instance.ClosedAt = now;
        instance.CloseReason = "guild_hall_empty";
        instance.LastHeartbeatAt = now;
        instance.RowVersion++;
    }

    internal static async Task<GuildHallAccess?> InsideAsync(IrlmmoDbContext db,
        AuthenticatedCharacterContext context, Guid instanceId, CancellationToken ct)
    {
        var membership = await (from occupant in db.HomeOccupants.AsNoTracking()
            join instance in db.HomeInstances.AsNoTracking() on occupant.InstanceId equals instance.Id
            where instance.Id == instanceId && instance.State == HomeInstanceStatus.Open &&
                instance.ActiveFloorPlanDefinitionKey == GuildHallPlan.Key && occupant.HomeId == instance.HomeId &&
                occupant.JoinAuthority == HomeJoinAuthority.Guild && occupant.UserId == context.UserId &&
                occupant.CharacterId == context.Character.Id && occupant.SessionId == context.SessionId &&
                occupant.LeftAt == null
            select new { instance.HomeId }).SingleOrDefaultAsync(ct);
        return membership is null ? null :
            await ResolveAsync(db, membership.HomeId, context.UserId, context.Character.Id, ct);
    }
}

public sealed partial class HomeAuthorityService
{
    public Task<GuildHallAccess?> GuildAccessAsync(
        AuthenticatedCharacterContext context, Guid instanceId, CancellationToken ct) =>
        GuildHallAuthority.InsideAsync(db, context, instanceId, ct);

    public Task<HomeOperationResult<GuildHallAccess>> SetGuildBankAccessAsync(
        AuthenticatedCharacterContext context, Guid instanceId, GuildBankRules rules, CancellationToken ct) =>
        executor.ExecuteAsync("guild_bank_permissions", async token =>
        {
            var access = await GuildAccessAsync(context, instanceId, token);
            if (access?.CanManage != true)
                return HomeOperationResult<GuildHallAccess>.Rejected("guild_officer_required",
                    "Only the guild leader and officers can manage bank access.", 403);
            if (!rules.Valid())
                return HomeOperationResult<GuildHallAccess>.Rejected("guild_bank_rules_invalid",
                    "Deposit and withdrawal ranks must also be able to view the bank.", 400);
            var member = await db.GuildMembers.AsNoTracking().SingleAsync(
                m => m.CharacterId == context.Character.Id && m.UserId == context.UserId, token);
            var guild = await db.Guilds.SingleAsync(g => g.Id == member.GuildId, token);
            if (guild.BankAccessRevision != rules.Revision)
                return HomeOperationResult<GuildHallAccess>.Rejected("guild_bank_access_changed",
                    "Bank permissions have changed. Reopen Bank Access to review them.", 409);
            guild.BankViewRole = rules.View;
            guild.BankDepositRole = rules.Deposit;
            guild.BankWithdrawRole = rules.Withdraw;
            guild.BankAccessRevision++;
            guild.UpdatedAt = timeProvider.GetUtcNow();
            var logged = GuildVaultLog.Permissions(guild.Id, context.Character, access.Rules, rules, guild.UpdatedAt);
            if (logged is not null) db.GuildVaultLogEntries.Add(logged);
            return HomeOperationResult<GuildHallAccess>.Accepted(GuildBankPolicy.For(guild, member)!);
        }, ct);
}

using IRLMMO.Core.Entities;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Housing;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Chat;

internal readonly record struct HomeChatScope(bool Indoors, Guid? InstanceId)
{
    // A GPS snapshot can outlive the transition indoors. Never fall back to it for a
    // different session or a former guild member waiting for their departure to finish.
    internal static async Task<HomeChatScope> ResolveAsync(IrlmmoDbContext db, Guid userId,
        Guid characterId, Guid sessionId, CancellationToken ct)
    {
        var rooms=await DungeonChatScope.Read([characterId],ct);
        if(rooms.TryGetValue(characterId,out var seat))
            return new(true,seat.Matches(userId,sessionId)?seat.Room:null);
        var current = await (from occupant in db.HomeOccupants.AsNoTracking()
            join instance in db.HomeInstances.AsNoTracking() on occupant.InstanceId equals instance.Id
            where occupant.CharacterId == characterId && occupant.LeftAt == null && instance.ClosedAt == null
                && (occupant.ConnectionState == "connected" || occupant.ConnectionState == "pending"
                    || occupant.ConnectionState == "reconnecting")
            select new { Occupant = occupant, Instance = instance }).FirstOrDefaultAsync(ct);
        if (current is null) return new(false, null);
        var active = current.Instance.State is (HomeInstanceStatus.Open or HomeInstanceStatus.OwnerReconnect) &&
            current.Occupant.UserId == userId && current.Occupant.SessionId == sessionId &&
            current.Occupant.HomeId == current.Instance.HomeId &&
            await GuildHallAuthority.MayStayAsync(db, current.Instance, current.Occupant, ct);
        return new(true, active ? current.Instance.Id : null);
    }

    // Resolve a whole delivery batch before per-recipient safety checks. A busy hall
    // should not need to look up the same instance and guild for each connection.
    internal static async Task<Func<Guid, Guid, Guid, bool>> DeliveryFilterAsync(
        IrlmmoDbContext db, string channelKey, Guid[] subscribers, CancellationToken ct)
    {
        var rooms=await DungeonChatScope.Read(subscribers,ct);
        if (!channelKey.StartsWith("home:", StringComparison.Ordinal))
        {
            var indoors = await (from o in db.HomeOccupants.AsNoTracking()
                join i in db.HomeInstances.AsNoTracking() on o.InstanceId equals i.Id
                where subscribers.Contains(o.CharacterId) && o.LeftAt == null && i.ClosedAt == null &&
                    (o.ConnectionState == HomeOccupantConnectionState.Connected ||
                     o.ConnectionState == HomeOccupantConnectionState.Pending ||
                     o.ConnectionState == HomeOccupantConnectionState.Reconnecting)
                select o.CharacterId).ToListAsync(ct);
            var excluded = indoors.ToHashSet();
            return (_, characterId, _) => !rooms.ContainsKey(characterId)&&!excluded.Contains(characterId);
        }

        if (!Guid.TryParseExact(channelKey[5..], "D", out var id)) return (_, _, _) => false;
        if(rooms.Values.Any(s=>s.Room==id))
            return (user,character,session)=>DungeonChatScope.Accept(rooms,id,user,character,session);
        var instance = await db.HomeInstances.AsNoTracking().SingleOrDefaultAsync(i =>
            i.Id == id && i.ClosedAt == null, ct);
        if (instance is null || instance.State is not (HomeInstanceStatus.Open or HomeInstanceStatus.OwnerReconnect))
            return (_, _, _) => false;
        var occupants = await db.HomeOccupants.AsNoTracking()
            .Where(o => o.InstanceId == id && o.HomeId == instance.HomeId && o.LeftAt == null &&
                (o.ConnectionState == HomeOccupantConnectionState.Connected ||
                 o.ConnectionState == HomeOccupantConnectionState.Pending ||
                 o.ConnectionState == HomeOccupantConnectionState.Reconnecting))
            .ToListAsync(ct);
        if (instance.ActiveFloorPlanDefinitionKey == GuildHallPlan.Key)
        {
            var guild = await db.Guilds.AsNoTracking().SingleOrDefaultAsync(g => g.Id == instance.HomeId, ct);
            if (guild is null || !GuildBankPolicy.Unlocked(guild)) return (_, _, _) => false;
            var roster = await db.GuildMembers.AsNoTracking().Where(m => m.GuildId == guild.Id).ToListAsync(ct);
            var members = roster.Where(m => GuildBankPolicy.For(guild, m) is not null)
                .Select(m => (m.UserId, m.CharacterId)).ToHashSet();
            occupants.RemoveAll(o => o.JoinAuthority != HomeJoinAuthority.Guild || !members.Contains((o.UserId, o.CharacterId)));
        }
        var allowed = occupants.Select(o => (o.UserId, o.CharacterId, o.SessionId)).ToHashSet();
        return (userId, characterId, sessionId) => !rooms.ContainsKey(characterId)&&allowed.Contains((userId, characterId, sessionId));
    }
}

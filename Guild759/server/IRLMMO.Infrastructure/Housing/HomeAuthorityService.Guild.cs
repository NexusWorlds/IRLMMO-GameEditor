using IRLMMO.Core.Entities;
using IRLMMO.Core.Guilds;
using IRLMMO.Core.Housing;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Infrastructure.Housing;

public sealed partial class HomeAuthorityService
{
    public async Task<HomeOperationResult<HomeInstanceView>> EnterGuildHallAsync(
        AuthenticatedCharacterContext context, CancellationToken cancellationToken, bool festivalGuest=false)
    {
        var characterId = context.Character.Id;
        var presence = await presenceStore.GetPresenceAsync(characterId.ToString("D"), cancellationToken);
        Guid? closedHome = null;
        var outcome = await executor.ExecuteAsync("enter_guild_hall", async ct =>
        {
            closedHome = null;
            var member = await db.GuildMembers.AsNoTracking().SingleOrDefaultAsync(
                m => m.UserId == context.UserId && m.CharacterId == characterId, ct);
            if (member is null)
                return Denied("guild_required", "Join a guild to enter its hall.", 403);
            await rowLocks.LockGuildAsync(member.GuildId, ct);
            var guild = await db.Guilds.AsNoTracking().SingleOrDefaultAsync(g => g.Id == member.GuildId, ct);
            if (guild is null || guild.Status != GuildStatus.Active)
                return Denied("guild_not_active", "This guild is not active.", 403);
            if (GuildBankPolicy.For(guild, member) is null && !(festivalGuest && !GuildBankPolicy.Unlocked(guild) && GuildBankPolicy.Known(member.Role)))
                return Denied("guild_housing_locked",
                    $"Guild housing unlocks at guild level {GuildProgressionPolicy.GuildHousingUnlockLevel}.", 403);

            var now = timeProvider.GetUtcNow();
            await LockSocialTravelAsync(characterId, guild.Id, ct);
            var world = await EnsureWorldStateAsync(characterId, now, ct);
            var source = await ResolveSocialTravelOriginAsync(context, world, "enter your Guild Hall", ct, guild.Id);
            if (!source.Success) return Denied(source.ErrorCode!, source.Message!, source.StatusCode);
            var origin = source.Value!;
            var instance = await db.HomeInstances.SingleOrDefaultAsync(i => i.HomeId == guild.Id &&
                i.ActiveFloorPlanDefinitionKey == GuildHallPlan.Key && i.ClosedAt == null, ct);
            if (origin.Occupant is { } existing && instance is not null && existing.InstanceId == instance.Id)
            {
                if (instance.State != HomeInstanceStatus.Open)
                    return Denied("guild_hall_closing", "The hall is closing. Try again shortly.");
                if (existing.SessionId == context.SessionId && existing.ConnectionState == HomeOccupantConnectionState.Connected)
                    return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, existing));
                existing.SessionId = context.SessionId;
                existing.ConnectionState = HomeOccupantConnectionState.Pending;
                existing.JoinedAt = now;
                existing.DisconnectedAt = null;
                existing.ReconnectExpiresAt = null;
                existing.RowVersion++;
                return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, existing));
            }

            if (await HasActiveTradeAsync(context.UserId, now, ct))
                return Denied("home_entry_blocked_by_trade", "Finish or cancel the active trade first.");

            var home = await starterProvisioner.EnsureGuildHallAsync(guild, ct);
            if (instance is null)
            {
                // The original opener is recorded for historical FKs only. All occupants are peers.
                instance = new HomeInstanceEntity
                {
                    Id = Guid.NewGuid(), HomeId = home.Id, OwnerUserId = home.UserId,
                    OwnerCharacterId = characterId, OwnerSessionId = context.SessionId,
                    ActiveFloorPlanDefinitionKey = GuildHallPlan.Key, ActiveLayoutProfileId = home.ActiveLayoutProfileId,
                    LayoutRevision = await db.HomeLayoutProfiles.Where(l => l.Id == home.ActiveLayoutProfileId)
                        .Select(l => l.LayoutRevision).SingleAsync(ct),
                    State = HomeInstanceStatus.Open, OpenedAt = now, LastHeartbeatAt = now
                };
                db.HomeInstances.Add(instance);
            }
            if (instance.State != HomeInstanceStatus.Open)
                return Denied("guild_hall_closing", "The hall is closing. Try again shortly.");
            var occupants = await db.HomeOccupants.AsNoTracking()
                .Where(o => o.InstanceId == instance.Id && o.LeftAt == null)
                .Select(o => new { o.ZoneKey, o.PositionXCm, o.PositionYCm }).ToListAsync(ct);
            if (occupants.Count >= home.MaximumOccupants)
                return Denied("guild_hall_full", "The Guild Hall is at capacity.");

            var occupant = await db.HomeOccupants.SingleOrDefaultAsync(o =>
                o.InstanceId == instance.Id && o.CharacterId == characterId, ct);
            closedHome = await ReleaseSocialTravelOriginAsync(origin, "entered_guild_hall", now, ct);
            if (occupant is null)
            {
                occupant = new HomeOccupantEntity
                {
                    Id = Guid.NewGuid(), InstanceId = instance.Id, HomeId = guild.Id,
                    UserId = context.UserId, CharacterId = characterId
                };
                db.HomeOccupants.Add(occupant);
            }
            var yard = HomeZoneCatalog.Find(GuildHallPlan.Key, GuildHallPlan.Yard)!;
            var spawn = yard.GuestEntrySpawns.FirstOrDefault(s => !occupants.Any(o =>
                o.ZoneKey == yard.ZoneKey && Math.Abs(o.PositionXCm - s.PositionXCm) < 60 &&
                Math.Abs(o.PositionYCm - s.PositionYCm) < 60)) ?? yard.OwnerEntrySpawn;
            occupant.SessionId = context.SessionId;
            occupant.Role = HomeOccupantRole.Guest;
            occupant.JoinAuthority = HomeJoinAuthority.Guild;
            occupant.ConnectionState = HomeOccupantConnectionState.Pending;
            occupant.ZoneKey = yard.ZoneKey;
            occupant.FloorId = yard.Geometry.FloorId;
            occupant.ZoneRevision++;
            occupant.PositionXCm = spawn.PositionXCm;
            occupant.PositionYCm = spawn.PositionYCm;
            occupant.FacingDegrees = spawn.FacingDegrees;
            occupant.MovementSequence = 0;
            occupant.JoinedAt = now;
            occupant.LeftAt = occupant.LastMovementAt = occupant.DisconnectedAt = occupant.LastConnectedAt = null;
            occupant.LeaveReason = null;
            occupant.ReconnectExpiresAt = null;
            occupant.RowVersion++;
            occupant.StateVersion++;
            instance.LastHeartbeatAt = now;
            instance.RowVersion++;
            ApplySocialTravelArrival(occupant, world, origin, presence, now);
            return HomeOperationResult<HomeInstanceView>.Accepted(ToInstanceView(instance, occupant));
        }, cancellationToken);

        if (outcome.Success) await PublishSocialTravelAsync(characterId, closedHome, cancellationToken);
        return outcome;

        static HomeOperationResult<HomeInstanceView> Denied(string code, string message, int status = 409) =>
            HomeOperationResult<HomeInstanceView>.Rejected(code, message, status);
    }
}

using System.Text.Json;
using IRLMMO.Core.Chat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Guilds;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using IRLMMO.Infrastructure.Housing;
using IRLMMO.Infrastructure.Social;
using IRLMMO.Infrastructure.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IRLMMO.Infrastructure.Chat;

public sealed class PublicChatService(
    IrlmmoDbContext db,
    ICharacterPresenceStore presenceStore,
    SocialProfileProvisioner profileProvisioner,
    SocialSafetyService socialSafety,
    ChatTextSafetyService textSafety,
    IChatRegionResolver regionResolver,
    IChatConnectionDirectory connectionDirectory,
    IChatRealtimeNotifier realtimeNotifier,
    IOptions<ChatOptions> options,
    TimeProvider timeProvider)
{
    private readonly ChatOptions _options = options.Value;

    public async Task<ChatCapabilitiesView> GetCapabilitiesAsync(AuthenticatedCharacterContext context, CancellationToken cancellationToken = default)
    {
        var profile = await profileProvisioner.GetOrCreateAsync(context.UserId, cancellationToken);
        var party = await db.PartyMembers.AsNoTracking().AnyAsync(item => item.CharacterId == context.Character.Id, cancellationToken);
        var guild = await (from member in db.GuildMembers.AsNoTracking()
                           join item in db.Guilds.AsNoTracking() on member.GuildId equals item.Id
                           where member.CharacterId == context.Character.Id && item.Status != GuildStatus.Disbanded
                           select member.GuildId).AnyAsync(cancellationToken);
        var (indoors, homeInstanceId) = await HomeChatScope.ResolveAsync(db, context.UserId,
            context.Character.Id, context.SessionId, cancellationToken);
        var presence = indoors ? null : await ActivePresenceAsync(context.Character.Id, cancellationToken);
        return new ChatCapabilitiesView(
            party,
            (presence is not null || homeInstanceId.HasValue) && !string.Equals(profile.NearbyVisibility, "hidden", StringComparison.Ordinal),
            presence is not null,
            _options.GlobalEnabled && profile.GlobalChatEnabled,
            profile.GlobalChatEnabled,
            guild,
            true,
            "Regional",
            timeProvider.GetUtcNow(),
            indoors && await TavernAuthority.InsideAsync(db, context, cancellationToken));
    }

    public async Task<ChatOperationResult<PublicChatMessageView>> SendAsync(
        AuthenticatedCharacterContext context,
        string? channel,
        Guid clientMessageId,
        string? text,
        CancellationToken cancellationToken = default)
    {
        var normalizedChannel = ChatPolicy.NormalizeChannel(channel);
        if (!ChatChannel.PublicSendable.Contains(normalizedChannel))
            return ChatOperationResult<PublicChatMessageView>.Rejected("chat_channel_not_sendable", "Choose Local, Regional, Global, Guild, or Tavern chat.", 400);
        if (normalizedChannel == ChatChannel.Tavern && !await TavernAuthority.InsideAsync(db, context, cancellationToken))
            return ChatOperationResult<PublicChatMessageView>.Rejected("tavern_chat_requires_entry", "Enter the Tavern to use this channel.", 403);
        if (await socialSafety.HasActiveEnforcementAsync(context.UserId, "chat_restriction", "temporary_suspension", "account_ban"))
            return ChatOperationResult<PublicChatMessageView>.Rejected("chat_restricted", "Chat is not currently available for this account.", 403);

        var existing = await db.ChatMessages.AsNoTracking().FirstOrDefaultAsync(item =>
            item.SenderUserId == context.UserId && item.ClientMessageId == clientMessageId, cancellationToken);
        if (existing is not null)
        {
            if (existing.ChannelType != normalizedChannel || existing.PrivateConversationId.HasValue)
                return ChatOperationResult<PublicChatMessageView>.Rejected("chat_client_message_id_conflict", "That client message ID is already in use.", 409);
            return ChatOperationResult<PublicChatMessageView>.Accepted(ToView(existing));
        }

        string normalized;
        try { normalized = ChatPolicy.NormalizeMessage(text); }
        catch (ArgumentException exception) { return ChatOperationResult<PublicChatMessageView>.Rejected("chat_text_invalid", exception.Message, 400); }
        var safetyResult = textSafety.Validate(normalized);
        if (!safetyResult.Success) return ChatOperationResult<PublicChatMessageView>.Rejected(safetyResult.ErrorCode!, safetyResult.Message!, safetyResult.StatusCode);

        var profile = await profileProvisioner.GetOrCreateAsync(context.UserId, cancellationToken);
        CharacterPresenceSnapshot? presence = null;
        Guid? homeInstanceId = null;
        Guid? guildId = null;
        if (normalizedChannel == ChatChannel.Guild)
        {
            guildId = await ResolveActiveGuildIdAsync(context.Character.Id, cancellationToken);
            if (!guildId.HasValue)
                return ChatOperationResult<PublicChatMessageView>.Rejected("guild_membership_required", "Current Guild membership is required for Guild chat.", 403);
        }
        else if (normalizedChannel is ChatChannel.Global or ChatChannel.Tavern)
        {
            // Global and Tavern chat use shared channels without an outdoor location.
        }
        else
        {
            var scope = await HomeChatScope.ResolveAsync(db, context.UserId, context.Character.Id,
                context.SessionId, cancellationToken);
            if (normalizedChannel == ChatChannel.Local) homeInstanceId = scope.InstanceId;
            if (!scope.Indoors) presence = await ActivePresenceAsync(context.Character.Id, cancellationToken);
            if (presence is null && !homeInstanceId.HasValue)
                return ChatOperationResult<PublicChatMessageView>.Rejected("chat_presence_required", "Current live world or Home presence is required for this channel.", 409);
        }

        if (normalizedChannel == ChatChannel.Local && string.Equals(profile.NearbyVisibility, "hidden", StringComparison.Ordinal))
            return ChatOperationResult<PublicChatMessageView>.Rejected("local_chat_hidden", "Local chat is unavailable while nearby visibility is hidden.", 403);
        if (normalizedChannel == ChatChannel.Global && (!_options.GlobalEnabled || !profile.GlobalChatEnabled))
            return ChatOperationResult<PublicChatMessageView>.Rejected("global_chat_not_enabled", "Global chat must be enabled by the server and opted in by the account.", 403);

        var now = timeProvider.GetUtcNow();
        var limitResult = await EnforceRateLimitsAsync(context.UserId, normalizedChannel, normalized, now, cancellationToken);
        if (limitResult is not null) return ChatOperationResult<PublicChatMessageView>.Rejected(limitResult.Value.Code, limitResult.Value.Message, 429);

        var region = presence is null ? null : regionResolver.Resolve(presence.Latitude, presence.Longitude);
        var localAnchor = presence is null ? ((int X, int Y)?)null : regionResolver.ResolveLocalAnchor(presence.Latitude, presence.Longitude);
        string? festivalTitle=null;
        if(FestivalJournal.Ready&&db.Database.IsRelational()){
            if(normalized.Equals("!title",StringComparison.OrdinalIgnoreCase)||normalized.StartsWith("!title ",StringComparison.OrdinalIgnoreCase)){
                var feedback=await FestivalJournal.SelectTitle(db,context.Character.Id,normalized[6..].Trim(),cancellationToken);
                // Return privately to this sender. Never relay title commands to the channel.
                return ChatOperationResult<PublicChatMessageView>.Accepted(ToView(new ChatMessageEntity{
                    Id=Guid.NewGuid(),ChannelType=normalizedChannel,SenderDisplayNameSnapshot="Titles",
                    Text=feedback,ClientMessageId=clientMessageId,CreatedAt=now,ExpiresAt=now.AddMinutes(5),Status=ChatMessageStatus.Visible
                }));
            }
            festivalTitle=await db.Database.SqlQuery<string>($"""
                SELECT title AS "Value" FROM festival_title_selection WHERE player={context.Character.Id}
                """).SingleOrDefaultAsync(cancellationToken);
        }
        var message = new ChatMessageEntity
        {
            Id = Guid.NewGuid(),
            ChannelType = normalizedChannel,
            ChannelKey = normalizedChannel switch
            {
                ChatChannel.Local when homeInstanceId.HasValue => $"home:{homeInstanceId.Value:D}",
                ChatChannel.Local => $"local:v1:{localAnchor!.Value.X}:{localAnchor.Value.Y}",
                ChatChannel.Regional => region!.Key,
                ChatChannel.Global => _options.GlobalShardKey,
                ChatChannel.Guild => $"guild:{guildId!.Value:D}",
                _ => normalizedChannel
            },
            SenderUserId = context.UserId,
            SenderCharacterId = context.Character.Id,
            SenderDisplayNameSnapshot = context.Character.Name,
            ClientMessageId = clientMessageId,
            Text = normalized,
            NormalizedHash = ChatPolicy.StableMessageHash(normalized),
            Status = ChatMessageStatus.Visible,
            LocalAnchorX = normalizedChannel == ChatChannel.Local && localAnchor.HasValue ? localAnchor.Value.X : null,
            LocalAnchorY = normalizedChannel == ChatChannel.Local && localAnchor.HasValue ? localAnchor.Value.Y : null,
            RegionKey = normalizedChannel == ChatChannel.Regional ? region!.Key : null,
            GlobalShardKey = normalizedChannel == ChatChannel.Global ? _options.GlobalShardKey : null,
            GuildId = guildId,
            CreatedAt = now,
            ExpiresAt = now + ChatPolicy.RetentionFor(normalizedChannel),
            MetadataJson = JsonSerializer.Serialize(new
            {
                schema = "generic-chat-v2",
                festivalTitle,
                exactLocationExposed = false,
                localScope = homeInstanceId.HasValue ? "home_instance" : normalizedChannel == ChatChannel.Local ? "outdoor_radius" : null
            })
        };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        var deliveries = await ResolveDeliveriesAsync(context, message, presence, cancellationToken);
        var view = ToView(message);
        await realtimeNotifier.PublishAsync(view, deliveries, cancellationToken);
        return ChatOperationResult<PublicChatMessageView>.Accepted(view);
    }

    public async Task<ChatOperationResult<IReadOnlyList<PublicChatMessageView>>> GetHistoryAsync(
        AuthenticatedCharacterContext context,
        string? channel,
        DateTimeOffset? before,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var normalizedChannel = ChatPolicy.NormalizeChannel(channel);
        if (!ChatChannel.GenericHistory.Contains(normalizedChannel))
            return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("chat_channel_invalid", "Choose a supported chat history channel.", 400);
        if (normalizedChannel == ChatChannel.Tavern && !await TavernAuthority.InsideAsync(db, context, cancellationToken))
            return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("tavern_chat_requires_entry", "Enter the Tavern to read this channel.", 403);
        var take = Math.Clamp(limit, 1, ChatPolicy.MaximumHistoryPage);
        var now = timeProvider.GetUtcNow();
        var cutoff = before ?? now + TimeSpan.FromSeconds(1);
        var profile = await profileProvisioner.GetOrCreateAsync(context.UserId, cancellationToken);
        CharacterPresenceSnapshot? presence = null;
        Guid? homeInstanceId = null;
        Guid? guildId = null;
        if (normalizedChannel == ChatChannel.Guild)
        {
            guildId = await ResolveActiveGuildIdAsync(context.Character.Id, cancellationToken);
            if (!guildId.HasValue)
                return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("guild_membership_required", "Current Guild membership is required for Guild history.", 403);
        }
        else if (normalizedChannel is ChatChannel.Global or ChatChannel.System or ChatChannel.Tavern)
        {
            // These shared feeds do not require an outdoor GPS presence.
        }
        else
        {
            var scope = await HomeChatScope.ResolveAsync(db, context.UserId, context.Character.Id,
                context.SessionId, cancellationToken);
            if (normalizedChannel == ChatChannel.Local) homeInstanceId = scope.InstanceId;
            if (!scope.Indoors) presence = await ActivePresenceAsync(context.Character.Id, cancellationToken);
            if (presence is null && !homeInstanceId.HasValue)
                return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("chat_presence_required", "Current live world or Home presence is required for this history.", 409);
        }

        if (normalizedChannel == ChatChannel.Local && string.Equals(profile.NearbyVisibility, "hidden", StringComparison.Ordinal))
            return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("local_chat_hidden", "Local chat is unavailable while nearby visibility is hidden.", 403);
        if (normalizedChannel == ChatChannel.Global && (!_options.GlobalEnabled || !profile.GlobalChatEnabled))
            return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Rejected("global_chat_not_enabled", "Global chat is not enabled.", 403);

        var query = db.ChatMessages.AsNoTracking().Where(item =>
            item.ChannelType == normalizedChannel && item.CreatedAt < cutoff && item.ExpiresAt > now);
        if (normalizedChannel == ChatChannel.Local && homeInstanceId.HasValue)
        {
            var homeChannelKey = $"home:{homeInstanceId.Value:D}";
            query = query.Where(item => item.ChannelKey == homeChannelKey);
        }
        else if (normalizedChannel == ChatChannel.Local)
        {
            var anchor = regionResolver.ResolveLocalAnchor(presence!.Latitude, presence.Longitude);
            var anchorRange = (int)Math.Ceiling(ChatPolicy.LocalRadiusMeters / Math.Max(1, _options.LocalAnchorSizeMeters));
            var radiusSquared = ChatPolicy.LocalRadiusMeters * ChatPolicy.LocalRadiusMeters;
            var anchorSize = Math.Max(1, _options.LocalAnchorSizeMeters);
            query = query.Where(item => item.LocalAnchorX >= anchor.X - anchorRange && item.LocalAnchorX <= anchor.X + anchorRange
                && item.LocalAnchorY >= anchor.Y - anchorRange && item.LocalAnchorY <= anchor.Y + anchorRange
                && (((item.LocalAnchorX!.Value - anchor.X) * anchorSize) * ((item.LocalAnchorX.Value - anchor.X) * anchorSize)
                    + ((item.LocalAnchorY!.Value - anchor.Y) * anchorSize) * ((item.LocalAnchorY.Value - anchor.Y) * anchorSize)) <= radiusSquared);
        }
        else if (normalizedChannel == ChatChannel.Regional)
        {
            var region = regionResolver.Resolve(presence!.Latitude, presence.Longitude);
            query = query.Where(item => item.RegionKey == region.Key);
        }
        else if (normalizedChannel == ChatChannel.Global)
        {
            query = query.Where(item => item.GlobalShardKey == _options.GlobalShardKey);
        }
        else if (normalizedChannel == ChatChannel.Guild)
        {
            query = query.Where(item => item.GuildId == guildId);
        }

        var rows = await query.OrderByDescending(item => item.CreatedAt).Take(take * 3).ToListAsync(cancellationToken);
        var visibleNewestFirst = new List<PublicChatMessageView>(take);
        foreach (var row in rows)
        {
            if (row.SenderUserId.HasValue && row.SenderUserId != context.UserId)
            {
                if (await socialSafety.IsBlockedEitherDirectionAsync(context.UserId, row.SenderUserId.Value, cancellationToken)) continue;
                if (await socialSafety.IsMutedByAsync(context.UserId, row.SenderUserId.Value, cancellationToken)) continue;
                if (normalizedChannel == ChatChannel.Local && !homeInstanceId.HasValue && row.SenderCharacterId.HasValue
                    && !await CanShareLocalAsync(context.UserId, context.Character.Id, row.SenderUserId.Value, row.SenderCharacterId.Value, cancellationToken)) continue;
            }
            visibleNewestFirst.Add(ToView(row));
            if (visibleNewestFirst.Count >= take) break;
        }
        return ChatOperationResult<IReadOnlyList<PublicChatMessageView>>.Accepted(
            ChatHistoryWindow.ToChronological(visibleNewestFirst, take));
    }

    public async Task<ChatOperationResult<string>> TombstoneAsync(Guid messageId, Guid adminUserId, string? reason, CancellationToken cancellationToken = default)
    {
        var message = await db.ChatMessages.FirstOrDefaultAsync(item => item.Id == messageId, cancellationToken);
        if (message is null) return ChatOperationResult<string>.Rejected("chat_message_not_found", "The message was not found.", 404);
        if (message.Status == ChatMessageStatus.Removed) return ChatOperationResult<string>.Accepted("chat_message_removed");
        message.Status = ChatMessageStatus.Removed;
        message.RemovedAt = timeProvider.GetUtcNow();
        message.RemovedByAdminUserId = adminUserId;
        message.RemovalReason = string.IsNullOrWhiteSpace(reason) ? "moderation" : reason.Trim()[..Math.Min(reason.Trim().Length, 500)];
        await db.SaveChangesAsync(cancellationToken);
        IReadOnlyList<string> connections;
        if (message.ChannelType == ChatChannel.Tell && message.PrivateConversationId.HasValue)
        {
            var participants = await db.PrivateConversationParticipants.AsNoTracking()
                .Where(item => item.ConversationId == message.PrivateConversationId.Value)
                .Select(item => item.UserId)
                .ToListAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();
            var activeSessions = await db.ActiveGameSessions(now)
                .Where(item => participants.Contains(item.UserId))
                .ToDictionaryAsync(item => item.UserId, item => item.Id, cancellationToken);
            connections = connectionDirectory.Snapshot()
                .Where(item => participants.Contains(item.UserId)
                    && activeSessions.TryGetValue(item.UserId, out var sessionId)
                    && item.SessionId == sessionId
                    && item.Subscriptions.Contains(ChatChannel.Tell))
                .Select(item => item.ConnectionId)
                .ToList();
        }
        else
        {
            connections = connectionDirectory.Snapshot()
                .Where(item => item.Subscriptions.Contains(message.ChannelType)
                    && (message.ChannelType != ChatChannel.Guild || item.GuildId == message.GuildId))
                .Select(item => item.ConnectionId)
                .ToList();
        }
        await realtimeNotifier.NotifyStateChangedAsync(connections, message.Id, "message_removed", cancellationToken);
        return ChatOperationResult<string>.Accepted("chat_message_removed");
    }

    public async Task<ChatOperationResult<PublicChatMessageView>> CreateSystemAnnouncementAsync(
        string? text,
        Guid adminUserId,
        CancellationToken cancellationToken = default)
    {
        string normalized;
        try { normalized = ChatPolicy.NormalizeSystemMessage(text); }
        catch (ArgumentException exception) { return ChatOperationResult<PublicChatMessageView>.Rejected("announcement_text_invalid", exception.Message, 400); }
        var safetyResult = textSafety.Validate(normalized);
        if (!safetyResult.Success) return ChatOperationResult<PublicChatMessageView>.Rejected(safetyResult.ErrorCode!, safetyResult.Message!, safetyResult.StatusCode);
        var now = timeProvider.GetUtcNow();
        var message = new ChatMessageEntity
        {
            Id = Guid.NewGuid(), ChannelType = ChatChannel.System, ChannelKey = "system:global", Text = normalized,
            NormalizedHash = ChatPolicy.StableMessageHash(normalized), Status = ChatMessageStatus.Visible,
            CreatedAt = now, ExpiresAt = now + ChatPolicy.SystemRetention,
            MetadataJson = JsonSerializer.Serialize(new { schema = "system-announcement-v1", createdByAdminUserId = adminUserId })
        };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        var targets = connectionDirectory.Snapshot().Where(item => item.Subscriptions.Contains(ChatChannel.System))
            .Select(item => new ChatDeliveryTarget(item.ConnectionId, item.UserId, item.CharacterId, false)).ToList();
        var view = ToView(message);
        await realtimeNotifier.PublishAsync(view, targets, cancellationToken);
        return ChatOperationResult<PublicChatMessageView>.Accepted(view);
    }

    public async Task<ChatOperationResult<PublicChatMessageView>> CreateGuildAnnouncementAsync(
        Guid guildId,
        string? text,
        string eventType,
        CancellationToken cancellationToken = default)
    {
        string normalized;
        try { normalized = ChatPolicy.NormalizeSystemMessage(text); }
        catch (ArgumentException exception) { return ChatOperationResult<PublicChatMessageView>.Rejected("guild_announcement_text_invalid", exception.Message, 400); }
        var safetyResult = textSafety.Validate(normalized);
        if (!safetyResult.Success) return ChatOperationResult<PublicChatMessageView>.Rejected(safetyResult.ErrorCode!, safetyResult.Message!, safetyResult.StatusCode);
        var guildActive = await db.Guilds.AsNoTracking().AnyAsync(item => item.Id == guildId && item.Status != GuildStatus.Disbanded, cancellationToken);
        if (!guildActive) return ChatOperationResult<PublicChatMessageView>.Rejected("guild_not_active", "The Guild is not active.", 409);

        var now = timeProvider.GetUtcNow();
        var message = new ChatMessageEntity
        {
            Id = Guid.NewGuid(),
            ChannelType = ChatChannel.Guild,
            ChannelKey = $"guild:{guildId:D}",
            GuildId = guildId,
            Text = normalized,
            NormalizedHash = ChatPolicy.StableMessageHash(normalized),
            Status = ChatMessageStatus.Visible,
            CreatedAt = now,
            ExpiresAt = now + ChatPolicy.GuildRetention,
            MetadataJson = JsonSerializer.Serialize(new
            {
                schema = "guild-announcement-v1",
                presentation = "guild_event",
                eventType = string.IsNullOrWhiteSpace(eventType) ? "membership_changed" : eventType.Trim().ToLowerInvariant()
            })
        };
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);

        var targets = new List<ChatDeliveryTarget>();
        foreach (var connection in connectionDirectory.Snapshot().Where(item =>
                     item.Subscriptions.Contains(ChatChannel.Guild) && item.GuildId == guildId))
        {
            if (await socialSafety.HasActiveEnforcementAsync(connection.UserId, "temporary_suspension", "account_ban")) continue;
            var stillMember = await db.GuildMembers.AsNoTracking().AnyAsync(item => item.CharacterId == connection.CharacterId && item.GuildId == guildId, cancellationToken);
            if (stillMember) targets.Add(new ChatDeliveryTarget(connection.ConnectionId, connection.UserId, connection.CharacterId, false));
        }
        var view = ToView(message);
        await realtimeNotifier.PublishAsync(view, targets, cancellationToken);
        return ChatOperationResult<PublicChatMessageView>.Accepted(view);
    }

    public async Task<ChatOperationResult<PublicChatMessageView>> PublishGuildPresenceAnnouncementAsync(
        Guid guildId,
        Guid actorUserId,
        Guid actorCharacterId,
        string? actorDisplayName,
        bool online,
        CancellationToken cancellationToken = default)
    {
        if (await socialSafety.HasActiveEnforcementAsync(actorUserId, "temporary_suspension", "account_ban"))
            return ChatOperationResult<PublicChatMessageView>.Rejected("guild_presence_not_available", "Guild presence is not available.", 403);
        var actorIsMember = await (from member in db.GuildMembers.AsNoTracking()
                                   join guild in db.Guilds.AsNoTracking() on member.GuildId equals guild.Id
                                   where member.CharacterId == actorCharacterId
                                         && member.UserId == actorUserId
                                         && member.GuildId == guildId
                                         && guild.Status != GuildStatus.Disbanded
                                   select member.Id).AnyAsync(cancellationToken);
        if (!actorIsMember)
            return ChatOperationResult<PublicChatMessageView>.Rejected("guild_presence_not_available", "Guild presence is not available.", 409);

        var displayName = string.IsNullOrWhiteSpace(actorDisplayName) ? "A Guild member" : actorDisplayName.Trim();
        string text;
        try
        {
            text = ChatPolicy.NormalizeSystemMessage(online
                ? $"{displayName} has come online."
                : $"{displayName} has gone offline.");
        }
        catch (ArgumentException exception)
        {
            return ChatOperationResult<PublicChatMessageView>.Rejected("guild_presence_text_invalid", exception.Message, 400);
        }
        var safetyResult = textSafety.Validate(text);
        if (!safetyResult.Success)
            return ChatOperationResult<PublicChatMessageView>.Rejected(safetyResult.ErrorCode!, safetyResult.Message!, safetyResult.StatusCode);

        var now = timeProvider.GetUtcNow();
        var view = CreateGuildPresenceView(text, now);
        var targets = new List<ChatDeliveryTarget>();
        foreach (var connection in connectionDirectory.Snapshot().Where(item =>
                     item.UserId != actorUserId
                     && item.GuildId == guildId
                     && item.Subscriptions.Contains(ChatChannel.Guild)))
        {
            if (await socialSafety.HasActiveEnforcementAsync(connection.UserId, "temporary_suspension", "account_ban")) continue;
            if (await socialSafety.IsBlockedEitherDirectionAsync(connection.UserId, actorUserId, cancellationToken)) continue;
            if (await socialSafety.IsMutedByAsync(connection.UserId, actorUserId, cancellationToken)) continue;
            var stillMember = await db.GuildMembers.AsNoTracking().AnyAsync(item =>
                item.CharacterId == connection.CharacterId && item.GuildId == guildId, cancellationToken);
            if (stillMember)
                targets.Add(new ChatDeliveryTarget(connection.ConnectionId, connection.UserId, connection.CharacterId, false));
        }

        await realtimeNotifier.PublishAsync(view, targets, cancellationToken);
        return ChatOperationResult<PublicChatMessageView>.Accepted(view);
    }

    public static PublicChatMessageView CreateGuildPresenceView(string text, DateTimeOffset now) => new(
        Guid.NewGuid(),
        ChatChannel.Guild,
        "Guild",
        null,
        null,
        text,
        ChatMessageStatus.Visible,
        now,
        now + TimeSpan.FromMinutes(5),
        false,
        "guild_event");

    private async Task<IReadOnlyList<ChatDeliveryTarget>> ResolveDeliveriesAsync(
        AuthenticatedCharacterContext sender,
        ChatMessageEntity message,
        CharacterPresenceSnapshot? senderPresence,
        CancellationToken cancellationToken)
    {
        var result = new List<ChatDeliveryTarget>();
        var connections = connectionDirectory.Snapshot().Where(item => item.Subscriptions.Contains(message.ChannelType)).ToList();
        var localFilter = message.ChannelType == ChatChannel.Local && connections.Count > 0
            ? await HomeChatScope.DeliveryFilterAsync(db, message.ChannelKey,
                connections.Select(c => c.CharacterId).Distinct().ToArray(), cancellationToken)
            : null;
        var tavernSeats = message.ChannelType == ChatChannel.Tavern && connections.Count > 0
            ? await TavernAuthority.ChatSeatsAsync(db, connections.Select(item => item.CharacterId).Distinct().ToArray(), cancellationToken)
            : null;
        foreach (var connection in connections)
        {
            if (localFilter is not null && !localFilter(connection.UserId, connection.CharacterId, connection.SessionId)) continue;
            if (tavernSeats is not null && !tavernSeats.Contains((connection.UserId, connection.CharacterId, connection.SessionId))) continue;
            if (await socialSafety.HasActiveEnforcementAsync(connection.UserId, "temporary_suspension", "account_ban")) continue;
            if (connection.UserId != sender.UserId)
            {
                if (await socialSafety.IsBlockedEitherDirectionAsync(connection.UserId, sender.UserId, cancellationToken)) continue;
                if (await socialSafety.IsMutedByAsync(connection.UserId, sender.UserId, cancellationToken)) continue;
            }
            var bubble = false;
            if (message.ChannelType == ChatChannel.Local)
            {
                if (message.ChannelKey.StartsWith("home:", StringComparison.Ordinal))
                {
                    var profile = await profileProvisioner.GetOrCreateAsync(connection.UserId, cancellationToken);
                    if (profile.NearbyVisibility == "hidden") continue;
                    bubble = true;
                }
                else
                {
                    if (senderPresence is null) continue;
                    var recipientPresence = await ActivePresenceAsync(connection.CharacterId, cancellationToken);
                    if (recipientPresence is null) continue;
                    var distance = PresenceCellGrid.CalculateDistanceMeters(senderPresence.Latitude, senderPresence.Longitude, recipientPresence.Latitude, recipientPresence.Longitude);
                    if (distance > ChatPolicy.LocalRadiusMeters) continue;
                    if (connection.UserId != sender.UserId
                        && !await CanShareLocalAsync(sender.UserId, sender.Character.Id, connection.UserId, connection.CharacterId, cancellationToken)) continue;
                    bubble = distance <= ChatPolicy.BubbleRadiusMeters;
                }
            }
            else if (message.ChannelType == ChatChannel.Regional)
            {
                if (!string.Equals(connection.RegionKey, message.RegionKey, StringComparison.Ordinal)) continue;
            }
            else if (message.ChannelType == ChatChannel.Global)
            {
                if (!_options.GlobalEnabled || !connection.GlobalOptedIn) continue;
            }
            else if (message.ChannelType == ChatChannel.Guild)
            {
                if (!message.GuildId.HasValue || connection.GuildId != message.GuildId) continue;
                var stillMember = await db.GuildMembers.AsNoTracking().AnyAsync(item =>
                    item.CharacterId == connection.CharacterId && item.GuildId == message.GuildId.Value, cancellationToken);
                if (!stillMember) continue;
            }
            result.Add(new ChatDeliveryTarget(connection.ConnectionId, connection.UserId, connection.CharacterId, bubble));
        }
        return result;
    }

    private async Task<Guid?> ResolveActiveGuildIdAsync(Guid characterId, CancellationToken cancellationToken)
    {
        return await (from member in db.GuildMembers.AsNoTracking()
                      join guild in db.Guilds.AsNoTracking() on member.GuildId equals guild.Id
                      where member.CharacterId == characterId && guild.Status != GuildStatus.Disbanded
                      select (Guid?)member.GuildId).FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<bool> CanShareLocalAsync(Guid firstUserId, Guid firstCharacterId, Guid secondUserId, Guid secondCharacterId, CancellationToken cancellationToken)
    {
        if (firstUserId == secondUserId) return true;
        var first = await profileProvisioner.GetOrCreateAsync(firstUserId, cancellationToken);
        var second = await profileProvisioner.GetOrCreateAsync(secondUserId, cancellationToken);
        var friends = await socialSafety.AreFriendsAsync(firstCharacterId, secondCharacterId, cancellationToken);
        var sameParty = await (from firstMember in db.PartyMembers.AsNoTracking()
                               join secondMember in db.PartyMembers.AsNoTracking() on firstMember.PartyId equals secondMember.PartyId
                               where firstMember.CharacterId == firstCharacterId && secondMember.CharacterId == secondCharacterId
                               select firstMember.PartyId).AnyAsync(cancellationToken);
        return AllowsNearby(first.NearbyVisibility, friends, sameParty) && AllowsNearby(second.NearbyVisibility, friends, sameParty);
    }

    private static bool AllowsNearby(string policy, bool friends, bool sameParty) => policy switch
    {
        "hidden" => false,
        "friends_party" => friends || sameParty,
        _ => true
    };

    private async Task<(string Code, string Message)?> EnforceRateLimitsAsync(Guid userId, string channel, string normalized, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var minuteCount = await db.ChatMessages.AsNoTracking().CountAsync(item => item.SenderUserId == userId && item.CreatedAt > now - TimeSpan.FromMinutes(1), cancellationToken)
            + await db.PartyChatMessages.AsNoTracking().CountAsync(item => item.SenderUserId == userId && item.CreatedAt > now - TimeSpan.FromMinutes(1), cancellationToken);
        if (minuteCount >= 40) return ("chat_rate_limited", "Chat is temporarily rate limited.");
        var sustained = await db.ChatMessages.AsNoTracking().CountAsync(item => item.SenderUserId == userId && item.ChannelType == channel && item.CreatedAt > now - TimeSpan.FromMinutes(1), cancellationToken);
        if (sustained >= ChatPolicy.SustainedLimitPerMinute(channel)) return ("chat_channel_rate_limited", $"{channel} chat is temporarily rate limited.");
        var burst = ChatPolicy.BurstLimit(channel);
        var burstCount = await db.ChatMessages.AsNoTracking().CountAsync(item => item.SenderUserId == userId && item.ChannelType == channel && item.CreatedAt > now - burst.Window, cancellationToken);
        if (burstCount >= burst.Count) return ("chat_channel_rate_limited", $"{channel} chat is temporarily rate limited.");
        var hash = ChatPolicy.StableMessageHash(normalized);
        var duplicate = await db.ChatMessages.AsNoTracking().AnyAsync(item => item.SenderUserId == userId && item.NormalizedHash == hash && item.CreatedAt > now - TimeSpan.FromSeconds(30), cancellationToken);
        if (duplicate) return ("chat_duplicate", "That message was repeated too quickly.");
        return null;
    }

    private async Task<CharacterPresenceSnapshot?> ActivePresenceAsync(Guid characterId, CancellationToken cancellationToken)
    {
        var presence = await presenceStore.GetPresenceAsync(characterId.ToString("D"), cancellationToken);
        return presence is not null && presence.LastSeenAt >= timeProvider.GetUtcNow() - RedisPresenceStore.ActivePresenceWindow ? presence : null;
    }

    private static string WithHonor(ChatMessageEntity item){
        if(item.MetadataJson?.Contains("festivalTitle",StringComparison.Ordinal)!=true)return item.Text;
        try{
            using var meta=JsonDocument.Parse(item.MetadataJson);
            if(meta.RootElement.ValueKind==JsonValueKind.Object&&meta.RootElement.TryGetProperty("festivalTitle",out var t)
               &&t.ValueKind==JsonValueKind.String&&t.GetString() is {Length:>0} title)return $"[{title}] {item.Text}";
        }catch(JsonException){}
        return item.Text;
    }

    public static PublicChatMessageView ToView(ChatMessageEntity item, bool bubbleEligible = false) => new(
        item.Id,
        item.ChannelType,
        item.ChannelType switch
        {
            ChatChannel.Local => "Local",
            ChatChannel.Regional => "Regional",
            ChatChannel.Global => "Global",
            ChatChannel.Guild => "Guild",
            ChatChannel.Tell => "Tell",
            ChatChannel.Tavern => "Tavern",
            ChatChannel.System => "System",
            _ => item.ChannelType
        },
        item.SenderCharacterId,
        item.SenderDisplayNameSnapshot,
        item.Status == ChatMessageStatus.Removed ? string.Empty : WithHonor(item),
        item.Status,
        item.CreatedAt,
        item.ExpiresAt,
        bubbleEligible,
        ResolvePresentation(item.MetadataJson));

    private static string ResolvePresentation(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return "standard";
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.TryGetProperty("presentation", out var value)
                && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString())
                    ? value.GetString()!.Trim().ToLowerInvariant()
                    : "standard";
        }
        catch (JsonException)
        {
            return "standard";
        }
    }
}

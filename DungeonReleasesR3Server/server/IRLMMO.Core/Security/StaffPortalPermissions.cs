namespace IRLMMO.Core.Security;

public sealed record StaffPermissionOption(StaffGamePermission Permission, string Group, string Label);

public sealed record StaffPortalAccess(StaffGamePermission Permissions, bool CanManageRoles, IReadOnlyList<string> Roles)
{
    public bool CanTestDungeons { get; init; }
    public static StaffPortalAccess Empty { get; } = new(StaffGamePermission.None, false, []);
    public bool Allows(StaffGamePermission permission) => (Permissions & permission) == permission;
    public bool AllowsAny(StaffGamePermission permissions) => (Permissions & permissions) != StaffGamePermission.None;
}

public static class StaffPortalPermissions
{
    public const StaffGamePermission Reports = StaffGamePermission.ViewReports | StaffGamePermission.UpdateReportStatus;
    public const StaffGamePermission ApplyEnforcement = StaffGamePermission.WarnPlayers | StaffGamePermission.RestrictChat
        | StaffGamePermission.RestrictTrade | StaffGamePermission.RestrictInvites | StaffGamePermission.SuspendAccounts
        | StaffGamePermission.BanAccounts;
    public const StaffGamePermission LiftEnforcement = StaffGamePermission.LiftRestrictions | StaffGamePermission.LiftBans;
    public const StaffGamePermission AccountTools = StaffGamePermission.LookupPlayers | StaffGamePermission.ForceSignOut
        | ApplyEnforcement | LiftEnforcement;
    public const StaffGamePermission CharacterTools = StaffGamePermission.LookupPlayers | StaffGamePermission.RestoreCharacters
        | StaffGamePermission.SetTestCharacterLevels;
    public const StaffGamePermission WorldEvents = StaffGamePermission.StartWorldEvents | StaffGamePermission.EndWorldEvents;
    public const StaffGamePermission DungeonOperations = StaffGamePermission.InspectDungeons | StaffGamePermission.QuarantineDungeons
        | StaffGamePermission.ReenableDungeons | StaffGamePermission.RegenerateDungeons | StaffGamePermission.PublishDungeonRepairs;
    public const StaffGamePermission DungeonPreviews = StaffGamePermission.InspectDungeons | StaffGamePermission.PublishDungeonRepairs;
    public const StaffGamePermission PreviousGamePermissions = StaffGamePermission.SummonPartyAssistants
        | StaffGamePermission.DismissPartyAssistants | StaffGamePermission.ManageWorldBuffs;
    public const StaffGamePermission ModeratorDefaults = StaffGamePermission.ViewReports | StaffGamePermission.UpdateReportStatus
        | StaffGamePermission.RemoveChatMessages | StaffGamePermission.PublishAnnouncements | StaffGamePermission.WarnPlayers
        | StaffGamePermission.RestrictChat | StaffGamePermission.RestrictTrade | StaffGamePermission.RestrictInvites
        | StaffGamePermission.SuspendAccounts | StaffGamePermission.LiftRestrictions | StaffGamePermission.StartWorldBossesEarly;

    public static IReadOnlyList<StaffPermissionOption> Options { get; } =
    [
        new(StaffGamePermission.ViewReports, "Reports", "View player reports"),
        new(StaffGamePermission.UpdateReportStatus, "Reports", "Update report status"),
        new(StaffGamePermission.RemoveChatMessages, "Chat", "Remove chat messages"),
        new(StaffGamePermission.PublishAnnouncements, "Chat", "Publish global announcements"),
        new(StaffGamePermission.WarnPlayers, "Account enforcement", "Issue warnings"),
        new(StaffGamePermission.RestrictChat, "Account enforcement", "Mute chat"),
        new(StaffGamePermission.RestrictTrade, "Account enforcement", "Restrict trading"),
        new(StaffGamePermission.RestrictInvites, "Account enforcement", "Restrict social invitations"),
        new(StaffGamePermission.SuspendAccounts, "Account enforcement", "Temporarily suspend accounts"),
        new(StaffGamePermission.BanAccounts, "Account enforcement", "Ban accounts"),
        new(StaffGamePermission.LiftRestrictions, "Account enforcement", "Lift warnings and restrictions"),
        new(StaffGamePermission.LiftBans, "Account enforcement", "Lift bans"),
        new(StaffGamePermission.LookupPlayers, "Player support", "Look up accounts and characters"),
        new(StaffGamePermission.ViewAuditLog, "Player support", "View the staff audit log"),
        new(StaffGamePermission.ForceSignOut, "Player support", "Force account sign-out"),
        new(StaffGamePermission.RestoreCharacters, "Player support", "Restore archived characters"),
        new(StaffGamePermission.UnlockTestClasses, "Player support", "Unlock classes for testing"),
        new(StaffGamePermission.SetTestCharacterLevels, "Player support", "Set character levels for testing"),
        new(StaffGamePermission.StartWorldEvents, "World events", "Start world events"),
        new(StaffGamePermission.EndWorldEvents, "World events", "End world events"),
        new(StaffGamePermission.SummonWorldBosses, "World events", "Summon World Bosses"),
        new(StaffGamePermission.StartWorldBossesEarly, "World events", "Start World Bosses early"),
        new(StaffGamePermission.ViewRaidReports, "World events", "View raid combat reports"),
        new(StaffGamePermission.ManageWorldBuffs, "World events", "Manage World Buffs"),
        new(StaffGamePermission.InspectDungeons, "Dungeon operations", "Inspect dungeon layouts and preview repairs"),
        new(StaffGamePermission.QuarantineDungeons, "Dungeon operations", "Quarantine dungeon starts"),
        new(StaffGamePermission.ReenableDungeons, "Dungeon operations", "Re-enable dungeon starts"),
        new(StaffGamePermission.RegenerateDungeons, "Dungeon operations", "Regenerate dungeon layouts"),
        new(StaffGamePermission.PublishDungeonRepairs, "Dungeon operations", "Publish dungeon repairs"),
        new(StaffGamePermission.SummonPartyAssistants, "In-game party tools", "Summon party assistants"),
        new(StaffGamePermission.DismissPartyAssistants, "In-game party tools", "Dismiss party assistants")
    ];
}

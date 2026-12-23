namespace IRLMMO.Core.Security;

[Flags]
public enum StaffGamePermission
{
    None = 0,
    SummonPartyAssistants = 1,
    DismissPartyAssistants = 2,
    ManageWorldBuffs = 4,
    ViewReports = 1 << 3,
    UpdateReportStatus = 1 << 4,
    RemoveChatMessages = 1 << 5,
    PublishAnnouncements = 1 << 6,
    WarnPlayers = 1 << 7,
    RestrictChat = 1 << 8,
    RestrictTrade = 1 << 9,
    RestrictInvites = 1 << 10,
    SuspendAccounts = 1 << 11,
    BanAccounts = 1 << 12,
    LiftRestrictions = 1 << 13,
    LiftBans = 1 << 14,
    LookupPlayers = 1 << 15,
    ViewAuditLog = 1 << 16,
    ForceSignOut = 1 << 17,
    RestoreCharacters = 1 << 18,
    UnlockTestClasses = 1 << 19,
    StartWorldEvents = 1 << 20,
    EndWorldEvents = 1 << 21,
    InspectDungeons = 1 << 22,
    QuarantineDungeons = 1 << 23,
    ReenableDungeons = 1 << 24,
    RegenerateDungeons = 1 << 25,
    PublishDungeonRepairs = 1 << 26,
    SetTestCharacterLevels = 1 << 27,
    SummonWorldBosses = 1 << 28,
    StartWorldBossesEarly = 1 << 29,
    ViewRaidReports = 1 << 30,
    All = int.MaxValue
}

public sealed record StaffGameAccess(bool CanSummonPartyAssistants, bool CanDismissPartyAssistants, bool CanManageWorldBuffs,
    bool CanViewRaidReports = false)
{
    public static StaffGameAccess FromPermissions(StaffGamePermission permissions) => new(
        permissions.HasFlag(StaffGamePermission.SummonPartyAssistants),
        permissions.HasFlag(StaffGamePermission.DismissPartyAssistants),
        permissions.HasFlag(StaffGamePermission.ManageWorldBuffs),
        permissions.HasFlag(StaffGamePermission.ViewRaidReports));
}

public sealed record StaffRoleDefinition(
    string Key, string DisplayName, int Rank, StaffGamePermission Permissions, long Revision, bool BuiltIn);

public sealed record StaffRoleCatalogItem(StaffRoleDefinition Role, bool CanEdit)
{
    public bool PublishWorld { get; init; }
    public bool PublishPacks { get; init; }
    public bool ConcurrentPortal { get; init; }
    public bool DungeonTesting { get; init; }
    public bool ManageDungeonReleases { get; init; }
}
public sealed record StaffRoleCatalogResponse(
    IReadOnlyList<StaffRoleCatalogItem> Roles, int MaximumCustomRank, StaffGamePermission DelegablePermissions)
{
    public bool CanSetDungeonAccess { get; init; }
}
public sealed record SaveStaffRoleRequest(
    string? RoleKey, string DisplayName, int Rank, StaffGamePermission Permissions, long Revision)
{
    // Omitted by earlier portals and by editors without permission. Preserve their existing grants.
    public bool? PublishWorld { get; init; }
    public bool? PublishPacks { get; init; }
    public bool? ConcurrentPortal { get; init; }
    public bool? DungeonTesting { get; init; }
    public bool? ManageDungeonReleases { get; init; }
}

public sealed class StaffRoleCatalog(IEnumerable<StaffRoleDefinition> roles)
{
    public const int AdministratorRank = 300;
    public const int OwnerRank = 400;

    public IReadOnlyList<StaffRoleDefinition> Roles { get; } =
        roles.OrderByDescending(role => role.Rank).ThenBy(role => role.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();

    public static StaffRoleDefinition? BuiltInRole(string key) => key switch
    {
        AccountRoleNames.Owner => new(key, key, OwnerRank, StaffGamePermission.All, 0, true),
        AccountRoleNames.Administrator => new(key, key, AdministratorRank, StaffGamePermission.All, 0, true),
        AccountRoleNames.Moderator => new(key, key, 200, StaffPortalPermissions.ModeratorDefaults, 0, true),
        AccountRoleNames.Support => new(key, key, 100, StaffGamePermission.ViewReports | StaffGamePermission.StartWorldBossesEarly, 0, true),
        AccountRoleNames.Player => new(key, key, 0, StaffGamePermission.None, 0, true),
        _ => null
    };

    public StaffRoleDefinition? Find(string? key) =>
        Roles.FirstOrDefault(role => string.Equals(role.Key, key, StringComparison.OrdinalIgnoreCase));

    public string DisplayName(string key) => Find(key)?.DisplayName ?? key;

    public StaffGamePermission EffectivePermissions(IEnumerable<string> keys)
    {
        var memberships = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Roles.Where(role => memberships.Contains(role.Key)).Aggregate(
            StaffGamePermission.None, (result, role) => result | role.Permissions);
    }

    public bool CanModerateTarget(IReadOnlyCollection<string> actorRoles, IEnumerable<string> targetRoles)
    {
        if (actorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase)) return true;
        var actorRank = HighestRank(actorRoles);
        var targetRank = HighestRank(targetRoles);
        return actorRank > 0 && (targetRank == 0
            || (actorRank >= AdministratorRank && targetRank < AdministratorRank));
    }

    private int HighestRank(IEnumerable<string> keys) =>
        keys.Select(key => Find(key)?.Rank ?? BuiltInRole(key)?.Rank ?? 0).DefaultIfEmpty().Max();

    public int MaximumCustomRank(IReadOnlyCollection<string> editorRoles) =>
        editorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase) ? OwnerRank - 1 :
        editorRoles.Contains(AccountRoleNames.Administrator, StringComparer.OrdinalIgnoreCase) ? AdministratorRank - 1 : 0;

    public StaffGamePermission DelegablePermissions(IReadOnlyCollection<string> editorRoles) =>
        editorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase)
            ? StaffGamePermission.All : EffectivePermissions(editorRoles);

    public bool CanManageTarget(IReadOnlyCollection<string> actorRoles, IEnumerable<string> targetRoles)
    {
        if (actorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase)) return true;
        return actorRoles.Contains(AccountRoleNames.Administrator, StringComparer.OrdinalIgnoreCase)
            && targetRoles.All(key => (Find(key)?.Rank ?? BuiltInRole(key)?.Rank ?? 0) < AdministratorRank);
    }

    public bool CanManageRole(IReadOnlyCollection<string> editorRoles, StaffRoleDefinition role)
    {
        if (role.Key == AccountRoleNames.Player) return false;
        if (editorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase)) return true;
        return editorRoles.Contains(AccountRoleNames.Administrator, StringComparer.OrdinalIgnoreCase)
            && CanSetCustomRole(editorRoles, role.Rank, role.Permissions);
    }

    public bool CanEditRole(IReadOnlyCollection<string> editorRoles, StaffRoleDefinition role) =>
        CanManageRole(editorRoles, role) && (editorRoles.Contains(AccountRoleNames.Owner, StringComparer.OrdinalIgnoreCase)
            || !editorRoles.Contains(role.Key, StringComparer.OrdinalIgnoreCase));

    public bool CanSetCustomRole(
        IReadOnlyCollection<string> editorRoles, int rank, StaffGamePermission permissions) =>
        rank > 0 && rank <= MaximumCustomRank(editorRoles) && CanDelegate(editorRoles, permissions);

    public bool CanDelegate(IReadOnlyCollection<string> editorRoles, StaffGamePermission permissions) =>
        (permissions & ~DelegablePermissions(editorRoles)) == StaffGamePermission.None;
}

using System.Text.Json;

namespace IRLMMO.Core.Party;

public sealed record MercenaryOffer(string Role, string Name, int HairStyle, int BeardStyle, string[] Lines)
{
    public PartyAssistantRoleDefinition Definition => PartyAssistantPolicy.Resolve(Role)!;
    public IRLMMO.Core.Gameplay.CharacterAvatarAppearance Appearance() =>
        PartyAssistantAppearancePolicy.CreateBaseAppearance(AvatarId) with { HairStyle = HairStyle, BeardStyle = BeardStyle };
    public Guid AvatarId => new($"dbf5320a-317b-4b1a-b064-00000000000{Role switch
    {
        "tank" => 1, "healer" => 2, "dps" => 3, "support" => 4, _ => throw new InvalidDataException()
    }}");
}

public sealed record MercenaryRules(int HireGold, int RenewGold, int Minutes, int MaxPeriods,
    int WarningMinutes, MercenaryOffer[] Roster, Dictionary<string,string[]>? BartenderLines=null)
{
    public const string Origin = "tavern_mercenary";
    public const int LastCallSeconds = 90;
    public static MercenaryRules Current { get; } = Load();

    private static MercenaryRules Load()
    {
        using var resource = typeof(MercenaryRules).Assembly.GetManifestResourceStream(
            "IRLMMO.Core.Party.Mercenaries.json") ?? throw new InvalidDataException("Missing mercenary settings.");
        var rules = JsonSerializer.Deserialize<MercenaryRules>(resource, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        if(rules.BartenderLines is {} lines && (lines.Count!=5 ||
            new[]{"house","guests","atBoard","atBar","withPet"}.Any(key=>!lines.TryGetValue(key,out var set) ||
                set==null||set.Length is <1 or >100||set.Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>160))))
            throw new InvalidDataException("Invalid bartender lines.");
        if (rules.HireGold is < 1 or > 100000000 || rules.RenewGold is < 1 or > 100000000
            || rules.Minutes is < 2 or > 60 || rules.MaxPeriods is < 1 or > 3
            || rules.WarningMinutes < 1 || rules.WarningMinutes >= rules.Minutes || rules.Roster.Length != 4
            || PartyAssistantPolicy.SupportedRoles.Any(role => rules.Roster.Count(x => x.Role == role.RoleKey) != 1)
            || rules.Roster.Any(x => string.IsNullOrWhiteSpace(x.Name) || x.Name.Length > 30 || x.HairStyle is < 0 or > 29
                || x.BeardStyle is < -1 or > 9 || x.Lines.Length == 0 || x.Lines.Any(string.IsNullOrWhiteSpace)))
            throw new InvalidDataException("Invalid mercenary settings.");
        return rules;
    }
}

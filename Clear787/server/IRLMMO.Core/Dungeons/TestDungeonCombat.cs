
using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Party;

namespace IRLMMO.Core.Dungeons;

public static class TestDungeonCombat
{
    public const string ScalingMode = "authored_staff_test";

    public sealed record GuildAttempt(Guid Guild,string Edition,string Trophy,int First,int Daily,int Experience,bool Staff,string Art);
    public sealed record Placement(string Name, int Level, decimal Health, decimal Attack, decimal Spell,
        decimal Armor, decimal Resistance, string? SpecialAbilityId, TestDungeonRewardTable? Rewards = null,
        Guid[]? Roster = null, string? LocalQuestId = null, Guid[]? LocalQuestHolders = null,
        DungeonFinderAssistant[]? Assistants = null, bool IsBoss = false,
        int PublicDungeonLevel = 0, bool AdventureZone = false, GuildAttempt? GuildRaid = null, string? ZoneEventMechanic = null,
        int SyncLevel = 0, string? Pattern = null, int DifficultyId = 0, EncounterPrize? Victory = null)
    {
        public string Encode() => JsonSerializer.Serialize(this);

        public static Placement? Read(bool isTestDungeon, string seed) => isTestDungeon
            ? JsonSerializer.Deserialize<Placement>(seed) ?? throw new InvalidDataException("Missing test dungeon placement.")
            : null;

        public CombatStatSnapshot BuildStats(decimal health, decimal physical, decimal spell, decimal armor, decimal healing) =>
            CombatStatAuthority.BuildEnemy(Level, health * Health, physical * Attack, spell * Spell,
                armor * Armor, healing, Resistance);
    }
}

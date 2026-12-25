using IRLMMO.Core.Crafting;
using IRLMMO.Core.Villages;

namespace IRLMMO.Core.Gameplay;

public static partial class WorldObjectiveCatalog
{
    public const int BasicClassUnlockMinimumOwnedClassLevel = 5;

    public static WorldObjectiveAnyOwnedClassPrerequisite BasicClassUnlockPrerequisite { get; } =
        new(BasicClassUnlockMinimumOwnedClassLevel);

    public const string HerbalBeginningsKey = "herbal_beginnings";
    public const string MiningBeginningsKey = "mining_beginnings";
    public const string SkinningBeginningsKey = "skinning_beginnings";
    public const string BlacksmithingBeginningsKey = "blacksmithing_beginnings";
    public const string BlacksmithingTierTwoKey = "blacksmithing_tier_two";
    public const string BlacksmithingTierThreeKey = "blacksmithing_tier_three";
    public const string BlacksmithingTierFourKey = "blacksmithing_tier_four";
    public const string BlacksmithingTierFiveKey = "blacksmithing_tier_five";
    public const string TailoringBeginningsKey = "tailoring_beginnings";
    public const string TailoringTierTwoKey = "tailoring_tier_two";
    public const string TailoringTierThreeKey = "tailoring_tier_three";
    public const string TailoringTierFourKey = "tailoring_tier_four";
    public const string TailoringTierFiveKey = "tailoring_tier_five";
    public const string LeatherworkingBeginningsKey = "leatherworking_beginnings";
    public const string LeatherworkingTierTwoKey = "leatherworking_tier_two";
    public const string LeatherworkingTierThreeKey = "leatherworking_tier_three";
    public const string LeatherworkingTierFourKey = "leatherworking_tier_four";
    public const string LeatherworkingTierFiveKey = "leatherworking_tier_five";
    public const string AlchemyBeginningsKey = "alchemy_beginnings";
    public const string AlchemyTierTwoKey = "alchemy_tier_two";
    public const string AlchemyTierThreeKey = "alchemy_tier_three";
    public const string AlchemyTierFourKey = "alchemy_tier_four";
    public const string AlchemyTierFiveKey = "alchemy_tier_five";
    public const string FestivalInvitationKey = "bramble.frostlight.invitation";
    public const string FestivalSanta = "adventure.frostlight_bellrunner.santa";
    public const int InvitationTokens = 50;
    public static WorldObjectiveDefinition FestivalInvitation { get; } = new(
        FestivalInvitationKey, "A Call to Frostlight",
        "Santa needs your help! Open the Social menu, choose Festival, then report to Santa in Frostlight Village. " +
        $"He'll give you {InvitationTokens} Frostlight tokens, the festival currency. Earn more by helping at the festival. " +
        "Take them to Frostlight Market. Talk to Merry for decorations, Holly Stitch for costumes or Pipkin for pets. " +
        "Pick an item and confirm the token price. Unspent tokens carry over to next year.",
        "quest", "festival_visit", "", "", "Report to Santa in Frostlight Village", false, 1, 0,
        "npc.story.bramble.v1", FestivalSanta, "Santa",
        ProgressSteps: ["Open Social and choose Festival.", "Speak to Santa in Frostlight Village to offer your help."]);

    public const string FirstVictoryKey = "first_victory";
    public const string HomeSeedFoundingKey = "home_seed_founding";
    public const string HunterCallingKey = "hunter_calling";
    public const string HunterBondKey = "hunter_bond";
    public const string MageMeasureKey = "mage_measure";
    public const string WarriorTrialKey = "warrior_trial_of_the_line";
    public const string PriestCallingKey = "priest_calling_of_mercy";
    public const string PaladinTrialKey = "paladin_trial_of_the_aegis";
    public const string BardMeasureKey = "bard_measure_in_three";
    public const string NecromancerRemainsKey = NecromancerUnlockContentPolicy.RemainsObjectiveKey;
    public const string NecromancerRitualKey = NecromancerUnlockContentPolicy.RitualObjectiveKey;
    public const string ChloromancerLeafKey = ChloromancerUnlockContentPolicy.LeafObjectiveKey;
    public const string ChloromancerVestmentsKey = ChloromancerUnlockContentPolicy.VestmentsObjectiveKey;
    public const string ChloromancerLivingThornKey = ChloromancerUnlockContentPolicy.LivingThornObjectiveKey;
    public const string WarlockEssenceKey = WarlockUnlockContentPolicy.EssenceObjectiveKey;
    public const string WarlockWeakPointsKey = WarlockUnlockContentPolicy.WeakPointsObjectiveKey;
    public const string WarlockFinalKey = WarlockUnlockContentPolicy.FinalObjectiveKey;
    public const string DarkKnightAnOathUnmadeKey = DarkKnightUnlockContentPolicy.AnOathUnmadeObjectiveKey;
    public const string DarkKnightCorruptionMadeFleshKey = DarkKnightUnlockContentPolicy.CorruptionMadeFleshObjectiveKey;
    public const string DarkKnightBlackenTheIronKey = DarkKnightUnlockContentPolicy.BlackenTheIronObjectiveKey;
    public const string DarkKnightFirstCorruptionKey = DarkKnightUnlockContentPolicy.FirstCorruptionObjectiveKey;
    public const string DarkKnightDebtInBloodKey = DarkKnightUnlockContentPolicy.DebtInBloodObjectiveKey;
    public const string DarkKnightLastOathKey = DarkKnightUnlockContentPolicy.LastOathObjectiveKey;

    public const string FieldHerbalistNpcDefinitionId = "field_herbalist";
    public const string FieldMinerNpcDefinitionId = "field_miner";
    public const string FieldSkinnerNpcDefinitionId = "field_skinner";
    public const string HunterMentorNpcDefinitionId = "hunter_mentor_mara_thornpath";
    public const string MageMentorNpcDefinitionId = "mage_mentor_maelis_threadseer";
    public const string WarriorMentorNpcDefinitionId = "warrior_mentor_orrin_linewarden";
    public const string PriestMentorNpcDefinitionId = "priest_mentor_elowen_waylight";
    public const string PaladinMentorNpcDefinitionId = "paladin_mentor_garran_brightward";
    public const string BardMentorNpcDefinitionId = "bard_mentor_seren_chordwell";
    public const string NecromancerMentorNpcDefinitionId = NecromancerUnlockContentPolicy.MentorNpcDefinitionId;
    public const string ChloromancerMentorNpcDefinitionId = ChloromancerUnlockContentPolicy.MentorNpcDefinitionId;
    public const string WarlockMentorNpcDefinitionId = WarlockUnlockContentPolicy.MentorNpcDefinitionId;
    public const string DarkKnightMentorNpcDefinitionId = DarkKnightUnlockContentPolicy.MentorNpcDefinitionId;

    // Keep all property initialization here, in dependency order. Factory files contain
    // methods only, so definitions and the shared prerequisite exist before the lookup list.
    public static WorldObjectiveDefinition HerbalBeginnings { get; } = CreateHerbalBeginnings();

    public static WorldObjectiveDefinition MiningBeginnings { get; } = CreateMiningBeginnings();

    public static WorldObjectiveDefinition SkinningBeginnings { get; } = CreateSkinningBeginnings();

    public static WorldObjectiveDefinition BlacksmithingBeginnings { get; } = CreateBlacksmithingBeginnings();

    public static WorldObjectiveDefinition BlacksmithingTierTwo { get; } = CreateBlacksmithingTierTwo();

    public static WorldObjectiveDefinition BlacksmithingTierThree { get; } = CreateBlacksmithingTierThree();

    public static WorldObjectiveDefinition BlacksmithingTierFour { get; } = CreateBlacksmithingTierFour();

    public static WorldObjectiveDefinition BlacksmithingTierFive { get; } = CreateBlacksmithingTierFive();

    public static WorldObjectiveDefinition TailoringBeginnings { get; } = CreateTailoringBeginnings();

    public static WorldObjectiveDefinition TailoringTierTwo { get; } = CreateTailoringTierTwo();

    public static WorldObjectiveDefinition TailoringTierThree { get; } = CreateTailoringTierThree();

    public static WorldObjectiveDefinition TailoringTierFour { get; } = CreateTailoringTierFour();

    public static WorldObjectiveDefinition TailoringTierFive { get; } = CreateTailoringTierFive();

    public static WorldObjectiveDefinition LeatherworkingBeginnings { get; } = CreateLeatherworkingBeginnings();

    public static WorldObjectiveDefinition LeatherworkingTierTwo { get; } = CreateLeatherworkingTierTwo();

    public static WorldObjectiveDefinition LeatherworkingTierThree { get; } = CreateLeatherworkingTierThree();

    public static WorldObjectiveDefinition LeatherworkingTierFour { get; } = CreateLeatherworkingTierFour();

    public static WorldObjectiveDefinition LeatherworkingTierFive { get; } = CreateLeatherworkingTierFive();

    public static WorldObjectiveDefinition AlchemyBeginnings { get; } = CreateAlchemyBeginnings();

    public static WorldObjectiveDefinition AlchemyTierTwo { get; } = CreateAlchemyTierTwo();

    public static WorldObjectiveDefinition AlchemyTierThree { get; } = CreateAlchemyTierThree();

    public static WorldObjectiveDefinition AlchemyTierFour { get; } = CreateAlchemyTierFour();

    public static WorldObjectiveDefinition AlchemyTierFive { get; } = CreateAlchemyTierFive();

    public static WorldObjectiveDefinition HomeSeedFounding { get; } = CreateHomeSeedFounding();

    public static WorldObjectiveDefinition HunterCalling { get; } = CreateHunterCalling();

    public static WorldObjectiveDefinition HunterBond { get; } = CreateHunterBond();

    public static WorldObjectiveDefinition MageMeasure { get; } = CreateMageMeasure();

    public static WorldObjectiveDefinition PriestCalling { get; } = CreatePriestCalling();

    public static WorldObjectiveDefinition PaladinTrial { get; } = CreatePaladinTrial();

    public static WorldObjectiveDefinition BardMeasure { get; } = CreateBardMeasure();

    public static WorldObjectiveDefinition WarriorTrial { get; } = CreateWarriorTrial();

    public static WorldObjectiveDefinition FirstVictory { get; } = CreateFirstVictory();

    public static WorldObjectiveDefinition TavernSeat { get; } = CreateTavernSeat();

    public static WorldObjectiveDefinition NecromancerRemains { get; } = CreateNecromancerRemains();

    public static WorldObjectiveDefinition NecromancerRitual { get; } = CreateNecromancerRitual();

    public static WorldObjectiveDefinition ChloromancerLeaf { get; } = CreateChloromancerLeaf();

    public static WorldObjectiveDefinition ChloromancerVestments { get; } = CreateChloromancerVestments();

    public static WorldObjectiveDefinition ChloromancerLivingThorn { get; } = CreateChloromancerLivingThorn();

    public static WorldObjectiveDefinition DarkKnightAnOathUnmade { get; } = CreateDarkKnightAnOathUnmade();

    public static WorldObjectiveDefinition DarkKnightCorruptionMadeFlesh { get; } = CreateDarkKnightCorruptionMadeFlesh();

    public static WorldObjectiveDefinition DarkKnightBlackenTheIron { get; } = CreateDarkKnightBlackenTheIron();

    public static WorldObjectiveDefinition DarkKnightFirstCorruption { get; } = CreateDarkKnightFirstCorruption();

    public static WorldObjectiveDefinition DarkKnightDebtInBlood { get; } = CreateDarkKnightDebtInBlood();

    public static WorldObjectiveDefinition DarkKnightLastOath { get; } = CreateDarkKnightLastOath();

    public static WorldObjectiveDefinition WarlockEssence { get; } = CreateWarlockEssence();

    public static WorldObjectiveDefinition WarlockWeakPoints { get; } = CreateWarlockWeakPoints();

    public static WorldObjectiveDefinition WarlockFinal { get; } = CreateWarlockFinal();

    public static IReadOnlyList<WorldObjectiveDefinition> StarterDefinitions { get; private set; } =
    [
        HomeSeedFounding,
        HerbalBeginnings,
        MiningBeginnings,
        SkinningBeginnings,
        BlacksmithingBeginnings,
        BlacksmithingTierTwo,
        BlacksmithingTierThree,
        BlacksmithingTierFour,
        BlacksmithingTierFive,
        TailoringBeginnings,
        TailoringTierTwo,
        TailoringTierThree,
        TailoringTierFour,
        TailoringTierFive,
        LeatherworkingBeginnings,
        LeatherworkingTierTwo,
        LeatherworkingTierThree,
        LeatherworkingTierFour,
        LeatherworkingTierFive,
        AlchemyBeginnings,
        AlchemyTierTwo,
        AlchemyTierThree,
        AlchemyTierFour,
        AlchemyTierFive,
        VeilkeeperLanternQuest.Create(),
        AdamantiumContent.CreateQuest(),
        HunterCalling,
        HunterBond,
        MageMeasure,
        WarriorTrial,
        PriestCalling,
        PaladinTrial,
        BardMeasure,
        NecromancerRemains,
        NecromancerRitual,
        ChloromancerLeaf,
        ChloromancerVestments,
        ChloromancerLivingThorn,
        WarlockEssence,
        WarlockWeakPoints,
        WarlockFinal,
        DarkKnightAnOathUnmade,
        DarkKnightCorruptionMadeFlesh,
        DarkKnightBlackenTheIron,
        DarkKnightFirstCorruption,
        DarkKnightDebtInBlood,
        DarkKnightLastOath,
        FirstVictory,
        FestivalInvitation,
        TavernSeat,
        .. CombatTrainingLessons.All.Select(course => course.Quest()),
        .. WorldBossRitualCatalog.All.Select(RitualQuest)
    ];

    // Called during API startup before accepting NPC or journal requests.
    private static readonly IReadOnlyList<WorldObjectiveDefinition> BuiltIn=StarterDefinitions;
    private static readonly object PublishLock = new();
    private static WorldObjectiveDefinition[] dungeonMissions = [];
    public static bool IsBuiltIn(string id) => BuiltIn.Any(q => q.Key == id);

    private static WorldObjectiveDefinition[] Combine(PublishedWorld world, WorldObjectiveDefinition[] missions)
    {
        var all = BuiltIn.Select(q => world.Quests.TryGetValue(q.Key, out var edit) ? edit.Apply(q) : q)
            .Concat(world.CreatedQuests.Values.Select(q => world.Withdrawn.Contains(q.Key) ? q with { GrantNpcDefinitionId=null } : q))
            .Concat(missions).ToArray();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var quest in all)
            if (!ids.Add(quest.Key)) throw new InvalidDataException("Duplicate quest ID " + quest.Key);
        return all;
    }

    internal static void ActivateWorld(PublishedWorld world, Action publish)
    {
        lock (PublishLock)
        {
            var combined = Combine(world, dungeonMissions);
            publish();
            StarterDefinitions = combined;
        }
    }
    public static void RegisterDungeonQuests(IEnumerable<WorldObjectiveDefinition> missions)
    {
        lock (PublishLock)
        {
            var next = missions.ToArray();
            StarterDefinitions = Combine(PublishedWorld.Current, next);
            dungeonMissions = next;
        }
    }

    public static bool TryGet(string key, out WorldObjectiveDefinition definition)
    {
        var match = StarterDefinitions.FirstOrDefault(item =>
            string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            definition = null!;
            return false;
        }

        definition = match;
        return true;
    }

}

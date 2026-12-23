namespace IRLMMO.Core.Gameplay;

/// <summary>Applies server tuning to the authored quest reward before guild and world bonuses.</summary>
public static class QuestExperiencePolicy
{
    public static decimal BaseMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("quest_xp_multiplier", 1m);
    public static decimal OverlevelReductionPerLevel => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("quest_xp_overlevel", 0m);
    public static decimal MinimumOverlevelMultiplier => (decimal)IRLMMO.Core.Gameplay.PublishedWorld.Value("quest_xp_floor", 0m);

    public static long Scale(long authoredExperience, int classLevel, int minimumQuestLevel)
    {
        var levelsAbove = minimumQuestLevel > 0 ? Math.Max(0, classLevel - minimumQuestLevel) : 0;
        var levelMultiplier = Math.Clamp(1m - levelsAbove * OverlevelReductionPerLevel, MinimumOverlevelMultiplier, 1m);
        return (long)Math.Round(authoredExperience * BaseMultiplier * levelMultiplier, MidpointRounding.AwayFromZero);
    }
}

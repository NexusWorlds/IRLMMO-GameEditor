namespace IRLMMO.GameEditor;

internal enum CatalogueKind { Npc, Item, Quest, StoryDialogue, Enemy = 5, PlayerClass = 7, Recipe = 8, ServerSetting = 9 }

internal sealed record CatalogueFilter(string Label, string AllLabel, string EmptyLabel,
    Func<ContentRecord, string> Value);

internal static class CatalogueMetadata
{
    public static string Title(CatalogueKind kind) => kind switch
    {
        CatalogueKind.Npc => "NPC catalogue",
        CatalogueKind.Quest => "Quest catalogue",
        CatalogueKind.StoryDialogue => "Story popup catalogue",
        CatalogueKind.Enemy => "Enemy catalogue",
        CatalogueKind.PlayerClass => "Class catalogue",
        CatalogueKind.Recipe => "Recipe catalogue",
        CatalogueKind.ServerSetting => "Server settings",
        _ => "Item catalogue"
    };

    public static CatalogueFilter[] Filters(CatalogueKind kind) => kind switch
    {
        CatalogueKind.Npc =>
        [
            new("Type", "All types", "Unspecified", record => ((Npc)record).CatalogueType),
            new("Mentor", "All mentors", "No mentor type", record => ((Npc)record).CatalogueMentor)
        ],
        CatalogueKind.Quest =>
        [
            new("Quest type", "All quest types", "Unspecified", record => ((Quest)record).CatalogueType),
            new("Class", "All classes", "No specific class", record => ((Quest)record).CatalogueClass),
            new("Profession", "All professions", "No specific profession", record => ((Quest)record).CatalogueProfession)
        ],
        CatalogueKind.StoryDialogue =>
        [
            new("Trigger", "All triggers", "Unspecified", record => ((StoryDialogue)record).Trigger)
        ],
        CatalogueKind.Enemy =>
        [
            new("Rank", "All ranks", "Unspecified", record => ((Enemy)record).CatalogueRank),
            new("Faction", "All factions", "No faction", record => ((Enemy)record).FactionKey),
            new("Disposition", "All dispositions", "Unspecified", record => ((Enemy)record).DefaultDisposition)
        ],
        CatalogueKind.PlayerClass =>
        [
            new("Role", "All roles", "Unspecified", record => ((PlayerClass)record).Role)
        ],
        CatalogueKind.Recipe => [new("Profession", "All professions", "Unspecified", record => ((Recipe)record).Profession)],
        CatalogueKind.ServerSetting => [new("Category", "All categories", "Unspecified", record => ((ServerSetting)record).Category)],
        _ =>
        [
            new("Category", "All categories", "Uncategorized", record => ((Item)record).Category),
            new("Equipment slot", "All slots", "No slot", record => ((Item)record).EquipmentSlot)
        ]
    };

    public static string Description(ContentRecord record) => record switch
    {
        Item item => item.Description,
        Npc npc => npc.Description + " " + npc.Role,
        Quest quest => quest.Description,
        StoryDialogue story => $"{story.Description} {story.Trigger} {story.EventKey}",
        Enemy enemy => $"{enemy.Description} {enemy.SpeciesKey} {enemy.FactionKey} {enemy.EncounterKey}",
        PlayerClass playerClass => $"{playerClass.Description} {playerClass.Role}",
        Recipe recipe => $"{recipe.Description} {recipe.ProfessionId}",
        ServerSetting setting => $"{setting.Description} {setting.Symbol}",
        _ => ""
    };

    public static string NpcType(Npc npc)
    {
        if (!string.IsNullOrWhiteSpace(npc.Type))
            return npc.Type.Trim();
        if (npc.Role.Equals("Bartender", StringComparison.OrdinalIgnoreCase)) return "Bartender";
        if (npc.Shop.Count > 0 || Has(npc.Role + " " + npc.Name, "merchant", "vendor", "shopkeeper"))
            return "Merchant";
        if (Has(npc.Role + " " + npc.Name, "mentor", "trainer", "instructor"))
            return "Mentor";
        if (npc.Quests.Count > 0)
            return "Quest giver";
        return "";
    }

    public static string NpcMentor(Npc npc)
    {
        if (!string.IsNullOrWhiteSpace(npc.MentorKind))
            return npc.MentorKind.Trim();
        if (Has(npc.Role, "profession", "crafting", "gathering", "herbalist guide"))
            return "Profession mentor";
        if (Has(npc.Role, "class mentor", "class trainer", "class instructor"))
            return "Class mentor";
        return NpcType(npc) == "Mentor" ? "Other mentor" : "";
    }

    public static string QuestType(Quest quest)
    {
        if (!string.IsNullOrWhiteSpace(quest.Type))
            return quest.Type.Trim();
        if (QuestClass(quest).Length > 0)
            return "Class specific";
        if (QuestProfession(quest).Length > 0)
            return "Profession related";
        return "";
    }

    public static string QuestClass(Quest quest) => !string.IsNullOrWhiteSpace(quest.RelatedClass)
        ? quest.RelatedClass.Trim()
        : Humanize(quest.Conditions.FirstOrDefault(rule => rule.Kind is "class" or "playerClass")?.Target ??
                   quest.Rewards.FirstOrDefault(rule => rule.Kind == "unlockClass")?.Target);

    public static string QuestProfession(Quest quest) => !string.IsNullOrWhiteSpace(quest.RelatedProfession)
        ? quest.RelatedProfession.Trim()
        : Humanize(quest.Conditions.FirstOrDefault(rule => rule.Kind is "profession" or "hasProfession")?.Target ??
                   quest.Rewards.FirstOrDefault(rule => rule.Kind == "unlockProfession")?.Target);

    internal static string Humanize(string? value) => string.IsNullOrWhiteSpace(value) ? "" :
        char.ToUpperInvariant(value.Trim()[0]) + value.Trim()[1..].Replace('_', ' ').Replace('-', ' ');

    private static bool Has(string value, params string[] terms) =>
        terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));
}

using System.Windows;
namespace IRLMMO.GameEditor;

// The GameServer supplies the ghost guide outside the ordinary NPC catalogue.
internal static class VeilkeeperQuest
{
    internal const string QuestId = "a_light_beyond_the_veil";
    internal const string GuideId = "veilkeeper";
    internal const string Display = "Veilkeeper (as a ghost)";
    internal static bool IsGuide(Quest quest, string id) => quest.Id == QuestId && id == GuideId;
}

public partial class MainWindow
{
    private FrameworkElement QuestNpcLookup(Quest quest, string label, string property, bool advanced = false)
    {
        if (quest.Id != VeilkeeperQuest.QuestId)
            return advanced ? RecordLookup(label, property, working.Npcs, true)
                : Labeled(label, Picker(working.Npcs, nameof(Npc.Id), nameof(Npc.Name), property));

        var options = working.Npcs.Where(n => n.Id != VeilkeeperQuest.GuideId)
            .Select(n => new LookupOption(n.Id, n.CatalogueName))
            .Prepend(new LookupOption(VeilkeeperQuest.GuideId, VeilkeeperQuest.Display));
        var picker = LookupPicker(options, property, allowBlank: true);
        ExplainRelease(picker, VeilkeeperQuest.Display,
            "Players meet the Veilkeeper while they are ghosts. The server provides this guide, so there is no NPC record to edit.");
        return advanced ? LookupWithLink(label, picker,
            id => OpenSourceRecord(working.Npcs.First(n => n.Id == id)),
            id => id != VeilkeeperQuest.GuideId && working.Npcs.Any(n => n.Id == id))
            : Labeled(label, picker);
    }
}

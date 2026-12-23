using IRLMMO.GameEditor;
using IRLMMO.Authoring;

internal partial class SceneCheck
{
    private static void CheckVeilkeeper()
    {
        const string questId = "a_light_beyond_the_veil";
        var quest = new Quest { Id = questId, Name = "A Light Beyond the Veil",
            OfferNpcId = "veilkeeper", TurnInNpcId = "veilkeeper" };
        var sample = new ContentSnapshot { Quests = [quest] };
        static string[] BrokenLinks(ContentSnapshot snapshot, Quest q) =>
            ContentFiles.Validate(snapshot).Where(m => m.StartsWith("Quest " + q.Id + " ") &&
                m.Contains("NPC points to an unknown ID")).ToArray();
        Check(BrokenLinks(sample, quest).Length == 0, "Ghost guide is a valid quest source and destination");
        var audit = new ContentAudit(sample, new DungeonProject(), null, null, null, null, [], new HashSet<string>());
        var entry = audit.Record(quest)!;
        Check(entry.Root && !entry.Problems.Any(m => m.Contains("veilkeeper", StringComparison.OrdinalIgnoreCase)),
            "Ghost guide provides the quest without a catalogue NPC");
        quest.TurnInNpcId = "veilkeepr";
        Check(BrokenLinks(sample, quest).Single().Contains("turn-in"), "Validate turn-in separately");
        quest.TurnInNpcId = "veilkeeper";
        quest.OfferNpcId = "veilkeepr";
        Check(BrokenLinks(sample, quest).Single().Contains("offer"), "Validate offer separately");
        var other = new Quest { Id = "another_quest", Name = "Another quest",
            OfferNpcId = "veilkeeper", TurnInNpcId = "veilkeeper" };
        Check(BrokenLinks(new ContentSnapshot { Quests = [other] }, other).Length == 2, "Other quests must still reference known NPCs");
        if (Environment.GetEnvironmentVariable("IRLMMO_TEST_SNAPSHOT") is { Length: > 0 } path)
        {
            var snapshot = ContentFiles.OpenSnapshot(path);
            var lantern = snapshot.Quests.Single(q => q.Id == questId);
            Check(lantern.OfferNpcId == "veilkeeper" && lantern.TurnInNpcId == "veilkeeper" &&
                BrokenLinks(snapshot, lantern).Length == 0, "Cached lantern quest references");
            Console.WriteLine("Verified both ghost guide links in " + snapshot.Revision);
        }
    }
}

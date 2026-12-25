using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement NpcDialogueWorkspace(Npc npc, string? selectedNode, out IReadOnlyList<StoryDialogue> edits)
    {
        var chapters = PublishedChaptersFor(npc);
        var draftChapters = chapters.Select(chapter => (StoryDialogue)ContentFiles.CopyRecord(chapter)).ToArray();
        edits = draftChapters;

        var sections = new List<(string Title, FrameworkElement Content)>();
        npcSeasonEdits=FestivalCards().Where(q=>q.OfferNpcId==npc.Id||q.TurnInNpcId==npc.Id).ToArray();
        if(npcSeasonEdits.Length>0 || npc.Id==IRLMMO.Authoring.FestivalBook.Merry && SeasonalQuests.Current(State)!=null)
            sections.Add(("Quest dialogue",NpcQuestWords(npc)));
        var selectedChapter = selectedNode is not null
            ? draftChapters.FirstOrDefault(chapter => chapter.Dialogue.Any(line => line.Id == selectedNode))
            : null;
        if (draftChapters.Length > 0)
        {
            var body = new DockPanel();
            var picker = new ComboBox
            {
                ItemsSource = draftChapters, DisplayMemberPath = nameof(ContentRecord.Name),
                Margin = new Thickness(12, 6, 12, 8)
            };
            System.Windows.Automation.AutomationProperties.SetName(picker, "Published NPC chapter");
            DockPanel.SetDock(picker, Dock.Top);
            body.Children.Add(picker);
            var graphHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            body.Children.Add(graphHost);
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedItem is StoryDialogue chapter)
                    graphHost.Content = DialogueGraph(chapter, chapter == selectedChapter ? selectedNode : null, npc.Name);
            };
            picker.SelectedItem = selectedChapter ?? draftChapters[0];
            sections.Add(("Published chapters", body));
        }

        // A single published chapter may also be mirrored on the NPC record by the server.
        // Show a separate graph only if it contains independently authored content.
        var hasIndependentGraph = npc.Dialogue.Count > 0 &&
            !chapters.Any(chapter => ContentFiles.DialogueMatches(npc, chapter) ||
                baseline.StoryDialogues.Any(original => original.Id == chapter.Id && ContentFiles.DialogueMatches(npc, original)));
        if (hasIndependentGraph || (draftChapters.Length == 0 && npc.Id != "merrick_copperkeg"))
            sections.Add(("NPC graph", DialogueGraph(npc, selectedNode)));

        var discovery = ("Item possession", NpcDiscoveryGraph(npc));
        if (npc.Id == "merrick_copperkeg") sections.Insert(0,discovery); else sections.Add(discovery);

        if (sections.Count == 1)
            return sections[0].Content;

        var workspace = Tabs(sections.ToArray());
        if (selectedNode is not null && selectedChapter is null && sections.Any(section => section.Title == "NPC graph"))
            workspace.SelectedIndex = sections.FindIndex(section => section.Title == "NPC graph");
        return workspace;
    }

    private StoryDialogue[] PublishedChaptersFor(Npc npc) => PublishedChaptersFor(working, npc);

    internal static StoryDialogue[] PublishedChaptersFor(ContentSnapshot snapshot, Npc npc)
    {
        var keys = npc.AdditionalFields?.GetValueOrDefault("server") is { ValueKind: JsonValueKind.Object } metadata &&
            metadata.TryGetProperty("dialogueKeys", out var configuredKeys) && configuredKeys.ValueKind == JsonValueKind.Array
            ? configuredKeys.EnumerateArray().Where(key => key.ValueKind == JsonValueKind.String).Select(key => key.GetString()).ToHashSet(StringComparer.Ordinal)
            : [];
        return snapshot.StoryDialogues.Where(chapter => chapter.IsNpcChapter && BelongsToNpc(chapter)).ToArray();

        bool BelongsToNpc(StoryDialogue chapter)
        {
            if (chapter.AdditionalFields?.GetValueOrDefault("server") is { ValueKind: JsonValueKind.Object } source &&
                source.TryGetProperty("npcDefinitionId", out var owner) && owner.ValueKind == JsonValueKind.String &&
                owner.GetString() is { Length: > 0 } ownerId)
                return ownerId == npc.Id;
            return keys.Contains(chapter.Id);
        }
    }

    private bool ConfirmNpcChapterEdits(Window owner, IReadOnlyList<StoryDialogue> edits)
    {
        var changed = new List<(int Index, StoryDialogue Chapter)>();
        foreach (var chapter in edits)
        {
            var original = working.StoryDialogues.FirstOrDefault(record => record.Id == chapter.Id);
            if (original is not null && !ContentFiles.RecordsMatch(original, chapter))
                changed.Add((working.StoryDialogues.IndexOf(original), chapter));
        }
        if (changed.Count == 0)
            return true;

        var answer = MessageBox.Show(owner, "Save your chapter changes to this draft?",
            "Published NPC chapters", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel)
            return false;
        if (answer == MessageBoxResult.Yes)
        {
            foreach (var (index, chapter) in changed)
                working.StoryDialogues[index] = chapter;
            draftDirty = true;
            PersistDraftQuietly();
        }
        return true;
    }
}

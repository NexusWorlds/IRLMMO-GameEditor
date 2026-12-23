using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal static class DungeonDialogue
{
    internal static Npc? Speaker(ContentSnapshot content, DungeonObject source)
    {
        var id = source.Kind switch
        {
            DungeonObjectKind.Npc => source.ContentId,
            DungeonObjectKind.Enemy when source.Interactable => source.DialogueNpcId,
            _ => null
        };
        return id is null ? null : content.Npcs.FirstOrDefault(npc => npc.Id == id);
    }

    internal static IEnumerable<DialogueScript> Scripts(ContentSnapshot content, Npc npc) =>
        new DialogueScript[] { npc }.Concat(MainWindow.PublishedChaptersFor(content, npc))
            .Where(script => script.Dialogue.Any(node => node.Choices.Count > 0));

    internal static bool ValidReply(ContentSnapshot content, DungeonObject source, DungeonRule rule) =>
        Speaker(content, source) is { } npc && Scripts(content, npc).Any(script => script.Id == rule.DialogueScriptId &&
            script.Dialogue.Any(node => node.Choices.Any(choice => choice.Id == rule.DialogueChoiceId)));
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void AddDialogueRuleControls(StackPanel panel, DungeonDefinition dungeon, DungeonRule rule)
        {
            var speakers = dungeon.Objects.Where(obj => DungeonDialogue.Speaker(owner.working, obj) is { } npc &&
                DungeonDialogue.Scripts(owner.working, npc).Any());
            panel.Children.Add(ObjectControl("Dialogue placement", speakers, rule.SourceId, id =>
            {
                rule.SourceId = id;
                rule.DialogueScriptId = rule.DialogueChoiceId = null;
                RenderInspector();
            }));
            if (dungeon.Objects.FirstOrDefault(obj => obj.Id == rule.SourceId) is not { } source ||
                DungeonDialogue.Speaker(owner.working, source) is not { } npc)
                return;

            var scripts = DungeonDialogue.Scripts(owner.working, npc).ToArray();
            var dialogue = Options("Dialogue", scripts.Select(script => new Choice(script.Id, script.Name)), rule.DialogueScriptId ?? "");
            dialogue.SelectionChanged += (_, _) =>
            {
                if (dialogue.SelectedValue is not string id)
                    return;
                rule.DialogueScriptId = id;
                rule.DialogueChoiceId = null;
                Changed();
                RenderInspector();
            };
            panel.Children.Add(owner.Labeled("Dialogue", dialogue));
            if (scripts.FirstOrDefault(script => script.Id == rule.DialogueScriptId) is not { } selectedScript)
                return;

            var replies = selectedScript.Dialogue.SelectMany(node => node.Choices).Select(reply => new Choice(reply.Id, reply.Label));
            var picker = Options("Player reply", replies, rule.DialogueChoiceId ?? "");
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedValue is string id)
                {
                    rule.DialogueChoiceId = id;
                    Changed();
                }
            };
            panel.Children.Add(owner.Labeled("Player reply", picker));
        }

        private bool TryPreviewDungeonDialogue(DungeonPlaytest test, DungeonObject source, Npc speaker)
        {
            if (map is null || test.PendingFight is not null)
                return false;
            var scriptIds = map.Rules.Where(rule => rule.Trigger == DungeonTrigger.DialogueChoice && rule.SourceId == source.Id)
                .Select(rule => rule.DialogueScriptId).ToHashSet();
            var scripts = DungeonDialogue.Scripts(owner.working, speaker).Where(script => scriptIds.Contains(script.Id)).ToArray();
            if (scripts.Length == 0)
                return false;
            var chosen = scripts[0];
            if (scripts.Length > 1)
            {
                var picker = new ComboBox { ItemsSource = scripts, DisplayMemberPath = nameof(DialogueScript.Name), SelectedIndex = 0 };
                var fields = new StackPanel();
                fields.Children.Add(owner.Labeled("Dialogue to preview", picker));
                if (!Prompt(source.Name, fields, () => picker.SelectedItem is DialogueScript, "Open dialogue"))
                    return true;
                chosen = (DialogueScript)picker.SelectedItem;
            }
            owner.PreviewDialogue(chosen, chosen.Dialogue.FirstOrDefault(node => node.Id == chosen.EntryDialogueId) ?? chosen.Dialogue.FirstOrDefault(),
                source.Name, reply => test.ChooseReply(source.Id, chosen.Id, reply.Id));
            UpdateTest();
            return true;
        }
    }
}

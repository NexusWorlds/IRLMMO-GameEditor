using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private Storyboard storyboard = new();
    private bool storyboardDirty;
    private bool returnToStoryboard;

    private FrameworkElement BuildStoryboard()
    {
        var positions = LayoutFor("storyboard");
        var graph = new GraphSurface(positions, MarkGraphLayoutChanged);
        var inspector = new StackPanel();
        graph.SelectionChanged += ShowSelection;
        graph.LinkRequested += Connect;
        graph.DeleteRequested += Remove;
        inspector.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) =>
        {
            MarkChanged();
            Refresh();
        }));

        var editor = GraphPage(graph, inspector,
            GraphSurface.Control("+ Story beat", () => AddBeat(StoryBeatKind.Note)),
            GraphSurface.Control("+ Quest", () => AddBeat(StoryBeatKind.Quest)),
            GraphSurface.Control("+ NPC dialogue", () => AddBeat(StoryBeatKind.NpcDialogue)),
            GraphSurface.Control("+ Story dialogue", () => AddBeat(StoryBeatKind.StoryDialogue)),
            GraphSurface.Control("Save workspace", () => SaveDraft()));
        Refresh();
        if (storyboard.Beats.FirstOrDefault() is { } first)
            graph.Select(first.Id);
        else
            ShowSelection(null);
        return editor;

        void Refresh()
        {
            graph.SetContent(storyboard.Beats.Select(beat =>
            {
                var target = Target(beat);
                var (label, color) = beat.Kind switch
                {
                    StoryBeatKind.Quest => ("QUEST", QuestGold),
                    StoryBeatKind.NpcDialogue => ("NPC DIALOGUE", NpcBlue),
                    StoryBeatKind.StoryDialogue => ("STORY DIALOGUE", ReplyMint),
                    _ => ("STORY BEAT", "#BEA5F5")
                };
                var title = string.IsNullOrWhiteSpace(beat.Title) ? target?.Name ?? "Untitled beat" : beat.Title;
                var line = (target as DialogueScript)?.Dialogue.FirstOrDefault(node => node.Id == beat.DialogueNodeId);
                var summary = beat.Kind == StoryBeatKind.Note ? beat.Notes
                    : target is null ? $"Missing link · {beat.RecordId}"
                    : line is not null ? line.Text : string.IsNullOrWhiteSpace(beat.Notes) ? target.Name : beat.Notes;
                return new CanvasCard(beat.Id, label, title, summary, color);
            }).ToArray(), storyboard.Links.Select(link => new CanvasLink(link.From, link.To)).ToArray());
        }

        void AddBeat(StoryBeatKind kind)
        {
            ContentRecord? target = kind switch
            {
                StoryBeatKind.Quest => ChooseRecord("Link a quest", working.Quests),
                StoryBeatKind.NpcDialogue => ChooseRecord("Link an NPC dialogue", working.Npcs),
                StoryBeatKind.StoryDialogue => ChooseRecord("Link a story dialogue", working.StoryDialogues),
                _ => null
            };
            if (kind != StoryBeatKind.Note && target is null)
                return;

            var beat = Add(storyboard.Beats, new StoryBeat
            {
                Id = NewId("beat"), Kind = kind, Title = kind == StoryBeatKind.Note ? "New story beat" : "",
                RecordId = target?.Id ?? ""
            });
            MarkChanged();
            Refresh();
            graph.Select(beat.Id);
            graph.FocusCard(beat.Id);
        }

        string? Connect(string from, string to)
        {
            var link = new StoryLink(from, to);
            if (storyboard.Links.Contains(link))
                return null;
            storyboard.Links.Add(link);
            MarkChanged();
            Refresh();
            ShowSelection(graph.SelectedKey);
            return null;
        }

        void Remove(string key)
        {
            if (storyboard.Beats.FirstOrDefault(beat => beat.Id == key) is not { } beat)
                return;

            foreach (var link in storyboard.Links.Where(link => link.From == key || link.To == key).ToArray())
                storyboard.Links.Remove(link);
            storyboard.Beats.Remove(beat);
            positions.Remove(key);
            MarkChanged();
            Refresh();
            graph.Select(storyboard.Beats.FirstOrDefault()?.Id);
            ShowSelection(graph.SelectedKey);
        }

        void ShowSelection(string? key)
        {
            inspector.Children.Clear();
            if (storyboard.Beats.FirstOrDefault(beat => beat.Id == key) is not { } beat)
            {
                InspectorHeading(inspector, "Storyboard", "#BEA5F5");
                inspector.Children.Add(Hint("Add a story beat or link existing game content. Connect the cards to map out how events unfold."));
                inspector.Children.Add(Hint("Private planning. Saved in your draft and kept out of exports."));
                return;
            }

            inspector.DataContext = beat;
            InspectorHeading(inspector, beat.Kind == StoryBeatKind.Note ? "Story beat" : "Linked content", "#BEA5F5");
            inspector.Children.Add(Field("Card title", nameof(StoryBeat.Title)));
            inspector.Children.Add(Field("Planning notes", nameof(StoryBeat.Notes), multiline: true));
            if (Target(beat) is { } target)
            {
                inspector.Children.Add(Label(target.Name));
                if (target is DialogueScript script && script.Dialogue.Count > 0)
                {
                    inspector.Children.Add(Labeled("Dialogue line", Picker(script.Dialogue, nameof(DialogueNode.Id),
                        nameof(DialogueNode.Text), nameof(StoryBeat.DialogueNodeId))));
                    inspector.Children.Add(Buttons(Button("Use entry line", () =>
                    {
                        beat.DialogueNodeId = "";
                        MarkChanged();
                        Refresh();
                        ShowSelection(key);
                    })));
                }
                inspector.Children.Add(Buttons(Button(target is DialogueScript ? "Open linked dialogue" : "Open linked quest",
                    () => OpenStoryboardTarget(beat))));
            }
            else if (beat.Kind != StoryBeatKind.Note)
                inspector.Children.Add(Hint($"Missing record · {beat.RecordId}"));

            inspector.Children.Add(EditLinkBox(graph, beat.Id, link =>
            {
                storyboard.Links.Remove(new StoryLink(link.From, link.To));
                MarkChanged();
                Refresh();
                ShowSelection(key);
            }));
            inspector.Children.Add(Buttons(Button("Remove card", () => Remove(beat.Id))));
        }

        void MarkChanged()
        {
            storyboardDirty = true;
            Status.Text = "Storyboard changed · Save draft to keep your planning.";
        }
    }

    private ContentRecord? Target(StoryBeat beat) => beat.Kind switch
    {
        StoryBeatKind.Quest => FindRecord(CatalogueKind.Quest, beat.RecordId),
        StoryBeatKind.NpcDialogue => FindRecord(CatalogueKind.Npc, beat.RecordId),
        StoryBeatKind.StoryDialogue => FindRecord(CatalogueKind.StoryDialogue, beat.RecordId),
        _ => null
    };

    private void OpenStoryboardTarget(StoryBeat beat)
    {
        var target = Target(beat);
        var section = target switch
        {
            Npc => NpcSection,
            Quest => QuestSection,
            StoryDialogue => StoryDialogueSection,
            _ => -1
        };
        if (target is null || section < 0 || !NavigateTo(section, target.Id))
            return;

        returnToStoryboard = true;
        UpdateBackButton();
        if (target is DialogueScript)
            OpenAdvancedEditor(beat.DialogueNodeId);
    }

    private void UpdateBackButton()
    {
        BackToNpcButton.Content = returnToStoryboard ? "‹ Back to Storyboard" : "‹ Back to NPC";
        BackToNpcButton.Visibility = returnToStoryboard || returnToNpc is not null
            ? Visibility.Visible : Visibility.Collapsed;
    }
}

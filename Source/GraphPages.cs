using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private static readonly string NpcBlue = "#7ABAF9";
    private static readonly string ReplyMint = "#65DEC0";
    private static readonly string QuestGold = "#F3CB7C";

    private FrameworkElement DialogueGraph(DialogueScript script, string? selectedNode = null, string? speaker = null)
    {
        var isStory = script is StoryDialogue { IsNpcChapter: false };
        var lineLabel = isStory ? "Story line" : "NPC line";
        var positions = LayoutFor((script is StoryDialogue ? "story-dialogue:" : "dialogue:") + script.Id);
        var graph = new GraphSurface(positions, MarkGraphLayoutChanged);
        var inspector = new StackPanel();
        MarkRecord(inspector, script);
        var nodes = new Dictionary<string, DialogueNode>(StringComparer.Ordinal);
        var replies = new Dictionary<string, (DialogueNode Owner, DialogueChoice Choice)>(StringComparer.Ordinal);

        graph.SelectionChanged += ShowSelection;
        graph.LinkRequested += Connect;
        graph.DeleteRequested += Remove;
        inspector.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));

        var surface = GraphPage(graph, inspector,
            GraphSurface.Control("+ " + lineLabel, AddLine),
            GraphSurface.Control("+ Player reply", AddReply),
            GraphSurface.Control("Set start", SetStart),
            GraphSurface.Control("▶ Play", () => { if (CommitEdits()) PreviewDialogue(script, null, speaker); }, "Play from the start"));

        Refresh();
        var entry = script.Dialogue.FirstOrDefault(node => node.Id == script.EntryDialogueId) ?? script.Dialogue.FirstOrDefault();
        if (selectedNode is not null && nodes.ContainsKey(selectedNode))
        {
            graph.Select(selectedNode);
            surface.Loaded += (_, _) => graph.Dispatcher.BeginInvoke(new Action(() => graph.FocusCard(selectedNode)));
        }
        else if (entry is not null)
            graph.Select(entry.Id);
        else
            ShowSelection(null);
        return surface;

        void Refresh()
        {
            nodes.Clear();
            replies.Clear();
            var cards = new List<CanvasCard>();
            var links = new List<CanvasLink>();
            var ordered = script.Dialogue.OrderByDescending(node => node.Id == script.EntryDialogueId);
            foreach (var node in ordered)
            {
                nodes[node.Id] = node;
                cards.Add(new(node.Id, lineLabel.ToUpperInvariant(), DialogueSpeaker(script, node, speaker), node.Text, NpcBlue, Badge: node.Id == script.EntryDialogueId ? "START" : ""));
                foreach (var choice in node.Choices)
                {
                    var key = ReplyKey(node, choice);
                    replies[key] = (node, choice);
                    var target = script.Dialogue.FirstOrDefault(candidate => candidate.Id == choice.NextNodeId);
                    var detail = (choice.Action, target) switch
                    {
                        ("offerQuest" or "turnInQuest", _) => string.IsNullOrEmpty(choice.QuestId) ? "Choose a quest" : QuestName(choice.QuestId),
                        ("shop", _) => "Open shop",
                        ("close", null) => "End conversation",
                        (_, not null) => target.Text,
                        _ => "Connect to a dialogue line"
                    };
                    if (DialogueConditions.Describe(choice) is { Length: > 0 } condition)
                        detail = "If " + condition + " · " + detail;

                    cards.Add(new(key, "PLAYER REPLY", choice.Label, detail, ReplyMint));
                    links.Add(new(node.Id, key));
                    if (target is not null)
                        links.Add(new(key, target.Id));
                }
            }

            graph.SetContent(cards, links);
        }

        void AddLine()
        {
            if (!CommitEdits())
                return;

            var node = Add(script.Dialogue, new DialogueNode { Id = NewId("dialogue"), Text = "New " + lineLabel.ToLowerInvariant() });
            if (script.EntryDialogueId.Length == 0)
                script.EntryDialogueId = node.Id;
            Refresh();
            graph.Select(node.Id);
            graph.FocusCard(node.Id);
        }

        void AddReply()
        {
            if (!CommitEdits())
                return;

            DialogueNode? owner = null;
            if (graph.SelectedKey is { } key)
                owner = nodes.GetValueOrDefault(key) ?? replies.GetValueOrDefault(key).Owner;
            owner ??= script.Dialogue.FirstOrDefault(node => node.Id == script.EntryDialogueId) ?? script.Dialogue.FirstOrDefault();
            if (owner is null)
            {
                graph.SetMessage("Add a dialogue line first. Player replies belong to the selected line.");
                return;
            }

            var choice = Add(owner.Choices, new DialogueChoice { Id = NewId("reply"), Label = "New player reply", Action = "close" });
            var replyKey = ReplyKey(owner, choice);
            Refresh();
            graph.Select(replyKey);
            graph.FocusCard(replyKey);
        }

        void SetStart()
        {
            if (graph.SelectedKey is not { } key || !nodes.ContainsKey(key))
            {
                graph.SetMessage("Select a dialogue line to use as the start.");
                return;
            }
            script.EntryDialogueId = key;
            Refresh();
            ShowSelection(key);
            graph.SetMessage("Start line updated.");
        }

        string? Connect(string from, string to)
        {
            if (!CommitEdits())
                return "Correct the highlighted field before connecting bubbles.";

            if (nodes.TryGetValue(from, out var parent) && replies.TryGetValue(to, out var destination))
            {
                if (destination.Owner == parent)
                    return null;
                if (parent.Choices.Any(reply => reply.Id == destination.Choice.Id))
                    return "This line already has a reply with that ID.";

                destination.Owner.Choices.Remove(destination.Choice);
                parent.Choices.Add(destination.Choice);
                var replacement = ReplyKey(parent, destination.Choice);
                if (positions.Remove(to, out var point))
                {
                    positions[replacement] = point;
                    MarkGraphLayoutChanged();
                }
                Refresh();
                graph.Select(replacement);
                return null;
            }

            if (replies.TryGetValue(from, out var source) && nodes.ContainsKey(to))
            {
                source.Choice.NextNodeId = to;
                if (source.Choice.Action == "close")
                    source.Choice.Action = "";
                Refresh();
                ShowSelection(graph.SelectedKey);
                return null;
            }

            return "Connect a dialogue line to a player reply, or a reply to a dialogue line.";
        }

        void Remove(string key)
        {
            if (nodes.TryGetValue(key, out var node))
            {
                if (MessageBox.Show(EditorDialogOwner, "Remove this line and its player replies?", "Remove dialogue line",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
                    return;
                script.Dialogue.Remove(node);
                foreach (var choice in script.Dialogue.SelectMany(item => item.Choices))
                {
                    if (choice.NextNodeId != key)
                        continue;
                    choice.NextNodeId = "";
                    if (choice.Action.Length == 0)
                        choice.Action = "close";
                }
                if (script.EntryDialogueId == key)
                    script.EntryDialogueId = script.Dialogue.FirstOrDefault()?.Id ?? "";
            }
            else if (replies.TryGetValue(key, out var reply))
                reply.Owner.Choices.Remove(reply.Choice);
            else
                return;

            Refresh();
            graph.Select(script.Dialogue.FirstOrDefault(item => item.Id == script.EntryDialogueId)?.Id);
            ShowSelection(graph.SelectedKey);
        }

        void ShowSelection(string? key)
        {
            inspector.Children.Clear();
            if (key is null)
            {
                InspectorHeading(inspector, "Dialogue", NpcBlue);
                inspector.Children.Add(Hint("Add a line to start a conversation."));
                return;
            }

            if (nodes.TryGetValue(key, out var node))
            {
                inspector.DataContext = node;
                InspectorHeading(inspector, lineLabel, NpcBlue);
                if (isStory)
                    inspector.Children.Add(DialogueField("Speaker", nameof(DialogueNode.Speaker)));
                inspector.Children.Add(DialogueField(isStory ? "Dialogue text" : "What the NPC says", nameof(DialogueNode.Text), multiline: true));
                inspector.Children.Add(Buttons(Button("+ Player reply", AddReply), Button("Remove line", () => Remove(key))));
                return;
            }

            if (!replies.TryGetValue(key, out var answer))
                return;

            inspector.DataContext = answer.Choice;
            InspectorHeading(inspector, "Player reply", ReplyMint);
            inspector.Children.Add(DialogueField("What the player says", nameof(DialogueChoice.Label), multiline: true));
            inspector.Children.Add(DialogueConditionFields(script, answer.Choice, Refresh));
            inspector.Children.Add(Labeled("Action", ChoiceList(
                isStory ? ["", "close", "offerQuest", "turnInQuest"] : ["", "close", "shop", "offerQuest", "turnInQuest"], nameof(DialogueChoice.Action))));
            inspector.Children.Add(Labeled("Quest", Picker(working.Quests, nameof(Quest.Id), nameof(Quest.Name), nameof(DialogueChoice.QuestId))));
            if (answer.Choice.QuestId.Length > 0)
                inspector.Children.Add(Buttons(Button("Open quest", () =>
                {
                    if (working.Quests.Any(quest => quest.Id == answer.Choice.QuestId))
                        OpenQuestFromDialogue(script, answer.Choice.QuestId);
                })));
            inspector.Children.Add(EditLinkBox(graph, key, () =>
            {
                answer.Choice.NextNodeId = "";
                if (answer.Choice.Action.Length == 0)
                    answer.Choice.Action = "close";
                Refresh();
                ShowSelection(key);
            }));
            inspector.Children.Add(Buttons(Button("Remove reply", () => Remove(key))));
        }
    }

    private FrameworkElement QuestGraph(Quest quest)
    {
        var positions = LayoutFor("quest:" + quest.Id);
        var graph = new GraphSurface(positions, MarkGraphLayoutChanged);
        var inspector = new StackPanel();
        var steps = new Dictionary<string, QuestStep>(StringComparer.Ordinal);
        graph.SelectionChanged += ShowSelection;
        if(quest.Festival==null){
            graph.LinkRequested += Connect;
            graph.DeleteRequested += Remove;
        }
        inspector.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));

        var page = quest.Festival!=null ? GraphPage(graph,inspector,GraphSurface.Control("Check flow",CheckFlow)) : GraphPage(graph, inspector,
            GraphSurface.Control("+ Condition", () => AddStep(QuestStepKind.Condition)),
            GraphSurface.Control("+ Objective", () => AddStep(QuestStepKind.Objective)),
            GraphSurface.Control("+ Reward", () => AddStep(QuestStepKind.Reward)),
            GraphSurface.Control("Festival quests",()=>{
                  recentSeason="frostlight";
                  if(NavigateTo(16)&&EditorHost.Content is SeasonWorkspace page)
                      page.Dispatcher.InvokeAsync(()=>page.OpenFestivalQuests(),System.Windows.Threading.DispatcherPriority.ContextIdle);
              }),
              GraphSurface.Control("Check flow", CheckFlow));
        Refresh();
        graph.Select(QuestFlow.Offer);
        return page;

        void Refresh()
        {
            steps.Clear();
            var ordered = QuestFlow.Steps(quest);
            var availableColumns = ordered.Select(step => step.Kind).Distinct().ToList();
            var cards = new List<CanvasCard>();
            foreach (var step in ordered)
            {
                if (!steps.TryAdd(step.Id, step))
                    continue;
                var column = availableColumns.IndexOf(step.Kind);
                var card = step.Kind switch
                {
                    QuestStepKind.Offer => new CanvasCard(step.Id, "OFFER", quest.Name, NpcName(quest, quest.OfferNpcId), NpcBlue, HasInput: false, Badge: "START", Column: column),
                    QuestStepKind.Condition => RuleCard(step, "CONDITION", "#BEA5F5", column),
                    QuestStepKind.Objective => RuleCard(step, "OBJECTIVE", "#78BCF3", column),
                    QuestStepKind.TurnIn => new CanvasCard(step.Id, "TURN-IN", NpcName(quest, quest.TurnInNpcId),
                        quest.Festival!=null?(quest.Id==IRLMMO.Authoring.FestivalBook.Heart?"Frostlight Idol":$"{quest.Festival.Tokens} Frostlight tokens"):$"{quest.Experience:N0} XP  ·  {quest.Gold:N0} gold", ReplyMint, Column: column),
                    _ => RuleCard(step, "REWARD", QuestGold, column)
                };
                cards.Add(card);
            }
            graph.SetContent(cards, QuestFlow.Connections(quest).Select(link => new CanvasLink(link.From, link.To)).ToArray());
        }

        CanvasCard RuleCard(QuestStep step, string kind, string color, int column)
        {
            var rule = step.Rule!;
            var target = DungeonQuestRules.IsDungeon(rule)?DungeonQuestRules.Caption(dungeonProject,rule):working.Items.FirstOrDefault(item => item.Id == rule.Target)?.Name ?? rule.Target;
            return new(step.Id, kind, FriendlyRule(rule.Kind), target.Length == 0
                ? $"Amount {rule.Amount}" : $"{target}  ·  {rule.Amount}", color, Column: column);
        }

        void AddStep(QuestStepKind kind)
        {
            if (!CommitEdits())
                return;

            var key = QuestFlow.AddRule(quest, kind);
            Refresh();
            graph.Select(key);
            graph.FocusCard(key);
        }

        string? Connect(string from, string to)
        {
            if (!CommitEdits())
                return "Correct the highlighted field before connecting bubbles.";

            var error = QuestFlow.Connect(quest, from, to);
            if (error is null)
            {
                Refresh();
                ShowSelection(graph.SelectedKey);
            }
            return error;
        }

        void Remove(string key)
        {
            if (!steps.TryGetValue(key, out var step) || step.Rule is null)
                return;

            positions.Remove(key);
            var changedIds = QuestFlow.DeleteRule(quest, step);
            var savedPositions = changedIds.Where(entry => positions.ContainsKey(entry.Key))
                .ToDictionary(entry => entry.Value, entry => positions[entry.Key], StringComparer.Ordinal);
            foreach (var oldId in changedIds.Keys)
                positions.Remove(oldId);
            foreach (var position in savedPositions)
                positions[position.Key] = position.Value;
            if (savedPositions.Count > 0)
                MarkGraphLayoutChanged();

            Refresh();
            graph.Select(QuestFlow.Offer);
        }

        void CheckFlow()
        {
            var issues = QuestFlow.Validate(quest).ToArray();
            if (issues.Length > 0)
                ShowText("Quest flow checks", string.Join(Environment.NewLine, issues));
            else
                graph.SetMessage("Quest flow has valid connections.");
        }

        void ShowSelection(string? key)
        {
            inspector.Children.Clear();
            if (key is null || !steps.TryGetValue(key, out var step))
                return;

            inspector.DataContext = quest;
            if(quest.Festival!=null){
                var fields=(ScrollViewer)(step.Kind==QuestStepKind.TurnIn?SeasonalWords(quest):SeasonalDetails(quest));
                var body=(FrameworkElement)fields.Content;
                fields.Content=null;
                inspector.Children.Add(body);
                return;
            }
            switch (step.Kind)
            {
                case QuestStepKind.Offer:
                    InspectorHeading(inspector, "Quest offer", NpcBlue);
                    inspector.Children.Add(Field("Quest name", nameof(Quest.Name)));
                    inspector.Children.Add(Field("Description", nameof(Quest.Description), multiline: true));
                    inspector.Children.Add(QuestNpcLookup(quest, "Offer NPC", nameof(Quest.OfferNpcId)));
                    break;
                case QuestStepKind.TurnIn:
                    InspectorHeading(inspector, "Turn-in", ReplyMint);
                    inspector.Children.Add(QuestNpcLookup(quest, "Turn-in NPC", nameof(Quest.TurnInNpcId)));
                    inspector.Children.Add(Field("Experience", nameof(Quest.Experience)));
                    inspector.Children.Add(Field("Gold", nameof(Quest.Gold)));
                    break;
                default:
                    inspector.DataContext = step.Rule;
                    InspectorHeading(inspector, step.Kind.ToString(), step.Kind == QuestStepKind.Condition ? "#BEA5F5" : NpcBlue);
                    AddRuleFields(step);
                    break;
            }

            inspector.Children.Add(EditLinkBox(graph, step.Id, edge =>
            {
                QuestFlow.Disconnect(quest, edge.From, edge.To);
                Refresh();
                ShowSelection(step.Id);
            }));
            if (step.Rule is not null)
                inspector.Children.Add(Buttons(Button("Remove bubble", () => Remove(key))));
        }

        void AddRuleFields(QuestStep step)
        {
            if (step.Rule is { } rule)
                inspector.Children.Add(QuestRuleFields(quest, rule, step.Kind, Refresh));
        }
    }

    private static string ReplyKey(DialogueNode owner, DialogueChoice choice) => "reply/" + owner.Id + "/" + choice.Id;
    private string QuestName(string id) => working.Quests.FirstOrDefault(quest => quest.Id == id)?.Name ?? id;
    private string NpcName(Quest quest, string id) => VeilkeeperQuest.IsGuide(quest, id) ? VeilkeeperQuest.Display : NpcName(id);

    private string NpcName(string id) => working.Npcs.FirstOrDefault(npc => npc.Id == id)?.Name ??
        (id.Length == 0 ? "Choose an NPC" : id);
    private static string FriendlyRule(string kind) => kind switch
    {
        "minLevel" => "Minimum level", "class" => "Character class", "hasItem" => "Item in inventory",
        "completedQuest" => "Completed quest", "collectItem" => "Collect item", "defeatEnemy" => "Defeat enemy",
        "talkToNpc" => "Talk to NPC", "visitLocation" => "Visit location", "item" => "Item reward",
        "unlockProfession" => "Unlock profession", "unlockClass" => "Unlock class",
        "unlockContent" => "Unlock content", _ when DungeonQuestRules.Labels.TryGetValue(kind,out var task) => task, _ => kind.Length == 0 ? "Choose a type" : kind
    };

    private Dictionary<string, GraphPosition> LayoutFor(string scope)
    {
        if (!graphLayouts.TryGetValue(scope, out var positions))
        {
            positions = new(StringComparer.Ordinal);
            graphLayouts[scope] = positions;
        }
        return positions;
    }

    private void MarkGraphLayoutChanged() => graphLayoutDirty = true;

    private static ComboBox ChoiceList(IEnumerable<string> choices, string property)
    {
        return LookupPicker(Keys(choices), property, choices.Contains(""));
    }

    private FrameworkElement EditLinkBox(GraphSurface graph, string key, Action disconnect) =>
        EditLinkBox(graph, key, _ => disconnect());

    private FrameworkElement EditLinkBox(GraphSurface graph, string key, Action<CanvasLink> disconnect)
    {
        var section = new StackPanel();
        var links = graph.Links.Where(edge => edge.From == key).ToArray();
        if (links.Length == 0)
            return section;

        section.Children.Add(Label("Connects to"));
        foreach (var link in links)
        {
            var target = graph.Cards.FirstOrDefault(card => card.Key == link.To);
            if (target is null)
                continue;

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var unlink = GraphSurface.Control("×", () => disconnect(link), "Disconnect " + target.Title);
            DockPanel.SetDock(unlink, Dock.Right);
            row.Children.Add(unlink);
            var jump = GraphSurface.Control(target.Title, () =>
            {
                graph.Select(link.To);
                graph.FocusCard(link.To);
            }, "Go to " + target.Title);
            jump.HorizontalContentAlignment = HorizontalAlignment.Left;
            jump.Content = new TextBlock { Text = target.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            row.Children.Add(jump);
            section.Children.Add(row);
        }
        return section;
    }

    private static void InspectorHeading(Panel panel, string title, string accent)
    {
        panel.Children.Add(new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 2), BorderBrush = GraphSurface.ColorBrush(accent),
            Padding = new Thickness(0, 0, 0, 8),
            Child = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold }
        });
    }

    private FrameworkElement GraphPage(GraphSurface graph, StackPanel inspector, params Button[] buttons)
    {
        var main = new DockPanel { LastChildFill = true, Background = GraphSurface.ColorBrush("#101A28") };
        var body = new Grid();
        body.ColumnDefinitions.Add(new());
        var inspectorColumn = new ColumnDefinition { Width = new GridLength(276) };
        body.ColumnDefinitions.Add(inspectorColumn);

        var tools = Buttons(buttons);
        tools.Margin = new Thickness(0);
        var bar = new DockPanel { LastChildFill = true };
        var toggle = new CheckBox
        {
            Content = "Inspector", IsChecked = true, Foreground = GraphSurface.ColorBrush("#CFDAE8"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 3, 0)
        };
        toggle.Checked += (_, _) => inspectorColumn.Width = new GridLength(276);
        toggle.Unchecked += (_, _) => inspectorColumn.Width = new GridLength(0);
        DockPanel.SetDock(toggle, Dock.Right);
        bar.Children.Add(toggle);
        bar.Children.Add(tools);

        var toolbar = new Border
        {
            Padding = new Thickness(10, 7, 8, 7), Child = bar, Background = GraphSurface.ColorBrush("#172637"),
            BorderBrush = GraphSurface.ColorBrush("#334357"), BorderThickness = new Thickness(0, 0, 0, 1)
        };
        DockPanel.SetDock(toolbar, Dock.Top);
        main.Children.Add(toolbar);

        body.Children.Add(graph);
        inspector.Margin = new Thickness(14, 14, 13, 15);
        var form = new Border
        {
            Background = GraphSurface.ColorBrush("#F2F5FA"), ClipToBounds = true,
            BorderBrush = GraphSurface.ColorBrush("#31445A"), BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new ScrollViewer { Content = inspector, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        Grid.SetColumn(form, 1);
        body.Children.Add(form);
        main.Children.Add(body);
        return main;
    }
}

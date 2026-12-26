using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private TabControl StoryDialogueEditor(StoryDialogue story)
    {
        if (story.IsNpcChapter)
            return Tabs(("Published chapter", Page(Hint("This scene belongs to an NPC. Open that NPC to work on its conversation."))));

        var details = new StackPanel { DataContext = story };
        details.Children.Add(DialogueField("Popup title", nameof(StoryDialogue.Name)));
        details.Children.Add(Field("Notes", nameof(StoryDialogue.Description), multiline: true));
        details.Children.Add(Labeled("When to show it", ChoiceList(
            ["First time entering game", "New character introduction", "Major event", "Manual"], nameof(StoryDialogue.Trigger))));
        details.Children.Add(Field("Event key (for major events)", nameof(StoryDialogue.EventKey)));

        var rows = Table(story.Dialogue, TextColumn("Speaker / heading", nameof(DialogueNode.Speaker), 1, true),
            TextColumn("Message", nameof(DialogueNode.Text), 2, true));
        rows.IsReadOnly = true;
        var body = new StackPanel();
        var pages = new StackPanel();
        pages.Children.Add(Hint("Write one screen at a time. Players continue through the screens in order."));
        pages.Children.Add(rows);
        pages.Children.Add(Buttons(Button("+ Screen", () =>
        {
            var node = Add(story.Dialogue, new DialogueNode { Id = NewId("screen"), Text = "New story screen" });
            UpdateEntry();
            rows.SelectedItem = node;
        }), Button("Move up", () => Move(-1)), Button("Move down", () => Move(1)), Button("Remove", () =>
        {
            if (rows.SelectedItem is not DialogueNode page)
                return;
            var index = rows.SelectedIndex;
            story.Dialogue.Remove(page);
            foreach (var choice in story.Dialogue.SelectMany(node => node.Choices).Where(choice => choice.NextNodeId == page.Id))
                choice.NextNodeId = "";
            UpdateEntry();
            rows.SelectedIndex = Math.Min(index, story.Dialogue.Count - 1);
        })));
        pages.Children.Add(body);
        rows.SelectionChanged += (_, _) => Select();
        rows.SelectedIndex = story.Dialogue.Count > 0 ? 0 : -1;
        return Tabs(("Details", Page(details)), ("Screens", Page(pages)));

        void Select()
        {
            body.Children.Clear();
            if (rows.SelectedItem is not DialogueNode page)
                return;
            body.DataContext = page;
            body.Children.Add(DialogueField("Speaker or heading", nameof(DialogueNode.Speaker)));
            body.Children.Add(DialogueField("Popup message", nameof(DialogueNode.Text), multiline: true));
        }

        void UpdateEntry() => story.EntryDialogueId = story.Dialogue.FirstOrDefault()?.Id ?? "";

        void Move(int offset)
        {
            var current = rows.SelectedIndex;
            var next = current + offset;
            if (current < 0 || next < 0 || next >= story.Dialogue.Count)
                return;
            story.Dialogue.Move(current, next);
            rows.SelectedIndex = next;
            UpdateEntry();
        }
    }

    private void PreviewStoryPopup(StoryDialogue story, string? startId)
    {
        if (story.Dialogue.Count == 0)
        {
            Status.Text = "Add a screen to preview this story popup.";
            return;
        }

        var screens = story.Dialogue.ToList();
        var index = Math.Max(0, screens.FindIndex(page => page.Id == (startId ?? story.EntryDialogueId)));
        var content = new StackPanel { Margin = new Thickness(25) };
        var heading = Label("");
        var message = new TextBlock { FontSize = 17, Margin = new Thickness(0, 8, 0, 18), TextWrapping = TextWrapping.Wrap };
        var position = Hint("");
        var controls = new StackPanel();
        content.Children.Add(Hint(DialogueVariablePreview.Example));
        content.Children.Add(heading);
        content.Children.Add(message);
        content.Children.Add(position);
        content.Children.Add(controls);

        var popup = new Window
        {
            Owner = EditorDialogOwner, Title = DialogueVariablePreview.Render(story.Name), Width = 515, Height = 360,
            MinHeight = 275, MinWidth = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = WebsiteTheme.Panel, Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        popup.Resources.MergedDictionaries.Add(Resources);
        ShowScreen();
        popup.ShowDialog();

        void ShowScreen()
        {
            var page = screens[index];
            heading.Text = DialogueVariablePreview.Render(string.IsNullOrWhiteSpace(page.Speaker) ? story.Name : page.Speaker);
            message.Text = DialogueVariablePreview.Render(page.Text);
            position.Text = $"Screen {index + 1} of {screens.Count}";
            controls.Children.Clear();
            foreach (var choice in page.Choices)
                controls.Children.Add(Button(DialogueVariablePreview.Render(choice.Label), () => Go(screens.FindIndex(node => node.Id == choice.NextNodeId))));
            var back = Button("Back", () => Go(index - 1));
            back.IsEnabled = index > 0;
            controls.Children.Add(Buttons(back, Button(index == screens.Count - 1 ? "Done" : "Continue", () => Go(index + 1))));
        }

        void Go(int target)
        {
            if (target < 0 || target >= screens.Count)
            {
                popup.Close();
                return;
            }
            index = target;
            ShowScreen();
        }
    }
}

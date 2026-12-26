using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private FrameworkElement EnemyAppearanceEditor(Enemy enemy)
    {
        var panel = new StackPanel { DataContext = enemy, Background = WebsiteTheme.Card };
        var entries = new Dictionary<string, AuditVisual>(StringComparer.Ordinal);
        var variations = new ComboBox { DisplayMemberPath = "Label", SelectedValuePath = "Key", MaxDropDownHeight = 280 };
        var saved = Labeled("Saved variations", variations);
        saved.Visibility = Visibility.Collapsed;
        var selector = new ComboBox { IsEditable = true, IsTextSearchEnabled = false };
        selector.SetBinding(ComboBox.TextProperty, Edit(nameof(Enemy.VisualAssetKey)));
        var animation = new ComboBox();
        var frame = new WorkshopActor { Height = 238, Foot = .5, ClipToBounds = true };
        var state = Hint("");
        panel.Children.Add(Button("Browse enemy and boss avatars",()=>{
            var graph=Audit();
            var current=graph.Visual(enemy.VisualAssetKey);
            var category=current?.Category??(enemy.Rank is "boss" or "world_boss"?"Boss avatars":"Enemy avatars");
            if(PickRows("Choose avatar",graph.Rows.Values.Where(x=>x.Value is AuditVisual {ActorKind:"wild_creature"}),current,true,category) is {} row){
                Choose(row.Id);
            }
        }));
        panel.Children.Add(saved);
        variations.SelectionChanged += (_, _) => {
            if (variations.SelectedValue is string key && key != enemy.VisualAssetKey) Choose(key);
        };
        panel.Children.Add(new Expander{Header="Visual asset key",Content=AppearancePicker("Visual asset", selector)});
        panel.Children.Add(Labeled("Preview pose", animation));
        panel.Children.Add(new Border
        {
            Child = frame, Background = WebsiteTheme.Card, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 10, 0, 6)
        });
        panel.Children.Add(state);
        panel.Children.Add(Button("Locate Android project…", () =>
        {
            var picker = new OpenFolderDialog { Title = "Select the IRLMMO.Android project folder" };
            if (picker.ShowDialog(this) != true)
                return;
            if (!SetAndroidDirectory(picker.FolderName))
            {
                state.Text = "Choose a folder containing the IRLMMO Android project.";
                return;
            }
            LoadCatalogue();
        }));

        panel.Loaded += (_, _) => LoadCatalogue();
        panel.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, args) => {
            if (args.TargetObject == selector) SelectVisual();
        }));
        animation.SelectionChanged += (_, _) => ShowFrame();
        return Page(panel);

        void Choose(string key)
        {
            selector.SetCurrentValue(ComboBox.TextProperty, key);
            selector.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }

        void LoadCatalogue()
        {
            if (androidDirectory is null)
            {
                state.Text = "Locate your Android project to load monster previews.";
                return;
            }

            var assetsRoot = Path.GetFullPath(Path.Combine(androidDirectory, "app", "src", "main", "assets"));
            try
            {
                entries = AuditVisual.ReadAll(assetsRoot).Where(entry => entry.ActorKind == "wild_creature"
                        && entry.Renderer == "sprite_sheet" && !string.IsNullOrWhiteSpace(entry.VisualAssetKey))
                    .ToDictionary(entry => entry.VisualAssetKey, StringComparer.Ordinal);
                var current = enemy.VisualAssetKey;
                selector.ItemsSource = entries.Keys.Order(StringComparer.Ordinal).ToArray();
                if(selector.Text != current) Choose(current);
                var choices = entries.Values.Where(v => v.VariantOf != null).OrderBy(v => v.DisplayName)
                    .Select(v => new { Key = v.VisualAssetKey, Label = v.DisplayName + "   /   " + v.VisualAssetKey }).ToArray();
                variations.ItemsSource = choices;
                saved.Visibility = choices.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                SelectVisual();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                frame.ClearPreview();
                saved.Visibility = Visibility.Collapsed;
                state.Text = "Monster catalogue could not be loaded.";
            }
        }

        void SelectVisual()
        {
            var prior = animation.SelectedItem as string;
            // Two skins can share the same list of pose names. Clear the old selection
            // so choosing the same pose on another skin always loads its own artwork.
            animation.SelectedIndex = -1;
            variations.SelectedValue = entries.GetValueOrDefault(enemy.VisualAssetKey)?.VariantOf == null
                ? null : enemy.VisualAssetKey;
            if (!entries.TryGetValue(enemy.VisualAssetKey, out var visual))
            {
                animation.ItemsSource = null;
                frame.ClearPreview();
                state.Text = string.IsNullOrWhiteSpace(enemy.VisualAssetKey) ? "Choose an enemy sprite."
                    : "This visual key has no local sprite preview.";
                return;
            }

            animation.ItemsSource = visual.Animations.Keys.ToArray();
            animation.SelectedItem = prior is not null && visual.Animations.ContainsKey(prior) ? prior : "idle";
            if (animation.SelectedItem is null)
                animation.SelectedIndex = 0;
        }

        void ShowFrame()
        {
            if (!entries.TryGetValue(enemy.VisualAssetKey, out var visual) ||
                animation.SelectedItem is not string pose || !visual.Animations.ContainsKey(pose))
                return;

            try
            {
                frame.Play(visual, pose);
                var source = visual.VariantOf == null ? "" : $"   /   Variation of {visual.VariantOf}";
                state.Text = (visual.Boss ? "BOSS AVATAR / " : "") + $"{visual.DisplayName}   /   {pose}{source}";
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                InvalidOperationException or ArgumentException or FormatException or NotSupportedException)
            {
                frame.ClearPreview();
                state.Text = "This sprite frame could not be displayed.";
            }
        }
    }

}

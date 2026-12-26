using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private static void PopulateNpcEquipment(Appearance look, Dictionary<AppearanceField,ComboBox> selectors,
        Expander panel, AvatarPreview? atlas)
    {
        var pieces = atlas == null ? Array.Empty<AvatarLayer>() : AvatarLayer.Catalogue(atlas)
            .Where(l => l.CustomEquipment).OrderBy(l => l.EarlierVersion)
            .ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Style).ToArray();
        var tiles = new UniformGrid { Columns = 2 };
        var missing = new List<string>();
        foreach (var (field, selector) in selectors)
        {
            var choices = new List<StyleOption>();
            if (field.Optional) choices.Add(new(-1, "None"));
            var slot = pieces.Where(l => l.Category == field.Category).ToArray();
            var value = field.Read(look);
            if (field.IsCustom(value) && !slot.Any(l => l.Style == value))
            {
                choices.Add(new(value, $"Unavailable · {value}"));
                missing.Add(field.Label + " " + value);
            }
            foreach (var piece in slot)
            {
                choices.Add(new(piece.Style, piece.EarlierVersion ? piece.DisplayName : $"{piece.Name} · {piece.Style}"));
                if (piece.EarlierVersion) continue;
                var tile = new Button
                {
                    Margin = new Thickness(2), Padding = new Thickness(5,4,5,4),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    ToolTip = $"Equip {piece.Name} · {field.Label} {piece.Style}"
                };
                System.Windows.Automation.AutomationProperties.SetName(tile, (string)tile.ToolTip);
                var body = new DockPanel();
                var art = new Image { Width = 36, Height = 36, Stretch = Stretch.Uniform };
                // Defer drawing until the custom equipment section is visible.
                art.Loaded += (_, _) =>
                {
                    if (art.Source != null) return;
                    try { art.Source = atlas!.Isolate(piece.Skin); }
                    catch (Exception error) when (error is not OutOfMemoryException) { tile.ToolTip = error.Message; }
                };
                body.Children.Add(new Border { Child = art, Background = WebsiteTheme.Card, CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(3), Margin = new Thickness(0,0,6,0) });
                var caption = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                caption.Children.Add(new TextBlock { Text = piece.Name, FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 });
                caption.Children.Add(new TextBlock { Text = field.Label, FontSize = 11, Opacity = .78 });
                body.Children.Add(caption);
                tile.Content = body;
                tile.Click += (_, _) => selector.SetCurrentValue(Selector.SelectedValueProperty, piece.Style);
                tiles.Children.Add(tile);
            }
            choices.AddRange(Enumerable.Range(0, field.Count).Select(i => new StyleOption(i, (i + 1).ToString())));
            // Replacing the item list must never write a temporary empty selection into the draft.
            BindingOperations.ClearBinding(selector, Selector.SelectedValueProperty);
            selector.ItemsSource = choices;
            selector.SetBinding(Selector.SelectedValueProperty, Edit(field.Property));
        }
        var content = new StackPanel();
        if (missing.Count > 0)
            content.Children.Add(new TextBlock { Text = "Missing custom art for " + string.Join(", ",missing) +
                ". Select the matching Android project to preview these styles.", TextWrapping = TextWrapping.Wrap,
                Foreground = WebsiteTheme.Solid(0x984F12), Margin = new Thickness(3,5,3,5) });
        if (tiles.Children.Count > 0)
            content.Children.Add(new ScrollViewer { Content = tiles, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        panel.Content = content;
        panel.Visibility = content.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

public partial class IconPickerWindow : Window
{
    private readonly IconCatalogue catalogue;
    private IconAsset? selected;
    private bool ready;
    public string? PickedKey { get; private set; }

    internal IconPickerWindow(IconCatalogue catalogue, string currentKey, string suggestedCategory, string context)
    {
        this.catalogue = catalogue;
        InitializeComponent();
        Categories.ItemsSource = IconCatalogue.Categories;
        var existing = catalogue.Find(currentKey);
        Categories.SelectedItem = existing?.Category ?? suggestedCategory;
        ContextLabel.Text = suggestedCategory == IconCatalogue.All ? context : $"{context}  ·  Showing {suggestedCategory.ToLowerInvariant()}";
        ready = true;
        FilterChanged(this, new RoutedEventArgs());
        SelectIcon(existing);
        if (existing is not null && Tiles.Items.Cast<IconAsset[]>().FirstOrDefault(row => row.Contains(existing)) is { } currentRow)
            Tiles.ScrollIntoView(currentRow);
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!ready)
            return;

        var group = Categories.SelectedItem as string ?? IconCatalogue.All;
        var results = catalogue.Search(group, SearchBox.Text);
        Tiles.ItemsSource = results.Chunk(5).ToArray();
        if (Tiles.Items.Count > 0)
            Tiles.ScrollIntoView(Tiles.Items[0]);
        CountLabel.Text = $"{results.Count:N0} {(results.Count == 1 ? "icon" : "icons")}";
        EmptyLabel.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (selected is not null && !results.Contains(selected))
            SelectIcon(null);
    }

    private void TileClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: IconAsset icon })
            SelectIcon(icon);
    }

    private void TileDoubleClicked(object sender, MouseButtonEventArgs e)
    {
        TileClicked(sender, e);
        Confirm();
    }

    private void UseClicked(object sender, RoutedEventArgs e) => Confirm();

    private void SelectIcon(IconAsset? icon)
    {
        selected = icon;
        Preview.Source = icon?.Thumbnail;
        SelectedName.Text = icon?.Name ?? "Choose a thumbnail";
        SelectedKey.Text = icon?.Key ?? "";
        UseButton.IsEnabled = icon is not null;
    }

    private void Confirm()
    {
        if (selected is null)
            return;
        PickedKey = selected.Key;
        DialogResult = true;
    }
}

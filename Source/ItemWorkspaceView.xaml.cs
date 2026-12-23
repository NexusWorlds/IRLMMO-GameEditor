using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class ItemWorkspaceView : UserControl
{
    private readonly IList items;
    private readonly ListCollectionView view;
    private string? selectedId;
    private bool synchronizing = true;

    public event Action<Item>? ItemSelected;
    public event Action? SaveRequested;
    public event Action? RevertRequested;
    public event Action? NewRequested;

    internal ItemWorkspaceView(IList items, Func<string, ImageSource?> thumbnail)
    {
        this.items = items;
        InitializeComponent();
        ((ItemThumbnailConverter)Resources["CatalogueThumbnail"]).Resolve = thumbnail;
        view = new ListCollectionView(items) { Filter = MatchesFilters };
        view.SortDescriptions.Add(new SortDescription(nameof(Item.Name), ListSortDirection.Ascending));
        Catalogue.ItemsSource = view;
        Reload(null);
        synchronizing = false;
    }

    internal void SetCard(FrameworkElement editor, bool hasItem, string status)
    {
        ItemCard.Content = editor;
        SaveItemButton.IsEnabled = hasItem;
        RevertItemButton.IsEnabled = hasItem;
        ItemState.Text = status;
    }

    internal void SetStatus(string status) => ItemState.Text = status;

    internal void SelectItem(string? id, bool reveal = false)
    {
        selectedId = id;
        Synchronize(() =>
        {
            var match = FindVisibleItem();
            if (match is null && reveal && id is not null)
            {
                ResetFilters();
                view.Refresh();
                UpdateResults();
                match = FindVisibleItem();
            }
            Catalogue.SelectedItem = match;
            if (match is not null)
                Catalogue.ScrollIntoView(match);
        });
    }

    internal void Reload(string? id)
    {
        selectedId = id;
        Synchronize(() =>
        {
            ResetOptions(Categories, "All categories", "Uncategorized", items.Cast<Item>().Select(item => item.Category));
            ResetOptions(Slots, "All slots", "No slot", items.Cast<Item>().Select(item => item.EquipmentSlot));
            view.Refresh();
            Catalogue.SelectedItem = FindVisibleItem();
            UpdateResults();
        });
    }

    private bool MatchesFilters(object entry)
    {
        if (entry is not Item item)
            return false;

        var query = SearchText.Text.Trim();
        return MatchesOption(item.Category, Categories.SelectedItem as FilterOption) &&
               MatchesOption(item.EquipmentSlot, Slots.SelectedItem as FilterOption) &&
               (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Description.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private static bool MatchesOption(string value, FilterOption? choice) =>
        choice?.Value is null || string.Equals(value.Trim(), choice.Value, StringComparison.OrdinalIgnoreCase);

    private static void ResetOptions(ComboBox picker, string anyLabel, string emptyLabel, IEnumerable<string> values)
    {
        var selected = (picker.SelectedItem as FilterOption)?.Value;
        var options = new List<FilterOption> { new(null, anyLabel) };
        options.AddRange(values.Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .Select(value => new FilterOption(value, value.Length == 0 ? emptyLabel : value)));
        picker.ItemsSource = options;
        picker.SelectedItem = options.FirstOrDefault(option =>
            string.Equals(option.Value, selected, StringComparison.OrdinalIgnoreCase)) ?? options[0];
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!synchronizing)
            RefreshFilters();
    }

    private void RefreshFilters() => Synchronize(() =>
    {
        view.Refresh();
        Catalogue.SelectedItem = FindVisibleItem();
        UpdateResults();
    });

    private void ClearClicked(object sender, RoutedEventArgs e)
    {
        Synchronize(ResetFilters);
        RefreshFilters();
    }

    private void ResetFilters()
    {
        SearchText.Clear();
        Categories.SelectedIndex = 0;
        Slots.SelectedIndex = 0;
    }

    private void UpdateResults()
    {
        ResultCount.Text = $"{view.Count:N0} of {items.Count:N0}";
        EmptyResults.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        ClearFiltersButton.IsEnabled = SearchText.Text.Length > 0 || Categories.SelectedIndex > 0 || Slots.SelectedIndex > 0;
    }

    private Item? FindVisibleItem() => selectedId is null ? null :
        view.Cast<Item>().FirstOrDefault(item => item.Id == selectedId);

    private void ResizeCatalogue(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged)
            return;

        var remaining = e.NewSize.Width - Catalogue.Columns[0].ActualWidth - Catalogue.Columns[4].ActualWidth
            - SystemParameters.VerticalScrollBarWidth - 3;
        // The item name gets about half of the space available to the text columns.
        Catalogue.Columns[1].Width = new DataGridLength(Math.Max(Catalogue.Columns[1].MinWidth, remaining * .48));
        Catalogue.Columns[2].Width = new DataGridLength(Math.Max(Catalogue.Columns[2].MinWidth, remaining * .29));
        Catalogue.Columns[3].Width = new DataGridLength(Math.Max(Catalogue.Columns[3].MinWidth, remaining * .23));
    }

    private void CatalogueChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!synchronizing && Catalogue.SelectedItem is Item item && item.Id != selectedId)
            ItemSelected?.Invoke(item);
    }

    private void Synchronize(Action action)
    {
        var wasSynchronizing = synchronizing;
        synchronizing = true;
        try { action(); }
        finally { synchronizing = wasSynchronizing; }
    }

    private void SaveClicked(object sender, RoutedEventArgs e) => SaveRequested?.Invoke();
    private void RevertClicked(object sender, RoutedEventArgs e) => RevertRequested?.Invoke();
    private void NewClicked(object sender, RoutedEventArgs e) => NewRequested?.Invoke();

    private sealed record FilterOption(string? Value, string Label);
}

public sealed class ItemThumbnailConverter : IValueConverter
{
    internal Func<string, ImageSource?>? Resolve { get; set; }

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string key && key.Length > 0 ? Resolve?.Invoke(key) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

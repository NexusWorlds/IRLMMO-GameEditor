
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class RecordWorkspaceView : UserControl
{
    private readonly IList records;
    private readonly ListCollectionView view;
    private readonly CatalogueFilter[] filters;
    private readonly List<ComboBox> filterControls = [];
    private readonly (DataGridColumn Column, double Weight)[] stretchColumns;
    private string? selectedId;
    private bool synchronizing = true;

    public event Action<ContentRecord>? RecordSelected;
    public event Action? SaveRequested;
    public event Action? RevertRequested;
    public event Action? NewRequested;
    public event Action? AdvancedRequested;

    internal RecordWorkspaceView(CatalogueKind kind, IList records, Func<ContentRecord, ImageSource?> thumbnail)
    {
        this.records = records;
        filters = CatalogueMetadata.Filters(kind);
        InitializeComponent();
        CatalogueTitle.Text = CatalogueMetadata.Title(kind);
        AutomationProperties.SetName(Catalogue, CatalogueTitle.Text);
        NewButton.Content = kind switch { CatalogueKind.Npc => "+ New NPC", CatalogueKind.Quest => "+ New Quest", CatalogueKind.StoryDialogue => "+ New Popup", CatalogueKind.Enemy => "+ New Enemy", CatalogueKind.Recipe => "+ New Recipe", _ => "+ New Item" };
        AdvancedButton.Content = kind switch
        {
            CatalogueKind.Quest => "Advanced Quest Editor",
            CatalogueKind.Enemy => "Mechanics Editor",
            CatalogueKind.StoryDialogue => "Preview Popup",
            _ => "Dialogue Editor"
        };
        AdvancedButton.Visibility = kind is CatalogueKind.Item or CatalogueKind.Recipe ? Visibility.Collapsed : Visibility.Visible;
        if (kind is CatalogueKind.PlayerClass or CatalogueKind.ServerSetting)
        {
            NewButton.Visibility = Visibility.Collapsed;
            AdvancedButton.Visibility = Visibility.Collapsed;
        }
        ((ItemThumbnailConverter)Resources["CatalogueThumbnail"]).Resolve = thumbnail;
        stretchColumns = ConfigureColumns(kind);
        Filters.Columns = filters.Length;
        foreach (var filter in filters)
        {
            var picker = new ComboBox { DisplayMemberPath = "Label" };
            AutomationProperties.SetName(picker, filter.Label + " filter");
            picker.SelectionChanged += FilterChanged;
            filterControls.Add(picker);
            var group = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            group.Children.Add(new TextBlock { Text = filter.Label, Margin = new Thickness(0, 0, 0, 3) });
            group.Children.Add(picker);
            Filters.Children.Add(group);
        }
        view = new ListCollectionView(records) { Filter = MatchesFilters };
        if (kind == CatalogueKind.Recipe)
            view.SortDescriptions.Add(new SortDescription(nameof(Recipe.Profession), ListSortDirection.Ascending));
        if (kind == CatalogueKind.ServerSetting)
            view.SortDescriptions.Add(new SortDescription(nameof(ServerSetting.Category), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new SortDescription(nameof(ContentRecord.CatalogueName), ListSortDirection.Ascending));
        Catalogue.ItemsSource = view;
        Reload(null);
        synchronizing = false;
    }

    private Func<ContentAudit>? auditProvider;
    private ContentAudit? currentUsage;
    internal void EnableUsage(Func<ContentAudit> provider,Action inspect){
        auditProvider=provider;
        WhereButton.Visibility=UsageFilter.Visibility=Visibility.Visible;
        WhereButton.Click+=(_,_)=>inspect();
        UsageFilter.ItemsSource=AuditRow.Filters;
        UsageFilter.SelectedIndex=0;
        UsageFilter.SelectionChanged+=(_,args)=>{
            if(synchronizing)return;
            CalculateUsage();RefreshFilters();
        };
    }
    private void CalculateUsage()=>currentUsage=UsageFilter.SelectedIndex>0?auditProvider?.Invoke():null;

    internal void SetCard(FrameworkElement editor, bool hasRecord, string status)
    {
        RecordCard.Content = editor;
        WhereButton.IsEnabled=hasRecord;
        SaveButton.IsEnabled = hasRecord;
        RevertButton.IsEnabled = hasRecord;
        AdvancedButton.IsEnabled = hasRecord;
        SetStatus(status);
    }

    internal void SetStatus(string status) => RecordState.Text = status;

    internal void SelectRecord(string? id, bool reveal = false)
    {
        selectedId = id;
        Synchronize(() =>
        {
            var match = FindVisibleRecord();
            if (match is null && reveal && id is not null)
            {
                ResetFilters();
                view.Refresh();
                UpdateResults();
                match = FindVisibleRecord();
            }
            Catalogue.SelectedItem = match;
            if (match is not null)
                Catalogue.ScrollIntoView(match);
        });
    }

    internal void Reload(string? id, Action? update = null)
    {
        selectedId = id;
        Synchronize(() =>
        {
            update?.Invoke();
            CalculateUsage();
            for (var index = 0; index < filters.Length; index++)
                ResetOptions(filterControls[index], filters[index], records.Cast<ContentRecord>());
            view.Refresh();
            Catalogue.SelectedItem = FindVisibleRecord();
            UpdateResults();
        });
    }

    private bool MatchesFilters(object entry)
    {
        if (entry is not ContentRecord record || record is StoryDialogue { IsNpcChapter: true })
            return false;

        if(UsageFilter.SelectedIndex>0 && currentUsage?.Record(record)?.Matches((string)UsageFilter.SelectedItem)!=true)return false;
        var query = SearchText.Text.Trim();
        if (!record.CatalogueName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
            !record.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
            !record.Id.Contains(query, StringComparison.OrdinalIgnoreCase) &&
            !CatalogueMetadata.Description(record).Contains(query, StringComparison.OrdinalIgnoreCase))
            return false;

        for (var index = 0; index < filters.Length; index++)
        {
            if (filterControls[index].SelectedItem is FilterOption { Value: { } value } &&
                !string.Equals(filters[index].Value(record).Trim(), value, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static void ResetOptions(ComboBox picker, CatalogueFilter filter, IEnumerable<ContentRecord> records)
    {
        var selected = (picker.SelectedItem as FilterOption)?.Value;
        var options = new List<FilterOption> { new(null, filter.AllLabel) };
        options.AddRange(records.Select(record => filter.Value(record).Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .Select(value => new FilterOption(value, value.Length == 0 ? filter.EmptyLabel : value)));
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
        Catalogue.SelectedItem = FindVisibleRecord();
        UpdateResults();
    });

    private void ClearClicked(object sender, RoutedEventArgs e)
    {
        Synchronize(ResetFilters);
        RefreshFilters();
    }

    private void ResetFilters()
    {
        UsageFilter.SelectedIndex=0;
        currentUsage=null;
        SearchText.Clear();
        foreach (var filter in filterControls)
            filter.SelectedIndex = 0;
    }

    private void UpdateResults()
    {
        ResultCount.Text = $"{view.Count:N0} of {records.Count:N0}";
        EmptyResults.Visibility = view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        ClearFiltersButton.IsEnabled = UsageFilter.SelectedIndex>0 || SearchText.Text.Length > 0 || filterControls.Any(filter => filter.SelectedIndex > 0);
    }

    private ContentRecord? FindVisibleRecord() => selectedId is null ? null :
        view.Cast<ContentRecord>().FirstOrDefault(record => record.Id == selectedId);

    private (DataGridColumn Column, double Weight)[] ConfigureColumns(CatalogueKind kind)
    {
        var icon = Catalogue.Columns[0];
        Catalogue.Columns.Clear();
        if (kind is CatalogueKind.Item or CatalogueKind.Enemy or CatalogueKind.Npc or CatalogueKind.Quest or CatalogueKind.Recipe)
            Catalogue.Columns.Add(icon);

        var definitions = kind switch
        {
            CatalogueKind.Npc => new[] { ("NPC", nameof(Npc.Name), .46, 88), ("Type", nameof(Npc.CatalogueType), .26, 64),
                ("Mentor", nameof(Npc.CatalogueMentor), .28, 70) },
            CatalogueKind.Quest => new[] { ("Quest", nameof(Quest.Name), .41, 82), ("Type", nameof(Quest.CatalogueType), .23, 68),
                ("Class", nameof(Quest.CatalogueClass), .16, 50), ("Profession", nameof(Quest.CatalogueProfession), .20, 64) },
            CatalogueKind.StoryDialogue => new[] { ("Dialogue", nameof(StoryDialogue.Name), .46, 85),
                ("Trigger", nameof(StoryDialogue.Trigger), .27, 70), ("Event key", nameof(StoryDialogue.EventKey), .27, 62) },
            CatalogueKind.Enemy => new[] { ("Enemy", nameof(Enemy.CatalogueName), .45, 85),
                ("Rank", nameof(Enemy.CatalogueRank), .19, 75), ("Faction", nameof(Enemy.FactionKey), .26, 61),
                ("Level", "Stats.Level", .10, 39) },
            CatalogueKind.PlayerClass => new[] { ("Class", nameof(PlayerClass.Name), .65, 85),
                ("Role", nameof(PlayerClass.Role), .35, 65) },
            CatalogueKind.Recipe => new[] { ("Recipe", nameof(Recipe.Name), .55, 80),
                ("Profession", nameof(Recipe.Profession), .30, 62), ("Lv.", nameof(Recipe.RequiredProfessionLevel), .15, 39) },
            CatalogueKind.ServerSetting => new[] { ("Setting", nameof(ServerSetting.Name), .70, 100),
                ("Category", nameof(ServerSetting.Category), .30, 75) },
            _ => new[] { ("Item", nameof(Item.Name), .48, 96), ("Category", nameof(Item.Category), .29, 74),
                ("Slot", nameof(Item.EquipmentSlot), .23, 55), ("Lv.", nameof(Item.RequiredLevel), 0d, 42) }
        };
        var stretch = new List<(DataGridColumn, double)>();
        foreach (var (header, path, weight, minimum) in definitions)
        {
            var column = new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path), Width = minimum, MinWidth = minimum,
                ElementStyle = (Style)Resources["CatalogueCellText"]
            };
            Catalogue.Columns.Add(column);
            if (weight > 0)
                stretch.Add((column, weight));
        }
        return stretch.ToArray();
    }

    private void ResizeCatalogue(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || stretchColumns is null)
            return;

        var fixedWidth = Catalogue.Columns.Where(column => !stretchColumns.Any(entry => entry.Column == column))
            .Sum(column => column.Width.Value);
        var remaining = e.NewSize.Width - fixedWidth - SystemParameters.VerticalScrollBarWidth - 3;
        foreach (var (column, weight) in stretchColumns)
            column.Width = new DataGridLength(Math.Max(column.MinWidth, remaining * weight));
    }

    private void CatalogueChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!synchronizing && Catalogue.SelectedItem is ContentRecord record && record.Id != selectedId)
            RecordSelected?.Invoke(record);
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
    private void AdvancedClicked(object sender, RoutedEventArgs e) => AdvancedRequested?.Invoke();

    private sealed record FilterOption(string? Value, string Label);
}

public sealed class ItemThumbnailConverter : IValueConverter
{
    internal Func<ContentRecord, ImageSource?>? Resolve { get; set; }

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is ContentRecord item ? Resolve?.Invoke(item) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

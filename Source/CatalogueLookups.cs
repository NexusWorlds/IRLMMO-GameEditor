using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public sealed record LookupOption(string Id, string Name, string? Description = null, bool Selectable = true)
{
    public string Label => Id.Length == 0 || Name == Id ? Name : $"{Name} · {Id}";
}

public sealed record LookupOptionSet(string Source, IReadOnlyList<LookupOption> Options);

public partial class MainWindow
{
    private DataGrid? classAbilityTable;

    private static LookupOption[] Keys(IEnumerable<string?> entries) =>
        entries.OfType<string>().Where(key => !string.IsNullOrWhiteSpace(key)).Distinct(StringComparer.Ordinal)
            .Select(key => new LookupOption(key, CatalogueMetadata.Humanize(key))).ToArray();

    private LookupOptionSet ChoicesFor(string key, IEnumerable<string?> fallback)
    {
        if (working.Lookups.TryGetValue(key, out var synced) && synced.Options.Count > 0)
            return synced;
        return new("Current draft and editor catalogue", Keys(fallback));
    }

    private static ComboBox LookupPicker(IEnumerable<LookupOption> options, string property, bool allowBlank = false)
    {
        var available = options.Where(row => row.Id.Length > 0).DistinctBy(row => row.Id, StringComparer.Ordinal)
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var picker = new ComboBox
        {
            IsEditable = false, IsTextSearchEnabled = true,
            DisplayMemberPath = nameof(LookupOption.Label), SelectedValuePath = nameof(LookupOption.Id),
            MaxDropDownHeight = 380
        };
        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(UIElement.IsEnabledProperty, new Binding(nameof(LookupOption.Selectable))));
        picker.ItemContainerStyle = itemStyle;
        picker.DataContextChanged += (_, args) => Bind(args.NewValue);
        Bind(picker.DataContext);
        return picker;

        void Bind(object? context)
        {
            BindingOperations.ClearBinding(picker, Selector.SelectedValueProperty);
            var current = context?.GetType().GetProperty(property)?.GetValue(context) as string;
            var entries = available.ToList();
            if (allowBlank || string.IsNullOrEmpty(current))
                entries.Insert(0, new("", allowBlank ? "None" : "Choose a value", Selectable: allowBlank));
            if (!string.IsNullOrEmpty(current) && available.All(row => row.Id != current))
                entries.Insert(0, new(current, "Existing value · unavailable in this catalogue", Selectable: false));
            picker.ItemsSource = entries;
            if (context is null)
                return;
            var binding = Edit(property);
            binding.TargetNullValue = "";
            if (property is "BindingRuleOverride" or "LearningSourceKey" or "GrantedAbilityId" or "RelatedClass" or "RelatedProfession")
                binding.Converter = EmptyAsNull.Instance;
            picker.SetBinding(Selector.SelectedValueProperty, binding);
        }
    }

    private sealed class EmptyAsNull : IValueConverter
    {
        internal static readonly EmptyAsNull Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value ?? "";
        public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string { Length: > 0 } id ? id : null;
    }

    private StackPanel ValueLookup(string label, string property, string key, IEnumerable<string?> fallback, bool allowBlank = false)
    {
        var set = ChoicesFor(key, fallback);
        var picker = LookupPicker(set.Options, property, allowBlank);
        return LookupWithLink(label, picker, id =>
        {
            var option = set.Options.FirstOrDefault(row => row.Id == id);
            ShowText(option?.Name ?? label, string.Join(Environment.NewLine + Environment.NewLine,
                new[] { id, option?.Description, set.Source }.Where(value => !string.IsNullOrWhiteSpace(value))));
        });
    }

    private StackPanel RecordLookup(string label, string property, IEnumerable<ContentRecord> records, bool allowBlank = false)
    {
        var byId = records.DistinctBy(record => record.Id, StringComparer.Ordinal).ToDictionary(record => record.Id, StringComparer.Ordinal);
        var picker = LookupPicker(byId.Values.Select(record => new LookupOption(record.Id, record.CatalogueName)), property, allowBlank);
        SharedLookup(picker,label,id=>PickRecord("Choose "+label,byId.Values,id)?.Id);
        if(!allowBlank)picker.ContextMenu=null;
        return LookupWithLink(label, picker, id =>
        {
            if (byId.TryGetValue(id, out var record))
                OpenSourceRecord(record);
            else
                Status.Text = $"The current draft has no source record for {id}.";
        }, byId.ContainsKey);
    }

    private StackPanel LookupWithLink(string label, ComboBox picker, Action<string> open, Func<string, bool>? exists = null)
    {
        var button = Button("Open source", () =>
        {
            if (picker.SelectedValue is string { Length: > 0 } id && (exists?.Invoke(id) ?? true))
                open(id);
        });
        button.Margin = new Thickness(6, 0, 0, 0);
        button.ToolTip = "Opens the selected record or the catalogue entry for this value.";
        void UpdateLink() => button.IsEnabled = picker.SelectedValue is string { Length: > 0 } id && (exists?.Invoke(id) ?? true);
        picker.SelectionChanged += (_, _) => UpdateLink();
        UpdateLink();
        var layout = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        layout.Children.Add(button);
        layout.Children.Add(picker);
        System.Windows.Automation.AutomationProperties.SetName(picker, label);
        return Labeled(label, layout);
    }

    private void OpenSourceRecord(ContentRecord record) => RunAfterAdvancedEditor(() => NavigateToSourceRecord(record));

    private void NavigateToSourceRecord(ContentRecord record)
    {
        switch (record)
        {
            case ClassAbility ability:
                if (!NavigateTo((int)CatalogueKind.PlayerClass, ability.ClassId))
                    return;
                SelectCardTab("Abilities");
                if (classAbilityTable?.ItemsSource is IEnumerable<ClassAbility> abilities)
                    classAbilityTable.SelectedItem = abilities.FirstOrDefault(row => row.Id == ability.Id);
                return;
            case EnemyAbility ability:
                ShowText(ability.Name, ability.Description + Environment.NewLine + ability.AbilityKey);
                return;
            case EnemyPhase phase:
                ShowText(phase.Name, phase.Notes + Environment.NewLine + $"Starts at {phase.StartsAtHealthPercent:G}% health.");
                return;
            case Npc:
                JumpTo(NpcSection, record.Id);
                return;
            case Quest:
                JumpTo(QuestSection, record.Id);
                return;
            case Item:
                OpenLinkedTab(CatalogueKind.Item, record.Id, "Details");
                return;
            case Enemy:
                JumpTo(EnemiesSection, record.Id);
                return;
            case PlayerClass:
                JumpTo((int)CatalogueKind.PlayerClass, record.Id);
                return;
            case StoryDialogue:
                JumpTo(StoryDialogueSection, record.Id);
                return;
            case Recipe:
                JumpTo((int)CatalogueKind.Recipe, record.Id);
                return;
        }
    }

    private void SelectCardTab(string name)
    {
        if (recordTabs is { } tabs && tabs.Items.OfType<TabItem>().FirstOrDefault(tab => Equals(tab.Header, name)) is { } match)
            tabs.SelectedItem = match;
    }

    private IEnumerable<string> AbilityKeys(Func<ClassAbility, string> select) =>
        working.Classes.SelectMany(playerClass => playerClass.Abilities).Select(select);

    private StackPanel ProfessionLookup(string label, string property)
    {
        var byId = working.Professions.Count > 0
            ? working.Professions.Select(pair => new LookupOption(pair.Key, pair.Value)).ToArray()
            : Keys(new[] { "alchemy", "blacksmithing", "herbalism", "leatherworking", "mining", "skinning", "tailoring" });
        var set = working.Lookups.GetValueOrDefault("recipe.profession") ?? new LookupOptionSet("Profession catalogue", byId);
        var picker = LookupPicker(set.Options, property, allowBlank: true);
        return LookupWithLink(label, picker, id =>
        {
            var row = set.Options.FirstOrDefault(option => option.Id == id);
            ShowText(row?.Name ?? "Profession", string.Join(Environment.NewLine + Environment.NewLine,
                new[] { id, row?.Description, set.Source }.Where(value => !string.IsNullOrWhiteSpace(value))));
        });
    }
}

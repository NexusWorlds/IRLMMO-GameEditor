using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal static partial class EditorInputHelp
{
    private sealed record Help(string Description, string Use, string? Example = null);
    private sealed record Input(string Label, string Property, object? Context, Type? ValueType);

    private static bool installed;

    internal static void Install()
    {
        if (installed)
            return;
        installed = true;
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(AddHelpOnLoad));
    }

    private static void AddHelpOnLoad(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement element || !ReferenceEquals(args.Source, element) || !IsInput(element))
            return;
        var reference = element is TextBox or ComboBox
            ? (FrameworkElement?)FindParent<DataGridCell>(element) ??
              (element is TextBox ? FindParent<ComboBox>(element) : null) ?? element
            : element;
        SetHelp(element, reference);
    }

    internal static void LoadField(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement element || !ReferenceEquals(element,args.Source)) return;
        if (element is not DataGridCell && FindParent<DataGridCell>(element) != null) return;
        if (element is TextBox && FindParent<ComboBox>(element) != null) return;
        FieldMarkers.Attach(element, element is DataGridCell cell ? ColumnBinding(cell.Column) : ControlBinding(element));
    }

    private static bool IsInput(FrameworkElement element) => element is
        TextBox { IsReadOnly: false } or PasswordBox or Selector and not TabControl or Slider or
        ButtonBase and not RepeatButton and not DataGridColumnHeader or MenuItem or
        DataGridCell or DataGridColumnHeader or DungeonCanvas or GraphSurface or EnemyCurveChart;

    private static void SetHelp(FrameworkElement element, FrameworkElement reference)
    {
        if (element.ToolTip is not (null or string) || element is DataGridCell { IsReadOnly: true })
            return;
        var input = DescribeInput(reference);
        var help = DescribeHelp(reference, input);
        if (element.ToolTip is string existing && !string.IsNullOrWhiteSpace(existing) &&
            !existing.Equals(input.Label, StringComparison.OrdinalIgnoreCase))
            help = help with { Description = existing };
        element.ToolTip = Render(input.Label, help);
        ToolTipService.SetShowOnDisabled(element, true);
        ToolTipService.SetShowDuration(element, 24_000);
    }

    private static FrameworkElement Render(string label, Help help)
    {
        var stack = new StackPanel { MaxWidth = 350 };
        stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(Line(help.Description));
        stack.Children.Add(Line(help.Use));
        if (help.Example is { Length: > 0 } example)
            stack.Children.Add(Line(example));
        return stack;

        static TextBlock Line(string value) =>
            new() { Text = value, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
    }

    private static Input DescribeInput(FrameworkElement element)
    {
        var cell = element as DataGridCell ?? FindParent<DataGridCell>(element);
        var column = cell?.Column ?? (element as DataGridColumnHeader)?.Column;
        var path = column is null ? ControlBinding(element) : ColumnBinding(column);
        var context = cell?.DataContext ?? element.DataContext;
        var name = AutomationProperties.GetName(element);
        if (string.IsNullOrWhiteSpace(name))
            name = Caption(column?.Header) ?? (element is HeaderedItemsControl headered ? Caption(headered.Header) : null)
                ?? (element is ContentControl control ? Caption(control.Content) : null) ?? PreviousLabel(element)
                ?? (element.Name.Length > 0 ? Humanize(element.Name) : null);

        var property = path?.Split('.')[^1] ?? "";
        var contextType = context?.GetType();
        var valueType = property.Length > 0 && !property.Contains('[') ? contextType?.GetProperty(property)?.PropertyType : null;
        return new(name ?? (property.Length > 0 ? Humanize(property) : DefaultLabel(element)), property, context,
            valueType is null ? null : Nullable.GetUnderlyingType(valueType) ?? valueType);
    }

    private static string? Caption(object? content) => content switch
    {
        string text when !string.IsNullOrWhiteSpace(text) => text.Trim(),
        TextBlock block when !string.IsNullOrWhiteSpace(block.Text) => block.Text.Trim(),
        _ => null
    };

    private static string? PreviousLabel(FrameworkElement element)
    {
        if (element.Parent is not Panel panel)
            return null;
        var index = panel.Children.IndexOf(element);
        if (index > 0 && panel.Children[index - 1] is TextBlock label && !string.IsNullOrWhiteSpace(label.Text))
            return label.Text.Trim();
        return null;
    }

    private static string? ControlBinding(FrameworkElement element)
    {
        var target = element switch
        {
            TextBox => TextBox.TextProperty,
            ComboBox box when box.IsEditable && box.GetBindingExpression(ComboBox.TextProperty) is not null => ComboBox.TextProperty,
            ComboBox combo when combo.GetBindingExpression(Selector.SelectedItemProperty) != null => Selector.SelectedItemProperty,
            ComboBox => Selector.SelectedValueProperty,
            ToggleButton => ToggleButton.IsCheckedProperty,
            Slider => RangeBase.ValueProperty,
            _ => null
        };
        return target is null ? null : BindingOperations.GetBinding(element, target)?.Path?.Path;
    }

    private static string? ColumnBinding(DataGridColumn column) => column switch
    {
        DataGridBoundColumn bound => (bound.Binding as Binding)?.Path?.Path,
        DataGridComboBoxColumn pick => (pick.SelectedValueBinding as Binding)?.Path?.Path
            ?? (pick.SelectedItemBinding as Binding)?.Path?.Path,
        _ => null
    };

    private static T? FindParent<T>(DependencyObject element) where T : DependencyObject
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is T match)
                return match;
        return null;
    }

    private static string DefaultLabel(FrameworkElement element) => element switch
    {
        ComboBox => "Choice",
        ListBox or DataGrid => "Selection",
        DungeonCanvas => "Dungeon map",
        GraphSurface => "Graph canvas",
        EnemyCurveChart => "Level preview chart",
        _ => Humanize(element.GetType().Name)
    };

    private static string Humanize(string text) => IdentifierBoundary().Replace(text.Replace('_', ' '), " ");

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex IdentifierBoundary();

    private static Help DescribeHelp(FrameworkElement element, Input input)
    {
        if (input.Context is ServerSetting setting && input.Property == nameof(ServerSetting.Value))
        {
            var increment = setting.WholeNumber ? "a whole number" : "a number";
            var unit = string.IsNullOrEmpty(setting.Unit) ? "" : $" {setting.Unit}";
            return new(setting.Description, $"Enter {increment} from {setting.Minimum:G} to {setting.Maximum:G}{unit}. Save to include the proposed value in Review Changes.",
                $"The value when this card opened was {setting.Value:G}{unit}.");
        }

        if (input.Context is PlayerClass && input.Property.StartsWith("PrimaryAffinity[", StringComparison.Ordinal))
            return new($"Level-one affinity adjustment for {input.Label}.", "Enter a positive or negative stat adjustment. The five class affinities must sum to zero.",
                "For example, +3 adds three points to the universal starting value for that stat.");

        var key = input.Context is null ? "" : $"{input.Context.GetType().Name}.{input.Property}";
        if (FieldHelp.TryGetValue(key, out var contextual) ||
            FieldHelp.TryGetValue(input.Label, out contextual) ||
            FieldHelp.TryGetValue(input.Property, out contextual))
            return contextual;

        if (input.Label.Contains("search", StringComparison.OrdinalIgnoreCase))
            return new("Filters the entries in this view as you type.", "Enter part of a name, ID, or supported keyword. Clear the box to show all entries.",
                "For example, enter Hunter in the class catalogue.");
        if (input.Label.EndsWith(" filter", StringComparison.OrdinalIgnoreCase))
            return new($"Limits the list by {input.Label[..^7].ToLowerInvariant()}.", "Choose an option to narrow the results or select All to clear this filter.");

        var label = input.Label.ToLower(CultureInfo.CurrentCulture);
        return element switch
        {
            DungeonCanvas => new("Shows the current dungeon, its tiles, objects and encounters.",
                "Choose a layer and a tool before clicking or dragging on the map.",
                "For example, choose a floor tile and paint on the Floor layer."),
            GraphSurface => new("Shows dialogue, quest or story connections.", "Select a card to inspect it. Use its connectors to link steps."),
            EnemyCurveChart => new("Shows how the previewed stat changes across levels.", "Click a level on the chart to inspect its calculated result."),
            PasswordBox => new("Accepts the connection key for this form.", "Paste the key supplied by the Staff Portal."),
            ToggleButton => new($"Controls whether {label} is active.", "Check to enable, or clear to disable. Save the record to keep a content change."),
            MenuItem { HasItems: true } => new($"Contains the available {label} commands.", "Open the submenu and choose a command."),
            MenuItem or ButtonBase and not DataGridColumnHeader => new($"Runs {label} for the current view or selection.", "Select the relevant record or row first if the command applies to one."),
            ComboBox => new($"Chooses {label} from the values available in this view.", "Open the list and select a value. Save the record if this is a content field."),
            Slider slider => new($"Adjusts {label} within the available range.", $"Drag the slider or use the arrow keys. Range {slider.Minimum:G} to {slider.Maximum:G}."),
            DataGridColumnHeader => new($"Shows {label} for each row.", "Select the header to sort when the column supports sorting."),
            ListBox or DataGrid => new($"Lists {label} available in this view.", "Select a row to view it or use the available actions."),
            DataGridCell { Column: DataGridComboBoxColumn } => new($"Sets {label} for this row.", "Open the dropdown and choose a valid entry."),
            _ => EntryHelp(input, label)
        };
    }

    private static Help EntryHelp(Input input, string label)
    {
        if (input.ValueType == typeof(int) || input.ValueType == typeof(long) || input.ValueType == typeof(short))
            return new($"Sets {label} for this record or row.", "Enter a whole number within the allowed range.");
        if (input.ValueType == typeof(decimal) || input.ValueType == typeof(double))
            return new($"Sets {label} for this record or preview.", "Enter a numeric value. Fractional values are accepted if the field allows them.");
        if (input.Property.EndsWith("Id", StringComparison.Ordinal) || input.Property.EndsWith("Key", StringComparison.Ordinal))
            return new($"Identifies {label} in the game or draft.", "Use the exact ID or key from the corresponding catalogue.");
        return new($"Sets {label} for the current record or step.", "Enter the intended value, then save to keep the edit.");
    }
}

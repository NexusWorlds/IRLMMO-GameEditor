using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private IconCatalogue? iconCatalogue;
    private string? iconCatalogueDirectory;

    private FrameworkElement IconAssetField(string label, string property, Func<string> context, Func<string> suggestedCategory)
    {
        var panel = new StackPanel();
        var thumbnail = new Image { Height = 48, Width = 48, Stretch = System.Windows.Media.Stretch.Uniform };
        var title = new TextBlock
        {
            Text = "Choose icon…", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9, 0, 0, 0)
        };
        var badge = new Border
        {
            Child = thumbnail, Background = GraphSurface.ColorBrush("#142336"), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4)
        };
        var buttonContent = new StackPanel { Orientation = Orientation.Horizontal };
        buttonContent.Children.Add(badge);
        buttonContent.Children.Add(title);
        var key = new TextBox();
        key.SetBinding(TextBox.TextProperty, Edit(property));
        var choose = Button("Choose icon…", OpenPicker);
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        choose.Padding = new Thickness(10, 7, 12, 7);
        choose.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetName(choose, "Choose icon");
        choose.Content = buttonContent;
        choose.Loaded += (_,_)=>FieldMarkers.Attach(choose,property);
        panel.Children.Add(choose);

        var details = new Expander { Header = "Asset key", Content = key, Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(details);
        AutomationProperties.SetName(key, "Icon asset key");
        key.AddHandler(Binding.SourceUpdatedEvent, new EventHandler<DataTransferEventArgs>((_, _) => Refresh()));
        key.TextChanged += (_, _) => Refresh();
        panel.Loaded += (_, _) => Refresh();
        return Labeled(label, panel);

        void Refresh()
        {
            var catalogue = GetIconCatalogue();
            var icon = catalogue?.Find(key.Text);
            var fallback = icon is null && panel.DataContext is Item item ? catalogue?.ForItem(item) : null;
            thumbnail.Source = (icon ?? fallback)?.Thumbnail;
            title.Text = key.Text.Length == 0 ? "Choose icon." : IconCatalogue.DisplayName(key.Text);
            badge.Visibility = thumbnail.Source is null ? Visibility.Collapsed : Visibility.Visible;
            title.ToolTip = thumbnail.Source is null && key.Text.Length > 0
                ? "This asset key has no preview in the connected Android project."
                : key.Text;
        }

        void OpenPicker()
        {
            if (androidDirectory is null)
            {
                var folder = new OpenFolderDialog { Title = "Locate the IRLMMO.Android project for game icons" };
                if (folder.ShowDialog(EditorDialogOwner) != true)
                    return;
                if (!SetAndroidDirectory(folder.FolderName))
                {
                    MessageBox.Show(this, "Choose the IRLMMO.Android project folder that contains app\\src\\main\\res.",
                        "Game icons", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
            }

            var catalogue = GetIconCatalogue();
            if (catalogue is null)
            {
                Status.Text = "The Android drawable files could not be loaded.";
                return;
            }

            if(PickGraphic(context(),catalogue.Find(key.Text)?.Key??key.Text,suggestedCategory()) is {} row && ImportIcon(row) is {} picked)
            {
                key.SetCurrentValue(TextBox.TextProperty, GetIconCatalogue()!.KeyForDrawable(picked, key.Text));
                key.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                Refresh();
            }
        }
    }

    private DataGridTemplateColumn IconColumn(string keyProperty)
    {
        var image = new FrameworkElementFactory(typeof(Image));
        image.SetValue(FrameworkElement.WidthProperty, 24d);
        image.SetValue(FrameworkElement.HeightProperty, 24d);
        image.SetValue(Image.StretchProperty, System.Windows.Media.Stretch.Uniform);
        image.SetBinding(FrameworkElement.ToolTipProperty, new Binding(keyProperty));
        image.SetBinding(Image.SourceProperty, new Binding(keyProperty) { Converter = new IconPreviewConverter(this) });
        return new DataGridTemplateColumn
        {
            Header = "Icon", Width = 42, IsReadOnly = true, CanUserSort = false,
            CellTemplate = new DataTemplate { VisualTree = image }
        };
    }

    private sealed class IconPreviewConverter(MainWindow owner) : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is string key ? owner.GetIconCatalogue()?.Find(key)?.Thumbnail : null;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Binding.DoNothing;
    }

    private IconCatalogue? GetIconCatalogue()
    {
        if (androidDirectory is null)
            return null;
        if (iconCatalogueDirectory == androidDirectory)
            return iconCatalogue;

        try
        {
            iconCatalogue = new IconCatalogue(androidDirectory);
            iconCatalogueDirectory = androidDirectory;
            return iconCatalogue;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

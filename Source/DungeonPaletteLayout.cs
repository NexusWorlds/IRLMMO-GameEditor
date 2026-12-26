using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Automation;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private readonly CheckBox sourceLayout = new() { Content = "Source layout", VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Keep the positions and gaps from the source atlas. Turn off to pack matching groups closer together." };
        private int[][]? selectedStamp;

        private void RefreshFrameLayout()
        {
            var source = sourceLayout.IsChecked == true;
            frames.ItemsPanel = FramePanel(!source);
            ScrollViewer.SetHorizontalScrollBarVisibility(frames, source ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
        }

        private ItemsPanelTemplate FramePanel(bool grouped, int fullRows = 0, Size? fittedSize = null)
        {
            var factory = new FrameworkElementFactory(typeof(DungeonAtlasPanel));
            factory.SetValue(DungeonAtlasPanel.GroupedProperty, grouped);
            factory.SetValue(DungeonAtlasPanel.ColumnsProperty, Art?.Columns ?? 1);
            factory.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            factory.SetValue(DungeonAtlasPanel.FullRowsProperty, fullRows);
            if (fittedSize is { } size)
            {
                factory.SetValue(DungeonAtlasPanel.ThumbnailProperty, size.Width);
                factory.SetValue(DungeonAtlasPanel.ThumbnailHeightProperty, size.Height);
                factory.SetValue(DungeonAtlasPanel.TilePaddingProperty, 0d);
            }
            else
                factory.SetBinding(DungeonAtlasPanel.ThumbnailProperty, new Binding(nameof(ComboBox.SelectedItem)) { Source = thumbnailSize });
            return new ItemsPanelTemplate(factory);
        }

        private ListBoxItem FrameItem(DungeonAsset asset, int index, Size? fittedSize = null)
        {
            var tile = new Image { Source = images.Tile(asset, index), Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(tile, BitmapScalingMode.NearestNeighbor);
            var item = new ListBoxItem
            {
                Tag = index, Padding = new Thickness(3),
                ToolTip = $"Frame {index} · column {index % asset.Columns + 1}, row {index / asset.Columns + 1}"
            };
            if (fittedSize is { } size)
            {
                tile.Width = size.Width;
                tile.Height = size.Height;
                item.Padding = item.BorderThickness = new Thickness(0);
                var outline = new Border { BorderThickness = new Thickness(1.5), IsHitTestVisible = false };
                var style = new Style(typeof(Border));
                var selected = new DataTrigger
                {
                    Binding = new Binding(nameof(ListBoxItem.IsSelected)) { Source = item },
                    Value = true
                };
                selected.Setters.Add(new Setter(Border.BorderBrushProperty, Brush("#77DFFF")));
                style.Triggers.Add(selected);
                outline.Style = style;
                item.Content = new Grid { Children = { tile, outline } };
            }
            else
            {
                tile.SetBinding(FrameworkElement.WidthProperty, new Binding(nameof(ComboBox.SelectedItem)) { Source = thumbnailSize });
                tile.SetBinding(FrameworkElement.HeightProperty, new Binding(nameof(ComboBox.SelectedItem)) { Source = thumbnailSize });
                item.Content = tile;
            }
            return item;
        }

        private void ExpandTilePicker()
        {
            if (Art is not { Columns: > 0, Rows: > 0 } asset)
                return;
            var visibleFrames = artLibrary.Sheet(asset.Id)?.Frames ?? Enumerable.Range(0, asset.Count).ToArray();
            var screen = SystemParameters.WorkArea;
            var window = new Window
            {
                Owner = owner, Title = $"{asset.Name} · tile picker", SizeToContent = SizeToContent.WidthAndHeight,
                MaxWidth = Math.Max(300, screen.Width - 24), MaxHeight = Math.Max(160, screen.Height - 24),
                MinWidth = 300, MinHeight = 160, WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var fittedSize = FitAtlasTile(asset, new Size(window.MaxWidth - 36, window.MaxHeight - 108));
            var picker = new ListBox
            {
                SelectionMode = SelectionMode.Extended, ItemsPanel = FramePanel(false, asset.Rows, fittedSize), Background = WebsiteTheme.Card,
                ItemsSource = visibleFrames.Order().Select(index => FrameItem(asset, index, fittedSize)).ToArray()
            };
            AutomationProperties.SetName(picker, "Full tileset");
            ScrollViewer.SetCanContentScroll(picker, false);
            ScrollViewer.SetHorizontalScrollBarVisibility(picker, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(picker, ScrollBarVisibility.Auto);

            var panel = new DockPanel { Margin = new Thickness(8) };
            var hint = owner.Hint("Drag across the atlas to select a rectangle of tiles.");
            DockPanel.SetDock(hint, Dock.Top);
            panel.Children.Add(hint);

            var use = owner.Button("Use selection", () => window.DialogResult = true);
            use.IsDefault = true;
            var count = owner.Hint("");
            count.Margin = new Thickness(6, 7, 0, 0);
            var tools = Buttons(use, new Button { Content = "Cancel", IsCancel = true });
            tools.Children.Add(count);
            DockPanel.SetDock(tools, Dock.Bottom);
            panel.Children.Add(tools);
            panel.Children.Add(picker);
            window.Content = panel;
            picker.SelectionChanged += (_, _) =>
            {
                use.IsEnabled = picker.SelectedItems.Count > 0;
                count.Text = $"{picker.SelectedItems.Count} tiles selected";
            };
            picker.SelectedItem = picker.Items.OfType<ListBoxItem>().FirstOrDefault(item => Equals(item.Tag, frame));
            use.IsEnabled = picker.SelectedItems.Count > 0;
            window.Loaded += (_, _) =>
            {
                picker.UpdateLayout();
                if (FindAtlas(picker) is { } atlas)
                    EnableDragSelection(picker, atlas);
            };

            if (window.ShowDialog() != true)
                return;
            var indices = picker.SelectedItems.OfType<ListBoxItem>().Select(item => (int)item.Tag).ToArray();
            if (indices.Length == 1)
            {
                frames.SelectedItem = frames.Items.OfType<ListBoxItem>().FirstOrDefault(item => Equals(item.Tag, indices[0]));
                frame = indices[0];
                Mode(Tool.Paint);
            }
            else if (indices.Length > 1)
            {
                selectedStamp = AtlasStamp(indices, asset.Columns);
                Mode(Tool.Pattern);
            }
        }

        private static Size FitAtlasTile(DungeonAsset asset, Size available)
        {
            var width = (double)asset.TileWidth;
            var height = (double)asset.TileHeight;
            var maxScale = Math.Min(available.Width / (asset.Columns * width), available.Height / (asset.Rows * height));
            var scale = Math.Max(12 / Math.Max(width, height), Math.Min(1, maxScale));
            return new Size(Math.Max(1, Math.Floor(width * scale)), Math.Max(1, Math.Floor(height * scale)));
        }

        private static DungeonAtlasPanel? FindAtlas(DependencyObject visual)
        {
            if (visual is DungeonAtlasPanel atlas)
                return atlas;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
                if (FindAtlas(VisualTreeHelper.GetChild(visual, i)) is { } child)
                    return child;
            return null;
        }

        private static void EnableDragSelection(ListBox picker, DungeonAtlasPanel atlas)
        {
            Point? start = null;
            atlas.PreviewMouseLeftButtonDown += (_, args) =>
            {
                picker.Focus();
                start = args.GetPosition(atlas);
                if (!atlas.CaptureMouse())
                    start = null;
                else
                    SelectAtlasArea(picker, atlas, start.Value, start.Value);
                args.Handled = true;
            };
            atlas.PreviewMouseMove += (_, args) =>
            {
                if (start is { } origin && args.LeftButton == MouseButtonState.Pressed)
                {
                    SelectAtlasArea(picker, atlas, origin, args.GetPosition(atlas));
                    args.Handled = true;
                }
            };
            atlas.PreviewMouseLeftButtonUp += (_, args) =>
            {
                if (start is not { } origin)
                    return;
                SelectAtlasArea(picker, atlas, origin, args.GetPosition(atlas));
                start = null;
                atlas.ReleaseMouseCapture();
                args.Handled = true;
            };
            atlas.LostMouseCapture += (_, _) => start = null;
        }

        private static void SelectAtlasArea(ListBox picker, DungeonAtlasPanel atlas, Point start, Point end)
        {
            var chosen = atlas.TilesWithin(start, end).ToHashSet();
            foreach (var item in picker.SelectedItems.OfType<ListBoxItem>().ToArray())
                if (!chosen.Contains(item))
                    picker.SelectedItems.Remove(item);
            foreach (var item in chosen)
                if (!item.IsSelected)
                    picker.SelectedItems.Add(item);
        }

        private static int[][] AtlasStamp(int[] indices, int columns)
        {
            var chosen = indices.ToHashSet();
            var left = indices.Min(index => index % columns);
            var right = indices.Max(index => index % columns);
            var top = indices.Min(index => index / columns);
            var bottom = indices.Max(index => index / columns);
            return Enumerable.Range(top, bottom - top + 1)
                .Select(row => Enumerable.Range(left, right - left + 1)
                    .Select(column => row * columns + column)
                    .Select(index => chosen.Contains(index) ? index : -1).ToArray())
                .ToArray();
        }
    }
}

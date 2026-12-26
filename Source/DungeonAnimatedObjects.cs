using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private static readonly EffectCategory[] EffectCategories =
        [
            new("Fire", "Flame"), new("Water", "Water"),
            new("Waterfalls", "Waterfall"), new("Fountains", "WaterAnimation")
        ];

        private readonly ComboBox effectTypes = new() { ItemsSource = EffectCategories, DisplayMemberPath = nameof(EffectCategory.Name), SelectedIndex = 0 };
        private readonly ComboBox effectSheets = new() { DisplayMemberPath = nameof(PaletteSheet.Label) };
        private readonly ComboBox effectObjects = new() { DisplayMemberPath = nameof(EffectPreset.Name) };
        private readonly Slider effectOffset = CreateOffsetSlider(0m);
        private readonly Image effectPreview = new() { Height = 154, Stretch = Stretch.Uniform };
        private Button? placeEffect;
        private bool updatingEffects;

        private FrameworkElement BuildAnimatedObjects()
        {
            var panel = new StackPanel();
            panel.Children.Add(owner.Labeled("Animation type", effectTypes));
            panel.Children.Add(owner.Labeled("Effect artwork", effectSheets));
            panel.Children.Add(owner.Labeled("Animated object", effectObjects));
            panel.Children.Add(LabeledOffsetSlider(effectOffset));
            placeEffect = EditButton("Place animated object", () =>
            {
                if (effectObjects.SelectedItem is EffectPreset)
                    Mode(Tool.PlaceAnimated);
            });
            panel.Children.Add(Buttons(placeEffect));
            RenderOptions.SetBitmapScalingMode(effectPreview, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetName(effectPreview, "Animated object preview");
            panel.Children.Add(new Border { Background = WebsiteTheme.Card, Padding = new Thickness(8), Child = effectPreview });
            effectTypes.SelectionChanged += (_, _) => LoadEffectSheets();
            effectSheets.SelectionChanged += (_, _) => { if (!updatingEffects) LoadEffectObjects(); };
            effectObjects.SelectionChanged += (_, _) =>
            {
                effectOffset.Value = (double)((effectObjects.SelectedItem as EffectPreset)?.VerticalOffsetTiles ?? 0m);
                if (tool == Tool.PlaceAnimated)
                    Mode(effectObjects.SelectedItem is EffectPreset ? Tool.PlaceAnimated : Tool.Select);
                UpdateEffectPreview();
            };
            return panel;
        }

        private void LoadEffectSheets()
        {
            var category = (effectTypes.SelectedItem as EffectCategory)?.Series;
            var prior = (effectSheets.SelectedItem as PaletteSheet)?.Asset.Id;
            var sheets = availableArt.Where(sheet => artLibrary.Sheet(sheet.Asset.Id)?.BaseSeries == category).ToArray();
            updatingEffects = true;
            effectSheets.ItemsSource = sheets;
            effectSheets.SelectedItem = sheets.FirstOrDefault(sheet => sheet.Asset.Id == prior) ?? sheets.FirstOrDefault();
            updatingEffects = false;
            LoadEffectObjects();
        }

        private void LoadEffectObjects()
        {
            var presets = new List<EffectPreset>();
            if (effectSheets.SelectedItem is PaletteSheet selected && artLibrary.Sheet(selected.Asset.Id) is { } sheet)
            {
                if (sheet.BaseSeries == "Flame")
                    presets.Add(new("Looping flame", selected.Asset, PatternPieces([[0]], sheet.AnimationFor), .5m));
                if (sheet.BaseSeries == "Water")
                    presets.Add(new("Open water ripple", selected.Asset, PatternPieces([[18]], sheet.AnimationFor)));
                foreach (var family in artLibrary.Families(selected.Asset))
                    if (family.Pattern is { } pattern)
                        presets.Add(new(family.Name, selected.Asset, PatternPieces(pattern, sheet.AnimationFor)));
            }
            effectObjects.ItemsSource = presets;
            effectObjects.SelectedIndex = presets.Count > 0 ? 0 : -1;
            if (placeEffect is not null)
                placeEffect.Visibility = presets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateEffectPreview();
        }

        private FrameworkElement PlacementOffset(DungeonObject obj)
        {
            var slider = CreateOffsetSlider(obj.VerticalOffsetTiles);
            var dragging = false;
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = true), handledEventsToo: true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
            {
                dragging = false;
                CommitHistory();
            }), handledEventsToo: true);
            slider.ValueChanged += (_, _) =>
            {
                var offset = ReadOffset(slider);
                if (offset == obj.VerticalOffsetTiles)
                    return;
                obj.VerticalOffsetTiles = offset;
                Changed(deferHistory: dragging);
            };
            return LabeledOffsetSlider(slider);
        }

        private static Slider CreateOffsetSlider(decimal offset) => new()
        {
            Minimum = -1, Maximum = 1, Value = (double)offset, SmallChange = .01, LargeChange = .1,
            TickFrequency = .01, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true
        };

        private static decimal ReadOffset(Slider slider) => decimal.Round((decimal)slider.Value, 2);

        private FrameworkElement LabeledOffsetSlider(Slider slider)
        {
            var position = owner.Hint("");
            position.TextAlignment = TextAlignment.Right;
            var panel = owner.Labeled("Vertical offset", slider);
            panel.Children.Add(position);
            slider.ValueChanged += (_, _) => UpdatePosition();
            UpdatePosition();
            return panel;

            void UpdatePosition()
            {
                var offset = ReadOffset(slider);
                position.Text = offset == 0m ? "On selected tile" : $"{Math.Abs(offset):0.00} tile {(offset > 0m ? "down" : "up")}";
            }
        }

        private void UpdateEffectPreview()
        {
            if (effectObjects.SelectedItem is not EffectPreset { Pieces.Length: > 0 } preset)
            {
                effectPreview.Source = null;
                return;
            }
            var elapsed = animationClock.ElapsedMilliseconds;
            var image = new DrawingGroup();
            using (var context = image.Open())
            {
                context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0,
                    preset.Pieces.Max(piece => piece.Offset.X) + 1, preset.Pieces.Max(piece => piece.Offset.Y) + 1));
                foreach (var piece in preset.Pieces)
                    if (images.Tile(preset.Art, piece.Animation?.At(elapsed, piece.Index) ?? piece.Index) is { } frame)
                        context.DrawImage(frame, new Rect(piece.Offset.X, piece.Offset.Y, 1, 1));
            }
            image.Freeze();
            effectPreview.Source = new DrawingImage(image);
        }

        private sealed record EffectCategory(string Name, string Series);
        private sealed record EffectPreset(string Name, DungeonAsset Art, DungeonSpriteTile[] Pieces, decimal VerticalOffsetTiles = 0m);
    }
}

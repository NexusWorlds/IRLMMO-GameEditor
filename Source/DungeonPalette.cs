using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private static readonly string ArtFolderSetting = Path.Combine(AppContext.BaseDirectory, "dungeon-art-folder.txt");
        private readonly DungeonArtLibrary artLibrary = new(AppContext.BaseDirectory);
        private readonly ComboBox packs = new();
        private readonly ComboBox categories = new();
        private readonly ComboBox matchingSets = new() { DisplayMemberPath = nameof(DungeonTileFamily.Name) };
        private readonly CheckBox animateEffects = new() { Content = "Animate", IsChecked = true, Visibility = Visibility.Collapsed };
        private readonly DispatcherTimer animationTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly Stopwatch animationClock = new();
        private PaletteSheet[] availableArt = [];
        private int paletteResolution = 64;
        private DungeonTileFamily[] sheetFamilies = [];
        private Button? patternButton;
        private Button? smartWallButton;
        private Button? perimeterButton;
        private Button? placePatternButton;
        private DungeonCell? lastWallCell;
        private int[][]? ActivePattern => selectedStamp ?? (Art is { } art && Family is { HasWallProfile: true } family
            ? DungeonSmartWalls.Sample(art, family) : Family?.Pattern);
        private DungeonTileFamily? Family => matchingSets.SelectedItem as DungeonTileFamily;
        private DungeonArtSheet? EffectSheet => Art is { } art ? artLibrary.Sheet(art.Id) : null;
        private int AnimatedFrame(int index) => animateEffects.IsChecked == true
            ? EffectSheet?.AnimationFor(index)?.At(animationClock.ElapsedMilliseconds, index) ?? index : index;

        private void ConfigurePalette()
        {
            packs.SelectionChanged += (_, _) => { if (!refreshing) LoadSheets(null); };
            assets.SelectionChanged += (_, _) => { if (!refreshing) LoadCategories(); };
            categories.SelectionChanged += (_, _) => { if (!refreshing) LoadFamilies(); };
            matchingSets.SelectionChanged += (_, _) => { if (!refreshing) DrawFrames(); };
            animateEffects.Click += (_, _) => UpdateTilePreview();
            frames.SelectionChanged += (_, _) =>
            {
                if (frames.SelectedItem is not ListBoxItem { Tag: int index })
                    return;
                frame = index;
                if (!refreshing && canvas.Playtest is null)
                {
                    PickGroundFrames();
                    Mode(Tool.Paint);
                }
            };
            animationTimer.Tick += (_, _) =>
            {
                if(maps.IsDropDownOpen)return;
                var previewActive = canvas.InteractivePreview?.IsAnimating(canvas.AnimationMilliseconds) == true;
                canvas.AnimationMilliseconds = animationClock.ElapsedMilliseconds;
                var pending = canvas.Playtest?.PendingFight;
                var playtestAnimating = canvas.Playtest?.AdvanceTime(canvas.AnimationMilliseconds) == true;
                if (canvas.Playtest?.PendingFight != pending)
                    UpdateTest();
                if (previewActive || playtestAnimating || map?.Tiles.Any(tile => tile.Animation is not null) == true ||
                    map?.Objects.Any(obj => obj.IsAnimated) == true)
                    canvas.InvalidateVisual();
                if (animateEffects.IsVisible && animateEffects.IsChecked == true)
                    UpdateTilePreview();
                if (effectPreview.IsVisible)
                    UpdateEffectPreview();
            };
            View.Loaded += (_, _) => { animationClock.Start(); animationTimer.Start(); };
            View.Unloaded += (_, _) => { animationTimer.Stop(); animationClock.Stop(); };
            RefreshAssets();
        }

        private void RefreshAssets(DungeonAsset? select = null)
        {
            var roots = new List<string> { Path.Combine(AppContext.BaseDirectory, "art") };
            if (File.Exists(ArtFolderSetting))
            {
                var configured = File.ReadAllText(ArtFolderSetting).Trim();
                if (Directory.Exists(configured))
                    roots.Add(configured);
            }
            roots.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "art")));
            roots.Add(@"D:\_Projects\IRLMMO\IRLMMO.GameEditor\art");

            var discovered = new List<PaletteSheet>();
            foreach (var sheet in artLibrary.Sheets.OrderBy(sheet => sheet.Pack, StringComparer.Ordinal)
                         .ThenBy(sheet => sheet.BaseSeries, StringComparer.Ordinal).ThenBy(sheet => sheet.Width)
                         .ThenBy(sheet => sheet.Series, StringComparer.Ordinal))
            {
                var asset = sheet.Asset;
                if (DungeonArtLibrary.Locate(sheet, roots) is { } path)
                    images.RegisterLibrarySheet(asset, path);
                if (File.Exists(images.PathFor(asset)))
                    discovered.Add(new(asset, sheet.Pack, sheet.Label));
            }

            var known = discovered.Select(sheet => sheet.Asset.Id).ToHashSet(StringComparer.Ordinal);
            var companions = Project.Assets.Where(asset => artLibrary.Sheet(asset.Id) != null)
                .SelectMany(TerrainSets).Where(set => set.Extra != null).Select(set => set.Extra!.Id).ToHashSet();
            discovered.AddRange(Project.Assets.Where(asset => !known.Contains(asset.Id) &&
                !companions.Contains(asset.Id)).OrderBy(asset => asset.Name)
                .Select(asset => new PaletteSheet(asset, "Custom", asset.Name)));
            availableArt = discovered.ToArray();

            var preferred = availableArt.FirstOrDefault(sheet => sheet.Asset.Id == select?.Id)
                ?? availableArt.FirstOrDefault(sheet => sheet.Asset.Name == "Dungeon@64x64") ?? availableArt.FirstOrDefault();
            refreshing = true;
            packs.ItemsSource = availableArt.Where(sheet => artLibrary.Sheet(sheet.Asset.Id) is not { IsBaseArtwork: false })
                .Select(sheet => sheet.Pack).Distinct(StringComparer.Ordinal).ToArray();
            packs.SelectedItem = preferred?.Pack;
            refreshing = false;
            LoadSheets(preferred?.Asset.Id);
            LoadEffectSheets();
        }

        private void LocateArt()
        {
            var picker = new OpenFolderDialog { Title = "Choose the folder containing the four art packs" };
            if (picker.ShowDialog(owner) != true)
                return;
            owner.RunFileAction(() =>
            {
                var count = artLibrary.Sheets.Count(sheet => DungeonArtLibrary.Locate(sheet, [picker.FolderName]) is not null);
                if (count == 0)
                    throw new InvalidDataException("Choose the art folder containing the Dungeon, Grassland, Interior, and Town pack folders.");
                ContentFiles.WriteAtomic(ArtFolderSetting, temporary => File.WriteAllText(temporary, picker.FolderName));
                RefreshAssets();
                status.Text = $"Found {count} artwork sheets in the selected folder.";
            });
        }

        private void ChangePaletteResolution(int pixels)
        {
            if (pixels == paletteResolution)
                return;
            paletteResolution = pixels;
            LoadSheets((assets.SelectedItem as PaletteSheet)?.Asset.Id);
        }

        private void LoadSheets(string? id)
        {
            var requested = id is not null ? artLibrary.Sheet(id) : null;
            var entries = availableArt.Where(sheet => Equals(sheet.Pack, packs.SelectedItem) &&
                artLibrary.Sheet(sheet.Asset.Id) is not { IsBaseArtwork: false }).ToArray();
            if (!Equals(packs.SelectedItem, "Custom"))
            {
                entries = entries.GroupBy(sheet => artLibrary.Sheet(sheet.Asset.Id)!.ColorNumber)
                    .OrderBy(group => group.Key)
                    .Select(group => group.OrderBy(sheet => Math.Abs(sheet.Asset.TileWidth - paletteResolution)).First()
                        with { Label = $"Color {group.Key}" }).ToArray();
            }
            refreshing = true;
            assets.ItemsSource = entries;
            assets.SelectedItem = entries.FirstOrDefault(sheet => sheet.Asset.Id == id ||
                (requested is not null && artLibrary.Sheet(sheet.Asset.Id)?.ColorNumber == requested.ColorNumber))
                ?? entries.FirstOrDefault();
            refreshing = false;
            LoadCategories();
        }

        private void LoadCategories()
        {
            var baseArt = assets.SelectedItem as PaletteSheet;
            var baseSheet = baseArt is null ? null : artLibrary.Sheet(baseArt.Asset.Id);
            sheetFamilies = baseArt is null ? [] : artLibrary.Families(baseArt.Asset).ToArray();
            if (baseSheet is { IsBaseArtwork: true })
                sheetFamilies = [.. sheetFamilies, .. AssociatedFamilies(baseSheet)];
            refreshing = true;
            categories.ItemsSource = sheetFamilies.Select(family => family.Category).Distinct(StringComparer.Ordinal).ToArray();
            categories.SelectedIndex = sheetFamilies.Length > 0 ? 0 : -1;
            refreshing = false;
            LoadFamilies();
            RefreshBuildChoices(baseArt);
        }

        private IEnumerable<DungeonTileFamily> AssociatedFamilies(DungeonArtSheet baseSheet)
        {
            var companions = availableArt.Where(sheet => sheet.Pack == baseSheet.Pack)
                .Select(sheet => artLibrary.Sheet(sheet.Asset.Id))
                .OfType<DungeonArtSheet>()
                .Where(sheet => !sheet.IsBaseArtwork && sheet.Width == baseSheet.Width && sheet.Height == baseSheet.Height)
                .GroupBy(sheet => sheet.BaseSeries);
            foreach (var series in companions)
            {
                var sheet = series.OrderBy(item => item.ColorNumber == baseSheet.ColorNumber ? 0 : item.ColorNumber == 1 ? 1 : 2)
                    .First();
                foreach (var family in artLibrary.Families(sheet.Asset))
                {
                    if (sheet.BaseSeries == "Shadows")
                        yield return family with { Category = "Shadows", PreferredLayer = DungeonLayer.Shadows, PaletteArtwork = sheet.Asset };
                    else
                    {
                        var label = sheet.BaseSeries == "WaterAnimation" ? "Fountain" : sheet.BaseSeries;
                        yield return family with
                        {
                            Name = family.Name is "Animation frames" or "Additional pieces" ? $"{label} {family.Name.ToLowerInvariant()}" : family.Name,
                            PaletteArtwork = sheet.Asset
                        };
                    }
                }
            }
        }

        private void LoadFamilies()
        {
            var choices = sheetFamilies.Where(family => Equals(family.Category, categories.SelectedItem)).ToArray();
            refreshing = true;
            matchingSets.ItemsSource = choices;
            matchingSets.SelectedIndex = choices.Length > 0 ? 0 : -1;
            refreshing = false;
            DrawFrames();
        }

        private void DrawFrames()
        {
            if (tool is Tool.Pattern or Tool.SmartWall or Tool.Perimeter or Tool.PlacePattern or Tool.Terrain or Tool.Flood or Tool.Room or Tool.Corridor or Tool.Decorate or Tool.Replace)
                Mode(Tool.Paint);
            if (Family?.PreferredLayer is { } preferred)
                layer.SelectedValue = preferred;
            else if (Layer == DungeonLayer.Shadows)
                layer.SelectedValue = DungeonLayer.Floor;
            refreshing = true;
            frames.Items.Clear();
            RefreshTerrainTools();
            RefreshFrameLayout();
            frame = 0;
            if (Art is { } asset && Family is { } family)
            {
                foreach (var index in family.Frames)
                    frames.Items.Add(FrameItem(asset, index));
                var first = terrain is { Border:null, Fills.Length:>0 } ground
                    ? Array.IndexOf(family.Frames, Mix(ground).Frames[0]) : 0;
                frames.SelectedIndex = Math.Max(first,0);
            }
            refreshing = false;
            animateEffects.Visibility = EffectSheet?.AnimationFor(frame) is null ? Visibility.Collapsed : Visibility.Visible;
            if (patternButton is not null)
                patternButton.Visibility = Family?.Pattern is not null ? Visibility.Visible : Visibility.Collapsed;
            if (smartWallButton is not null)
                smartWallButton.Visibility = Family?.SmartWall == true ? Visibility.Visible : Visibility.Collapsed;
            if (perimeterButton is not null)
            {
                perimeterButton.Visibility = Family?.SmartPerimeter == true ? Visibility.Visible : Visibility.Collapsed;
                perimeterButton.Content = Family?.RepeatAxis is DungeonRepeatAxis.Horizontal or DungeonRepeatAxis.Vertical
                    ? "Stretch span" : "Smart perimeter";
            }
            if (placePatternButton is not null)
                placePatternButton.Visibility = Family?.Placeable == true ? Visibility.Visible : Visibility.Collapsed;
            UpdateTilePreview();
        }

        private void UseSmartWall()
        {
            if (Art is null || Family?.SmartWall != true)
                return;
            layer.SelectedValue = DungeonLayer.Walls;
            Mode(Tool.SmartWall);
        }

        private void UsePattern()
        {
            if (Art is null || Family?.Pattern is null)
                return;
            if (Family.Passage is { Length: > 0 })
                layer.SelectedValue = DungeonLayer.Walls;
            else if (Family.PreferredLayer is { } preferred)
                layer.SelectedValue = preferred;
            selectedStamp = null;
            Mode(Tool.Pattern);
        }

        private void ShowPattern(DungeonAsset asset, int[][] pattern)
            => tilePreview.Source = PatternArtwork(asset,pattern);

        private DrawingImage PatternArtwork(DungeonAsset asset, int[][] pattern, bool animate = true)
        {
            var drawing = new DrawingGroup();
            using (var context = drawing.Open())
            {
                context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, pattern.Max(row => row.Length), pattern.Length));
                for (var y = 0; y < pattern.Length; y++)
                for (var x = 0; x < pattern[y].Length; x++)
                {
                    var index = pattern[y][x];
                    if (index >= 0 && images.Tile(asset, animate ? AnimatedFrame(index) : index) is { } image)
                        context.DrawImage(image, new Rect(x, y, 1, 1));
                }
            }
            drawing.Freeze();
            return new DrawingImage(drawing);
        }

        private void RememberArtwork(DungeonAsset? art)
        {
            if (art is not null && Project.Assets.All(asset => asset.Id != art.Id))
                Project.Assets.Add(art);
        }

        private DungeonAnimation? SelectedAnimation(int index) => animateEffects.IsChecked == true ? EffectSheet?.AnimationFor(index) : null;

        private void PaintArt(DungeonCell point, DungeonAsset? art, int index, DungeonAnimation? animation, bool? collision = null)
        {
            if (Layer == DungeonLayer.FloorOverlay && map?.GetTile(point, DungeonLayer.Floor) is null)
            {
                status.Text = "Paint a floor tile before adding an overlay.";
                return;
            }
            var family = Family;
            var impassable = Layer == DungeonLayer.Floor && family is { ImpassableTerrain: true } && family.Frames.Contains(index);
            var surface = Layer == DungeonLayer.FloorOverlay && family is { WalkableSurface: true } && family.Frames.Contains(index);
            var aboveWalls = Layer == DungeonLayer.Shadows && Equals(packs.SelectedItem,"Interior");
            var previous = map?.GetTile(point, Layer);
            if (previous is not null && previous.AssetId == art?.Id && previous.Index == index && previous.WallFamily is null && !previous.GeneratedShadow &&
                previous.ImpassableTerrain == impassable && previous.WalkableSurface == surface && previous.ShadowOverWalls == aboveWalls &&
                (previous.Animation is null) == (animation is null) && (collision is null || previous.CollisionOverride == collision))
                return;
            var cosmeticOverlay = Layer == DungeonLayer.Props && (EffectSheet?.BaseSeries == "Shadows" || EffectSheet?.AnimationFor(index) is not null);
            ReplaceTile(point, Layer, new()
            {
                Cell = point, Layer = Layer, AssetId = art?.Id, Index = art is null ? 0 : index, Animation = animation,
                ImpassableTerrain = impassable, WalkableSurface = surface, ShadowOverWalls = aboveWalls,
                CollisionOverride = collision ?? (Layer==DungeonLayer.FloorOverlay && family?.BlocksMovement==true && family.Frames.Contains(index)
                    ? true : previous?.CollisionOverride ?? (cosmeticOverlay ? false : null))
            });
        }

        private void ReplaceTile(DungeonCell point, DungeonLayer tileLayer, DungeonTile? tile)
        {
            if (map is null)
                return;
            var previous = map.GetTile(point, tileLayer);
            if (tile is null && previous?.WallFaceOf is { } anchor &&
                map.GetTile(anchor, tileLayer) is { WallFaceOf: null } source &&
                source.AssetId == previous.AssetId && source.WallFamily == previous.WallFamily)
                map.Paint(anchor, tileLayer, null);
            map.Paint(point, tileLayer, tile);
            if (previous is not null)
                RepairWallNeighbors(previous, [previous.WallFaceOf ?? point]);
        }

        private void RepairWallNeighbors(DungeonTile tile, IEnumerable<DungeonCell> cells)
        {
            if (map is not null && WallStyle(tile) is { } family)
                DungeonSmartWalls.Refresh(map, tile.AssetId!, family, cells);
        }

        private void RestoreWallFaces(DungeonDefinition dungeon)
        {
            var walls = dungeon.Tiles.Where(tile => tile.WallFamily is not null)
                .DistinctBy(tile => (tile.AssetId, tile.WallFamily)).ToArray();
            foreach (var wall in walls)
                if (WallStyle(wall) is { HasWallProfile: true } family &&
                    DungeonWallFaces.Refresh(dungeon, wall.AssetId!, family))
                    MarkDraftChanged();
        }

        private DungeonTileFamily? WallStyle(DungeonTile tile) =>
            tile is { AssetId: { } id, WallFamily: { } name } && Project.Assets.FirstOrDefault(asset => asset.Id == id) is { } sheet
                ? artLibrary.Families(sheet).FirstOrDefault(family => family.Name == name && family.SmartWall) : null;

        private sealed record PaletteSheet(DungeonAsset Asset, string Pack, string Label);
    }
}

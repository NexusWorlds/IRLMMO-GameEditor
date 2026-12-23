using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void PickPlace(DungeonObjectKind kind)
        {
            if (map is null)
                return;
            IEnumerable<ContentRecord> records = kind switch
            {
                DungeonObjectKind.Enemy => owner.working.Enemies,
                DungeonObjectKind.Npc => owner.working.Npcs,
                _ => owner.working.Quests
            };
            var chosen = PickCard($"Choose {kind}", records, () => NewRecord(kind, records),
                kind == DungeonObjectKind.Enemy ? map : null);
            if (chosen?.Preset is { } preset)
                PlaceEnemyTemplate(preset.Template);
            else if (chosen is not null)
                Place(kind, chosen.Record);
        }

        private ContentRecord? PickContent(string title, IEnumerable<ContentRecord> records) => PickCard(title, records)?.Record;

        private ContentCard? PickCard(string title, IEnumerable<ContentRecord> records, Func<ContentRecord?>? create = null,
            DungeonDefinition? dungeon = null)
        {
            var graph=owner.Audit();
            var cards=records.Select(record=>new ContentCard(record,this)).ToList();
            if(dungeon!=null)foreach(var preset in dungeon.EnemyPresets)
                if(RecordFor(preset.Template) is {} linked)cards.Add(new ContentCard(linked,this,preset));
            var choices=new Dictionary<AuditRow,ContentCard>();
            foreach(var card in cards){
                var row=graph.Record(card.Record)??ContentAudit.Describe(card.Record);
                if(card.Preset!=null)row=new AuditRow("Preset",card.Id,card.Name,"Dungeon preset",card){
                    Art=()=>card.Preview,Detail=card.Record.Name,State=row.State};
                choices[row]=card;
            }
            ContentCard? made=null;
            var picked=owner.PickRows(title,choices.Keys,configure:(view,dialog,choose)=>{
                if(create!=null)view.Tool("+ Create new",()=>{
                    if(create() is {} record){made=new ContentCard(record,this);dialog.DialogResult=true;}
                });
                if(dungeon!=null){
                    var remove=view.Tool("Remove preset",()=>{
                        if(view.Current?.Value is ContentCard {Preset:{} preset} &&
                            MessageBox.Show(dialog,"Remove "+preset.Name+" from saved presets?","Remove preset",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
                            dungeon.EnemyPresets.Remove(preset);Changed();dialog.Close();
                        }
                    });
                    view.Changed=r=>remove.IsEnabled=r?.Value is ContentCard{Preset:not null};
                    view.Changed(view.Current);
                }
            });
            return made??(picked==null?null:choices[picked]);
        }

        private void CopyEnemy(DungeonObject enemy)
        {
            copiedEnemy = enemy.CopyEnemy("", default);
            RefreshToolAvailability();
            status.Text = $"Copied {enemy.Name}. Press Ctrl+V and click the map to place a copy.";
        }

        private void PasteEnemy()
        {
            if(map?.CombatTools!=true)return;
            if (copiedEnemy is { } enemy)
                PlaceEnemyTemplate(enemy);
            else
                status.Text = "Select an enemy and choose Copy enemy first.";
        }

        private void PlaceEnemyTemplate(DungeonObject template)
        {
            if (map is null || RecordFor(template) is not Enemy enemy)
                return;
            placement = DungeonObjectKind.Enemy;
            placementRecord = enemy;
            templateToPlace = template;
            Mode(Tool.Place);
        }

        private void SaveEnemyPreset(DungeonDefinition dungeon, DungeonObject enemy)
        {
            var name = new TextBox { Text = enemy.Name };
            var fields = new StackPanel();
            fields.Children.Add(owner.Labeled("Preset name", name));
            fields.Children.Add(owner.Hint("Use the Dungeon presets filter in this dungeon's enemy picker."));
            if (!Prompt("Save enemy preset", fields, () => !string.IsNullOrWhiteSpace(name.Text), "Save preset"))
                return;
            dungeon.EnemyPresets.Add(new DungeonEnemyPreset(Id(), name.Text.Trim(), enemy.CopyEnemy("", default)));
            Changed();
            status.Text = $"Saved {name.Text.Trim()} to this dungeon's enemy presets.";
        }

        private static DataTemplate ContentTemplate()
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.MarginProperty, new Thickness(3));
            var art = new FrameworkElementFactory(typeof(Image));
            art.SetValue(FrameworkElement.WidthProperty, 46d);
            art.SetValue(FrameworkElement.HeightProperty, 46d);
            art.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            art.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.NearestNeighbor);
            art.SetBinding(Image.SourceProperty, new Binding(nameof(ContentCard.Preview)));
            row.AppendChild(art);
            var text = new FrameworkElementFactory(typeof(StackPanel));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(ContentCard.Name)));
            text.AppendChild(name);
            var id = new FrameworkElementFactory(typeof(TextBlock));
            id.SetBinding(TextBlock.TextProperty, new Binding(nameof(ContentCard.Id)));
            text.AppendChild(id);
            row.AppendChild(text);
            return new DataTemplate { VisualTree = row };
        }

        private ContentRecord? NewRecord(DungeonObjectKind kind, IEnumerable<ContentRecord> records)
        {
            var input = new TextBox();
            var box = new StackPanel();
            box.Children.Add(owner.Labeled("Name", input));
            if (!Prompt($"New {kind}", box, () => !string.IsNullOrWhiteSpace(input.Text), "Create"))
                return null;
            var name = input.Text.Trim();
            var stem = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
            if (stem.Length == 0)
                stem = kind.ToString().ToLowerInvariant();
            var id = stem;
            for (var suffix = 2; records.Any(record => record.Id == id); suffix++)
                id = $"{stem}_{suffix}";

            ContentRecord created;
            switch (kind)
            {
                case DungeonObjectKind.Enemy:
                    var enemy = new Enemy { Name = name, Id = id, Stats = new() { Level = Math.Max(1, map?.MinimumRecommendedLevel ?? 1) }, IsWorldSpawnEligible = false };
                    owner.working.Enemies.Add(enemy);
                    created = enemy;
                    break;
                case DungeonObjectKind.Npc:
                    var npc = new Npc { Name = name, Id = id };
                    owner.working.Npcs.Add(npc);
                    created = npc;
                    break;
                default:
                    var quest = new Quest { Name = name, Id = id };
                    owner.working.Quests.Add(quest);
                    created = quest;
                    break;
            }
            MarkDraftChanged();
            return created;
        }

        private ContentRecord? RecordFor(DungeonObject obj) => obj.Kind switch
        {
            DungeonObjectKind.Enemy => owner.working.Enemies.FirstOrDefault(record => record.Id == obj.ContentId),
            DungeonObjectKind.Npc => owner.working.Npcs.FirstOrDefault(record => record.Id == obj.ContentId),
            DungeonObjectKind.Quest => owner.working.Quests.FirstOrDefault(record => record.Id == obj.ContentId),
            _ => null
        };

        private ImageSource? Portrait(ContentRecord record)
        {
            if (portraits.TryGetValue(record, out var cached))
                return cached;

            ImageSource? image = null;
            try
            {
                image = record switch
                {
                    Npc npc when owner.avatarDirectory is { } root => AvatarPreview.Load(root).Render(npc.Appearance),
                    Enemy enemy => EnemyPortrait(enemy),
                    Item item => owner.GetIconCatalogue()?.ForItem(item)?.Thumbnail,
                    _ => null
                };
            }
            catch (Exception error) when (IsFileError(error) || error is FormatException or NotSupportedException or InvalidOperationException)
            {
                // Use a symbol if the local asset is unavailable.
            }
            image ??= Symbol(record);
            portraits[record] = image;
            return image;
        }

        private BitmapSource? EnemyPortrait(Enemy enemy)
        {
            if (owner.androidDirectory is not { } directory || string.IsNullOrWhiteSpace(enemy.VisualAssetKey))
                return null;
            var root = Path.GetFullPath(Path.Combine(directory, "app", "src", "main", "assets"));
            if (lastAndroidDirectory != directory || creatures is null)
            {
                creatures = AuditVisual.ReadAll(root).Where(visual => visual.Renderer == "sprite_sheet" && visual.VisualAssetKey is not null)
                    .DistinctBy(visual => visual.VisualAssetKey).ToDictionary(visual => visual.VisualAssetKey, StringComparer.Ordinal);
                lastAndroidDirectory = directory;
            }
            if (!creatures.TryGetValue(enemy.VisualAssetKey, out var entry))
                return null;
            return entry.Portrait();
        }

        private static ImageSource Symbol(ContentRecord record)
        {
            var (background, glyph) = record switch
            {
                Enemy => ("#A23B3B", "E"), Npc => ("#246D63", "N"), Quest => ("#8B691B", "?"), _ => ("#425A79", "◆")
            };
            var drawing = new DrawingGroup();
            using (var context = drawing.Open())
            {
                context.DrawRoundedRectangle(Brush(background), null, new Rect(0, 0, 40, 40), 8, 8);
                var label = new FormattedText(glyph, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"), 23, Brushes.White, 1);
                context.DrawText(label, new Point((40 - label.Width) / 2, (40 - label.Height) / 2));
            }
            drawing.Freeze();
            return new DrawingImage(drawing);
        }

        private sealed class ContentCard(ContentRecord record, DungeonWorkspace workspace, DungeonEnemyPreset? preset = null)
        {
            public ContentRecord Record { get; } = record;
            public DungeonEnemyPreset? Preset { get; } = preset;
            public string Id => Preset is { } template
                ? $"Dungeon preset · Level {template.Template.Level} · {template.Template.Difficulty} · {Record.Id}" : Record.Id;
            public string Name => Preset?.Name ?? Record.Name;
            public ImageSource? Preview => workspace.Portrait(Record);
        }
    }
}

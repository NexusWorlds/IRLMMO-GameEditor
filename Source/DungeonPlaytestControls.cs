using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void ChoosePlaytestDestination()
        {
            if (map is not { } dungeon || canvas.Playtest is not { } test)
                return;
            var places = new List<PlaytestDestination>();
            if (dungeon.Entrance is { } entrance && test.CanWalk(entrance))
                places.Add(new("Entrance", entrance));
            places.AddRange(dungeon.Objects.Where(obj => obj.Kind == DungeonObjectKind.Checkpoint && test.CanWalk(obj.Cell))
                .Select(obj => new PlaytestDestination(obj.Name, obj.Cell)));
            foreach (var room in dungeon.Rooms)
                if (FindRoomStart(dungeon, room, test.CanWalk) is { } start)
                    places.Add(new(room.Name, start));
            if (places.Count == 0)
            {
                status.Text = "There are no unblocked playtest destinations.";
                return;
            }
            var picker = new ComboBox { ItemsSource = places, SelectedIndex = 0 };
            var fields = new StackPanel();
            var keys=new CheckBox{Content="Assume carried keys and completed quests",IsChecked=test.AssumeInventory};
            fields.Children.Add(keys);
            fields.Children.Add(owner.Labeled("Entrance, checkpoint or room", picker));
            fields.Children.Add(owner.Hint("Jumping keeps the current run state and makes a checkpoint you can restart from."));
            if (!Prompt("Jump in playtest", fields, () => picker.SelectedItem is PlaytestDestination place && test.CanWalk(place.Cell), "Jump") ||
                picker.SelectedItem is not PlaytestDestination chosen)
                return;
            test.AssumeInventory=keys.IsChecked==true;
            test.Jump(chosen.Cell, chosen.Name);
            canvas.CenterOn(chosen.Cell);
            UpdateTest();
            canvas.Focus();
        }

        private void RestartPlaytestCheckpoint()
        {
            if (canvas.Playtest is not { } test)
                return;
            test.RestartCheckpoint();
            canvas.CenterOn(test.Player);
            UpdateTest();
            canvas.Focus();
        }

        private void ShowPlaytestLog()
        {
            if (canvas.Playtest is not { } test)
                return;
            owner.ShowText("Playtest rule log", test.RuleLog.Count == 0 ? "No rules have fired yet." : string.Join(Environment.NewLine, test.RuleLog));
            canvas.Focus();
        }

        private static DungeonCell? FindRoomStart(DungeonDefinition dungeon, DungeonRoom room, Func<DungeonCell, bool> walkable) =>
            dungeon.IndexedTiles.Where(tile => tile.Layer == DungeonLayer.Floor && room.Area.Contains(tile.Cell) && walkable(tile.Cell))
                .OrderBy(tile => tile.Cell.DistanceTo(room.Area.Center)).Select(tile => (DungeonCell?)tile.Cell).FirstOrDefault();

        private sealed record PlaytestDestination(string Name, DungeonCell Cell)
        {
            public override string ToString() => $"{Name} · {Cell}";
        }
    }
}

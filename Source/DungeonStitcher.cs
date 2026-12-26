using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void OpenStitcher()
        {
            if (map is not {} first || canvas.Playtest!=null || strokeInProgress) return;
            var others=Project.Dungeons.Where(d=>d!=first).ToArray();
            if (others.Length==0) {status.Text="Create or open a second map in this draft first.";return;}
            if (BuildFloor is not {} floor) {status.Text="Choose a connector floor under Build first.";return;}
            CommitHistory();
            Mode(Tool.Select);
            var dialog=new Window {Title="Stitch maps",Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(1100,SystemParameters.WorkArea.Width-30),Height=Math.Min(820,SystemParameters.WorkArea.Height-30),
                Background = WebsiteTheme.Card};
            DungeonDefinition? created=null;
            dialog.Content=BuildStitcher(first,others,floor,d=>{created=d;dialog.DialogResult=true;});
            if (dialog.ShowDialog()!=true || created==null) return;
            MarkDraftChanged();
            RefreshMaps(created);
            status.Text=$"Created {created.Name}. Validate and playtest the new route.";
        }

        private DockPanel BuildStitcher(DungeonDefinition first,DungeonDefinition[] others,
            TerrainBrush floor,Action<DungeonDefinition> accept)
        {
            var layout=new DockPanel {Margin=new Thickness(12),Background = WebsiteTheme.Card};
            var header=new StackPanel();
            header.Children.Add(owner.Label($"A  ·  {first.Name}   →   B"));
            var other=new ComboBox {ItemsSource=others,DisplayMemberPath="Name",SelectedIndex=0};
            var side=new ComboBox {ItemsSource=Enum.GetValues<StitchSide>(),SelectedIndex=0};
            var width=Numbers(1,DungeonRoute.MaxWidth,1);
            var gap=Numbers(0,24,2);
            var line=new CheckBox {Content="Line the connector with walls",IsChecked=false,IsEnabled=BuildWall!=null};
            var controls=new System.Windows.Controls.Primitives.UniformGrid {Columns=4};
            controls.Children.Add(owner.Labeled("Map B",other));
            controls.Children.Add(owner.Labeled("Place B to the",side));
            controls.Children.Add(owner.Labeled("Gap in tiles",gap));
            controls.Children.Add(owner.Labeled("Clear width",width));
            header.Children.Add(controls);
            header.Children.Add(line);
            header.Children.Add(owner.Hint($"Click a floor on either map to move that connection point. The other map aligns automatically. " +
                $"The connector uses {floor.Family.Name} from Build. Wheel zooms, middle drag pans."));
            DockPanel.SetDock(header,Dock.Top);
            layout.Children.Add(header);
            var bottom=new StackPanel();
            var summary=owner.Hint("");
            bottom.Children.Add(summary);
            var warning=owner.Hint("");
            warning.Foreground = WebsiteTheme.Solid(0xFFAAA0);
            bottom.Children.Add(warning);
            var name=new TextBox {MaxLength=96};
            bottom.Children.Add(owner.Labeled("New map name",name));
            bottom.Children.Add(owner.Hint("The new map keeps A’s entrance, settings and rewards and B’s exit. The unlock quest starts blank. " +
                "Both sections run in one instance. The originals are unchanged."));
            var view=new DungeonCanvas {MinHeight=100};
            DungeonStitch? plan=null;
            var create=owner.Button("Create combined map",()=>
            {
                if (plan?.Ready!=true || string.IsNullOrWhiteSpace(name.Text)) return;
                plan.Create(Project,name.Text.Trim());
                accept(plan.Map);
            });
            int seed=Random.Shared.Next();
            DungeonCell? from=null,to=null;
            void Reset()
            {
                from=to=null;
                if (other.SelectedItem is DungeonDefinition next) name.Text=first.Name+" + "+next.Name;
                Preview();
            }
            void Preview()
            {
                if (other.SelectedItem is not DungeonDefinition second || side.SelectedItem is not StitchSide position) return;
                create.IsEnabled=false;
                view.Dungeon=null;
                view.Construction=null;
                view.InvalidateVisual();
                plan=null;
                warning.Text="";
                try
                {
                    from ??= DungeonStitch.EndPoint(first,position,true);
                    to ??= DungeonStitch.EndPoint(second,position,false);
                    plan=new(first,second,position,(int)gap.SelectedItem,(int)width.SelectedItem,from.Value,to.Value,floor,
                        line.IsChecked==true ? BuildWall : null,artLibrary,(draft,set)=>StartTerrain(set,false,draft,seed));
                    warning.Text=plan.RouteNote;
                    view.Dungeon=plan.Map;
                    view.StitchFirst=plan.First;
                    view.StitchSecond=plan.Second;
                    view.StitchFrom=plan.From;
                    view.StitchTo=plan.To;
                    if (plan.Ready) view.Construction=plan.Connection;
                    view.Fit();
                    summary.Text=$"A {from}  ·  B {to}  ·  {plan.Map.Width} × {plan.Map.Height} tiles  ·  "+
                        (plan.Ready ? plan.Connection!.Message : plan.Error);
                    create.IsEnabled=plan.Ready && !string.IsNullOrWhiteSpace(name.Text);
                }
                catch (Exception e) when (IsFileError(e) || e is InvalidOperationException or ArgumentException)
                {summary.Text=e.Message;}
            }
            view.Artwork=(id,i)=>images.Tile(plan?.Connection?.Assets.Assets.FirstOrDefault(a=>a.Id==id)
                ?? Project.Assets.FirstOrDefault(a=>a.Id==id),i);
            view.ActorImage=canvas.ActorImage;
            view.PressCell=(cell,firstClick)=>
            {
                if (!firstClick || plan==null) return;
                if (plan.First.Contains(cell)) from=new(cell.X-plan.First.Start.X,cell.Y-plan.First.Start.Y);
                else if (plan.Second.Contains(cell)) to=new(cell.X-plan.Second.Start.X,cell.Y-plan.Second.Start.Y);
                else return;
                Preview();
            };
            view.SizeChanged+=(_,_)=>view.Fit();
            side.SelectionChanged+=(_,_)=>Reset();
            other.SelectionChanged+=(_,_)=>Reset();
            width.SelectionChanged+=(_,_)=>Preview();
            gap.SelectionChanged+=(_,_)=>Preview();
            line.Click+=(_,_)=>Preview();
            name.TextChanged+=(_,_)=>create.IsEnabled=plan?.Ready==true && !string.IsNullOrWhiteSpace(name.Text);
            bottom.Children.Add(Buttons(owner.Button("Reset points",Reset),owner.Button("Fit",view.Fit),create,
                new Button {Content="Cancel",IsCancel=true}));
            DockPanel.SetDock(bottom,Dock.Bottom);
            layout.Children.Add(bottom);
            layout.Children.Add(view);
            Reset();
            return layout;
        }
    }
}

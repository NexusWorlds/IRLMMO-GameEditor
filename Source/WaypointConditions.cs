using System.Windows;
using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        Action<DungeonCell>? waitPick;
        Expander WaitEditor(DungeonDefinition dungeon,DungeonObject actor,PatrolPlan plan,int point)
        {
            var current=plan.Waits?.GetValueOrDefault(point)??new PatrolWait();
            var content=new StackPanel{Margin=new Thickness(8,2,4,6)};
            var box=new Expander{Content=content,Margin=new Thickness(4,0,2,5)};
            void Title()=>box.Header=current.Empty?"Wait before leaving…":"Wait • "+current.Description;
            Title();
            void Save(PatrolWait next){
                if(current==next)return;
                current=next;plan.SetWait(point,current);Title();Changed();
                canvas.InvalidateVisual();
            }
            void Number(string name,int value,int max,Action<int> apply){
                var field=new TextBox{Text=value.ToString(),Width=62,Margin=new Thickness(4),VerticalContentAlignment=VerticalAlignment.Center};
                void Commit(){
                    if(int.TryParse(field.Text,out int n)&&n>=0&&n<=max){value=n;apply(n);}
                    else{field.Text=value.ToString();status.Text=$"Use 0 to {max} for {name}.";}
                }
                field.LostKeyboardFocus+=(_,_)=>Commit();
                field.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Commit();}};
                var row=new WrapPanel();
                row.Children.Add(field);row.Children.Add(owner.Hint(name));content.Children.Add(row);
            }
            void Target(string label,string? selected,IEnumerable<(string Id,string Name)> options,Action<string?> apply){
                var items=options.ToList();
                if(selected!=null&&!items.Any(v=>v.Id==selected))items.Add((selected,"Missing • "+selected));
                var choice=new ComboBox{ItemsSource=new[]{"No requirement"}.Concat(items.Select(v=>v.Name)).ToArray(),
                    SelectedIndex=selected==null?0:items.FindIndex(v=>v.Id==selected)+1,Margin=new Thickness(3),MaxDropDownHeight=260};
                choice.SelectionChanged+=(_,ev)=>{ev.Handled=true;if(choice.SelectedIndex>=0)apply(choice.SelectedIndex==0?null:items[choice.SelectedIndex-1].Id);};
                content.Children.Add(owner.Hint(label));content.Children.Add(choice);
            }
            var team=PatrolPlan.Formation(dungeon,actor);
            IEnumerable<(string,string)> Targets(DungeonObjectKind kind)=>dungeon.Objects.Where(o=>o.Kind==kind&&
                (kind!=DungeonObjectKind.Enemy||!team.Contains(o)&&o.StartsAs==DungeonDisposition.Hostile)).Select(o=>(o.Id,o.Name+" • "+o.Cell));
            content.Children.Add(owner.Hint("All rules apply together. Timer starts on arrival. Zero turns off a number."));
            Number("Wait seconds (0–3600)",current.Seconds,3600,n=>Save(current with{Seconds=n}));
            Number("Player within tiles (0–100)",current.Nearby,100,n=>Save(current with{Nearby=n}));
            var tileText=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
            void TileLabel()=>tileText.Text=current.Tile is {} p?"Player steps on tile "+p:"Player steps on tile • none";
            TileLabel();content.Children.Add(tileText);
            content.Children.Add(Buttons(owner.Button("Pick tile",()=>{
                Mode(Tool.WaypointTile);
                waitPick=cell=>{
                    if(map!=dungeon||actor.Patrol!=plan||dungeon.Escort!=actor&&!dungeon.Objects.Contains(actor)){Mode(Tool.Select);return;}
                    if(!dungeon.IsWalkable(cell)||dungeon.Objects.Any(o=>(o.BlocksMovement||o.Kind==DungeonObjectKind.Gate)&&o.Covers(o.Cell,cell))){
                        status.Text="Pick a walkable floor tile away from gates and blocking objects.";return;
                    }
                    Mode(Tool.Select);Save(current with{Tile=cell});TileLabel();status.Text="Trigger set at "+cell+".";
                };
            }),owner.Button("Show",()=>{if(current.Tile is {} p)canvas.CenterOn(p);}),
              owner.Button("Clear tile",()=>{Mode(Tool.Select);Save(current with{Tile=null});TileLabel();})));
            content.Children.Add(owner.Hint("The step counts even before the actor arrives. A new visit requires a fresh step unless unlocked for this run."));
            Target("Switch activated",current.Switch,Targets(DungeonObjectKind.Switch),v=>Save(current with{Switch=v}));
            Target("Gate open",current.Gate,Targets(DungeonObjectKind.Gate),v=>Save(current with{Gate=v}));
            Target("Enemy defeated",current.Enemy,Targets(DungeonObjectKind.Enemy),v=>Save(current with{Enemy=v}));
            Target("Encounter cleared",current.Encounter,dungeon.Encounters.Where(e=>!team.Any(o=>o.Kind==DungeonObjectKind.Enemy&&o.EncounterId==e.Id)
                &&dungeon.Objects.Any(o=>o.Kind==DungeonObjectKind.Enemy&&o.EncounterId==e.Id)).Select(e=>(e.Id,e.Name)),v=>Save(current with{Encounter=v}));
            if(dungeon.Escort==actor){
                var line=new TextBox{Text=current.Line??"",MaxLength=116,TextWrapping=TextWrapping.Wrap,MinHeight=46,Margin=new Thickness(4)};
                content.Children.Add(owner.Hint("Guide dialogue on arrival (optional). Add a timer or condition so the guide stops to speak."));
                content.Children.Add(line);
                line.LostKeyboardFocus+=(_,_)=>{
                    if(current.Empty&&line.Text.Trim().Length>0)Save(current with{Seconds=3,Line=line.Text.Trim()});
                    else Save(current with{Line=line.Text.Trim().Length==0?null:line.Text.Trim()});
                    Title();
                };
            }
            var once=new CheckBox{Content="Unlock once for this run",IsChecked=current.Once,Margin=new Thickness(4)};
            once.Click+=(_,_)=>Save(current with{Once=once.IsChecked==true});
            if(dungeon.Escort!=actor)content.Children.Add(once);
            content.Children.Add(owner.Button("Remove wait",()=>{Mode(Tool.Select);Save(new());RenderInspector();}));
            return box;
        }
    }
}

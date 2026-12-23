using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private static readonly string[] Arrangements=["Left","Centre X","Right","Top","Centre Y","Bottom","Space across","Space down"];
        private void SetSelection(List<LayoutPart> parts)
        {
            canvas.Others.Clear();
            foreach(var p in parts.SkipLast(1))canvas.Others.Add(p);
            Select(parts.LastOrDefault());
        }
        private void Solo(LayoutPart? p){canvas.Others.Clear();Select(p);}
        private List<LayoutPart> SelectedParts()=>CombatLayout.Walk(layout.Nodes).Where(canvas.Chosen).ToList();
        private void SelectionPanel()
        {
            fields.Children.Add(Label($"{canvas.Others.Count+1} layers selected",true));
            fields.Children.Add(Label("Drag the selection together or nudge with the arrow keys."));
            fields.Children.Add(Row(Btn("Group","Group sibling layers (Ctrl+G).",Group),Btn("Duplicate","Duplicate the selection.",()=>Execute(Command.Duplicate))));
            fields.Children.Add(Label("Align and distribute",true));
            fields.Children.Add(Row(Arrangements.Select((a,i)=>Btn(a,a,()=>Arrange(i))).ToArray()));
            fields.Children.Add(Label("Select one layer to edit its appearance or binding."));
        }
        private void Arrange(int operation)
        {
            if(canvas.Clean)return;
            var parts=SelectedParts();
            var views=parts.Select(canvas.ViewOf).OfType<CombatCanvas.Instance>().ToList();
            if(parts.Count!=views.Count || views.Count<(operation<6?2:3) || parts.Any(p=>p.Locked))
            {Status("Select visible, unlocked layers. Spacing needs at least three.");return;}
            Rect box=views.Select(v=>v.Box).Aggregate(Rect.Union);
            if(operation>=6)views=views.OrderBy(v=>operation==6?v.Box.Left:v.Box.Top).ToList();
            double start=operation==6?box.Left:box.Top;
            double gap=((operation==6?box.Width:box.Height)-views.Sum(v=>operation==6?v.Box.Width:v.Box.Height))/(views.Count-1);
            Edit(()=>{
                foreach(var v in views){
                    var r=v.Box;
                    switch(operation){
                        case 0:r.X=box.X;break;
                        case 1:r.X=box.X+(box.Width-r.Width)/2;break;
                        case 2:r.X=box.Right-r.Width;break;
                        case 3:r.Y=box.Y;break;
                        case 4:r.Y=box.Y+(box.Height-r.Height)/2;break;
                        case 5:r.Y=box.Bottom-r.Height;break;
                        case 6:r.X=start;start+=r.Width+gap;break;
                        case 7:r.Y=start;start+=r.Height+gap;break;
                    }
                    v.Part.Place(v.Parent,r,false);
                }
            });
            canvas.Focus();
        }
        private void Group()
        {
            if(canvas.Clean)return;
            var members=SelectedParts();
            var views=members.Select(canvas.ViewOf).OfType<CombatCanvas.Instance>().ToList();
            if(members.Count<2 || views.Count!=members.Count || members.Any(p=>p.Locked || p.Repeat!="" || p.Safe) ||
               views.Any(v=>v.Container!=views[0].Container)){
                Status("Group visible siblings in one parent. Keep repeated actors and safe insets outside the group.");return;
            }
            var parent=Parent(members[0]);
            if(parent?.Locked==true){Status("Unlock the parent first.");return;}
            var list=Siblings(members[0]);
            var bounds=views.Select(v=>v.Box).Aggregate(Rect.Union);
            if(bounds.Width>4096 || bounds.Height>4096 || items.Count>=750){Status("Group exceeds the size or layer limit.");return;}
            var group=new LayoutPart{Name="Group",IsGroup=true,Ax=50,Ay=50,Children=members};
            // One additional nesting level. Selected nodes already count toward the document limit.
            if(!CanInsert(parent,group,members.Sum(p=>1+CombatLayout.Walk(p.Children).Count())))return;
            group.Place(views[0].Parent,bounds,true);
            Edit(()=>{
                int at=list.IndexOf(members[0]);
                foreach(var v in views){list.Remove(v.Part);v.Part.Place(bounds,v.Box,true);}
                list.Insert(at,group);canvas.Others.Clear();canvas.Selected=group;
            },true);
            canvas.Focus();
        }
        private void Ungroup()
        {
            if(canvas.Clean || canvas.Selected is not {IsGroup:true,Locked:false} group || canvas.Current is not {} view ||
                canvas.Others.Count!=0)return;
            if(group.Children.Any(c=>c.Locked || c.Repeat!="" || c.Safe) || group.Menu || group.ScrollHeight>0){
                Status("Unlock children and remove menu, repeat, scroll or inset behavior before ungrouping.");return;
            }
            var list=Siblings(group);
            Edit(()=>{
                int at=list.IndexOf(group);list.Remove(group);
                foreach(var child in group.Children){
                    child.Place(view.Parent,child.Bounds(view.Box),true);
                    list.Insert(at++,child);
                }
                canvas.Others.Clear();
                foreach(var p in group.Children.SkipLast(1))canvas.Others.Add(p);
                canvas.Selected=group.Children.LastOrDefault();
            },true);
            canvas.Focus();
        }
        private void MoveLayer(LayoutPart part,LayoutPart target,int zone)
        {
            if(canvas.Clean || part==target || part.Locked || Parent(part)?.Locked==true)return;
            var parent=zone==0?target:Parent(target);
            if(parent?.Locked==true || parent==part || parent!=null && CombatLayout.Walk(part.Children).Contains(parent)){
                Status("Choose an unlocked destination outside this branch.");return;
            }
            if(!CanInsert(parent,part,1+CombatLayout.Walk(part.Children).Count()))return;
            var from=Siblings(part);var to=parent?.Children??layout.Nodes;
            var old=canvas.ViewOf(part);
            var destination=parent==null?null:canvas.ViewOf(parent);
            if(from!=to && (part.Repeat!="" || part.Safe || old==null || parent!=null && destination==null)){
                Status("To change parents, show both layers in this scene. Keep repeats and inset roots in place.");return;
            }
            var bounds=destination==null?new Rect(0,0,canvas.Width,canvas.Height):canvas.ChildBounds(destination);
            Edit(()=>{
                from.Remove(part);
                int at=zone==0?to.Count:to.IndexOf(target)+(zone>0?1:0);
                to.Insert(at,part);
                if(from!=to)part.Place(bounds,old!.Box,true);
                canvas.Others.Clear();canvas.Selected=part;
            },true);
            canvas.Focus();
        }
        private Point treeOrigin;
        private TreeViewItem? dragRow,hover;
        private static TreeViewItem? TreeRow(object source)
        {
            for(var d=source as DependencyObject;d is Visual;d=VisualTreeHelper.GetParent(d))
                if(d is TreeViewItem row)return row;
            return null;
        }
        private void ClearHover()
        {
            if(hover!=null){hover.ClearValue(Control.BorderBrushProperty);hover.ClearValue(Control.BorderThicknessProperty);}
            hover=null;
        }
        private void LayerTree()
        {
            tree.AllowDrop=true;
            tree.PreviewMouseLeftButtonDown+=(_,e)=>{
                dragRow=null;
                var row=TreeRow(e.OriginalSource);
                if(canvas.Clean || row?.Tag is not LayoutPart p || e.OriginalSource is ToggleButton)return;
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){
                    canvas.Toggle(p);canvas.Focus();e.Handled=true;return;
                }
                if(canvas.Others.Count>0)Solo(p);
                if(!p.Locked){treeOrigin=e.GetPosition(tree);dragRow=row;}
            };
            tree.PreviewMouseLeftButtonUp+=(_,_)=>dragRow=null;
            tree.PreviewMouseMove+=(_,e)=>{
                if(e.LeftButton!=MouseButtonState.Pressed){dragRow=null;return;}
                if(dragRow is not {} row || (e.GetPosition(tree)-treeOrigin).Length<6)return;
                dragRow=null;
                try{DragDrop.DoDragDrop(row,new DataObject(typeof(LayoutPart),row.Tag),DragDropEffects.Move);}
                finally{ClearHover();}
            };
            int Zone(TreeViewItem row,DragEventArgs e){
                double y=e.GetPosition(row).Y;
                return y<7?-1:y>18?1:0;
            }
            tree.PreviewDragOver+=(_,e)=>{
                ClearHover();e.Effects=DragDropEffects.None;e.Handled=true;
                if(canvas.Clean || e.Data.GetData(typeof(LayoutPart)) is not LayoutPart p || !items.ContainsKey(p) ||
                    TreeRow(e.OriginalSource) is not {} row || row.Tag==p)return;
                int zone=Zone(row,e);hover=row;
                row.BorderBrush=CombatCanvas.Brush("#008A91");
                row.BorderThickness=zone==0?new(2):new(0,zone<0?2:0,0,zone>0?2:0);
                e.Effects=DragDropEffects.Move;
                Status(zone==0?"Drop inside "+((LayoutPart)row.Tag).Name:zone<0?"Drop before layer":"Drop after layer");
            };
            tree.PreviewDrop+=(_,e)=>{
                ClearHover();e.Handled=true;
                if(e.Data.GetData(typeof(LayoutPart)) is LayoutPart p && items.ContainsKey(p) && TreeRow(e.OriginalSource) is {} row)
                    MoveLayer(p,(LayoutPart)row.Tag,Zone(row,e));
            };
            tree.PreviewMouseRightButtonDown+=(_,e)=>{
                if(canvas.Clean || TreeRow(e.OriginalSource)?.Tag is not LayoutPart p)return;
                if(!canvas.Chosen(p))Solo(p);
                e.Handled=true;ShowContext(tree);
            };
        }
        private void ShowContext(UIElement source)
        {
            var menu=new ContextMenu{PlacementTarget=source,Placement=PlacementMode.MousePoint};
            void AddItem(string title,Action action,bool enabled=true){
                var item=new MenuItem{Header=title,IsEnabled=enabled};
                item.Click+=(_,_)=>Run(action);menu.Items.Add(item);
            }
            if(canvas.Selected is {} p && Parent(p) is {} parent)AddItem("Select "+parent.Name,()=>Solo(parent));
            foreach(var s in shortcuts.Where(x=>x.Action is not (Command.Open or Command.Save or Command.SaveAs or Command.Cancel)))
                AddItem(s.Title+"     "+s.Hint,()=>Execute(s.Action),Available(s.Action));
            if(canvas.Others.Count>0){
                var align=new MenuItem{Header="Align and distribute"};
                for(int i=0;i<Arrangements.Length;i++){
                    int op=i;var item=new MenuItem{Header=Arrangements[i]};item.Click+=(_,_)=>Arrange(op);align.Items.Add(item);
                }
                menu.Items.Add(align);
            }
            AddItem("Component templates…",Templates);
            menu.IsOpen=true;
        }
    }
}


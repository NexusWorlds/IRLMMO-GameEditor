using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        // The copied branch refers to this document's image dictionary. It survives
        // undo and redo but is cleared when a different layout is loaded.
        private sealed record LayerClip(string Json,string? ParentId,bool Cut);
        private LayerClip? clipboard;
        private enum Command { Group, Ungroup, Undo, Redo, Cut, Copy, Paste, Inside, Duplicate, Delete, Backward, Forward, Open, Save, SaveAs, Cancel }
        private const ModifierKeys Ctrl=ModifierKeys.Control, Both=Ctrl|ModifierKeys.Shift;
        private sealed record Shortcut(Command Action,string Title,Key Key,ModifierKeys Modifiers,string Hint);
        private static readonly Shortcut[] shortcuts=[
            new(Command.Undo,"Undo",Key.Z,Ctrl,"Ctrl+Z"),
            new(Command.Redo,"Redo",Key.Y,Ctrl,"Ctrl+Y / Ctrl+Shift+Z"),
            new(Command.Cut,"Cut",Key.X,Ctrl,"Ctrl+X"),
            new(Command.Copy,"Copy",Key.C,Ctrl,"Ctrl+C"),
            new(Command.Paste,"Paste beside",Key.V,Ctrl,"Ctrl+V"),
            new(Command.Inside,"Paste inside",Key.V,Both,"Ctrl+Shift+V"),
            new(Command.Duplicate,"Duplicate",Key.D,Ctrl,"Ctrl+D"),
            new(Command.Delete,"Delete",Key.Delete,ModifierKeys.None,"Del"),
            new(Command.Group,"Group",Key.G,Ctrl,"Ctrl+G"),
            new(Command.Ungroup,"Ungroup",Key.G,Both,"Ctrl+Shift+G"),
            new(Command.Backward,"Send backward",Key.OemOpenBrackets,Ctrl,"Ctrl+["),
            new(Command.Forward,"Bring forward",Key.OemCloseBrackets,Ctrl,"Ctrl+]"),
            new(Command.Open,"Open JSON…",Key.O,Ctrl,"Ctrl+O"),
            new(Command.Save,"Save",Key.S,Ctrl,"Ctrl+S"),
            new(Command.SaveAs,"Save as…",Key.S,Both,"Ctrl+Shift+S"),
            new(Command.Cancel,"Cancel or deselect",Key.Escape,ModifierKeys.None,"Esc")
        ];

        private Button EditMenu()
        {
            var button=new Button{Content="Edit ▾",Margin=new(2),Padding=new(8,4,8,4),
                ToolTip="Layer commands and keyboard shortcuts. Nudge on the canvas with arrows or Shift+arrows."};
            button.Click+=(_,_)=>{
                var menu=new ContextMenu{PlacementTarget=button,Placement=PlacementMode.Bottom};
                foreach(var entry in shortcuts)
                {
                    if(entry.Action is Command.Cut or Command.Backward or Command.Open or Command.Cancel)
                        menu.Items.Add(new Separator());
                    var item=new MenuItem{Header=entry.Title,InputGestureText=entry.Hint,IsEnabled=Available(entry.Action)};
                    item.Click+=(_,_)=>Run(()=>Execute(entry.Action));
                    menu.Items.Add(item);
                }
                menu.IsOpen=true;
            };
            return button;
        }

        private void PreviewMode(bool preview)
        {
            canvas.CancelGesture();
            if(!preview && canvas.Preview.Guild is {} g)g.Bank.Inspecting=false;
            canvas.Clean=preview;canvas.OpenMenus.Clear();canvas.Compose();
            canvas.Preview=canvas.Preview with{Seconds=10};
            RestartDemo();
            insertTools.IsEnabled=fields.IsEnabled=!preview;QueueReview();
            canvas.InvalidateVisual();
            Status();
        }

        private bool Available(Command action)
        {
            if(action==Command.Cancel)return true;
            if(canvas.IsMouseCaptured)return false;
            if(action is Command.Open or Command.Save or Command.SaveAs)return true;
            var p=canvas.Selected;
            if(action==Command.Copy)return p!=null;
            if(canvas.Clean)return false;
            return action switch{
                Command.Group=>canvas.Others.Count>0,
                Command.Ungroup=>canvas.Others.Count==0 && p is {IsGroup:true,Locked:false},
                Command.Undo=>undo.Count>0,
                Command.Redo=>redo.Count>0,
                Command.Paste=>clipboard!=null,
                Command.Inside=>clipboard!=null && p is {Locked:false},
                Command.Backward=>canvas.Others.Count==0 && p is {Locked:false} && Siblings(p).IndexOf(p)>0,
                Command.Forward=>canvas.Others.Count==0 && p is {Locked:false} && Siblings(p)[^1]!=p,
                _=>p is {Locked:false}
            };
        }

        private void DesignerKeyDown(object sender,KeyEventArgs e)
        {
            if(!View.IsVisible || e.Handled)return;
            if(!View.IsKeyboardFocusWithin && !(Keyboard.Modifiers.HasFlag(Ctrl) && e.Key is Key.O or Key.S))return;
            var focus=Keyboard.FocusedElement;
            if(focus is ComboBox{IsDropDownOpen:true})return;
            e.Handled=HandleKey(e.Key,Keyboard.Modifiers,e.IsRepeat,focus);
        }

        private bool HandleKey(Key key,ModifierKeys mods,bool repeat,IInputElement? focus)
        {
            if(canvas.Fight!=null)return PlayerKey(key,mods,repeat);
            var entry=shortcuts.FirstOrDefault(x=>x.Key==key && x.Modifiers==mods);
            if(key==Key.Z && mods==Both)entry=shortcuts.First(x=>x.Action==Command.Redo);
            if(entry?.Action is Command.Open or Command.Save or Command.SaveAs)
            {
                if(!repeat && !canvas.IsMouseCaptured)
                {
                    // The inspector commits its active field on focus loss.
                    canvas.Focus();
                    Run(()=>Execute(entry.Action));
                }
                return true;
            }
            if(focus is TextBoxBase or PasswordBox)return false;
            if(entry!=null)
            {
                if(!repeat)Run(()=>Execute(entry.Action));
                return true;
            }
            if(focus!=canvas || canvas.Clean || canvas.IsMouseCaptured || canvas.DrawPanel!=null ||
                canvas.Selected is not {Locked:false} p || mods is not (ModifierKeys.None or ModifierKeys.Shift) ||
                key is not (Key.Left or Key.Right or Key.Up or Key.Down))return false;
            int step=mods==ModifierKeys.Shift?10:1;
            double x=Math.Clamp(p.X+(key==Key.Left?-step:key==Key.Right?step:0),-10000,10000);
            double y=Math.Clamp(p.Y+(key==Key.Up?-step:key==Key.Down?step:0),-10000,10000);
            if(x==p.X && y==p.Y)return true;
            if(!repeat || undo.Count==0 || redo.Count>0)Checkpoint();
            foreach(var other in canvas.Others){other.X=Math.Clamp(other.X+x-p.X,-10000,10000);other.Y=Math.Clamp(other.Y+y-p.Y,-10000,10000);}
            p.X=x;p.Y=y;
            Refresh(false);
            return true;
        }

        private void Execute(Command action)
        {
            if(!Available(action))
            {
                if(canvas.Clean)status.Text="Uncheck Preview to edit the layout.";
                else if(action is Command.Inside or Command.Paste && clipboard==null)
                    status.Text="Copy or cut a layer in this layout first.";
                else if(canvas.Selected is {Locked:true})status.Text="Unlock this layer before editing it.";
                return;
            }
            if(action==Command.Cancel)
            {
                if(canvas.DrawPanel!=null || canvas.IsMouseCaptured || canvas.AreaTool)canvas.CancelGesture();
                else Solo(null);
                Status();canvas.Focus();return;
            }
            if(canvas.DrawPanel!=null)canvas.CancelGesture();
            switch(action)
            {
                case Command.Group: Group();return;
                case Command.Ungroup: Ungroup();return;
                case Command.Open: Open();return;
                case Command.Save: Save(false);return;
                case Command.SaveAs: Save();return;
                case Command.Undo: History(undo,redo);return;
                case Command.Redo: History(redo,undo);return;
                case Command.Paste: case Command.Inside:
                    Paste(clipboard!,action==Command.Inside);return;
            }
            var p=canvas.Selected!;
            var list=Siblings(p);
            if(canvas.Others.Count>0 && action is Command.Copy or Command.Cut or Command.Duplicate or Command.Delete)
            {
                var members=SelectedParts();
                if(members.Any(n=>n.Locked))return;
                if(action!=Command.Delete)
                {
                    if(members.Any(n=>Siblings(n)!=list)){Status("Copy layers that share one parent.");return;}
                    var multi=new LayerClip(JsonSerializer.Serialize(members,CombatLayout.Json),Parent(p)?.Id,action==Command.Cut);
                    if(action==Command.Duplicate){Paste(multi,false);return;}
                    clipboard=multi;
                    if(action==Command.Copy){Status($"Copied {members.Count} layers.");return;}
                }
                Edit(()=>{foreach(var n in members)Siblings(n).Remove(n);canvas.Others.Clear();canvas.Selected=null;},true);
                canvas.Focus();return;
            }
            if(action is Command.Cut or Command.Copy or Command.Duplicate)
            {
                var clip=new LayerClip(JsonSerializer.Serialize(new[]{p},CombatLayout.Json),Parent(p)?.Id,action==Command.Cut);
                if(action==Command.Duplicate){Paste(clip,false);return;}
                clipboard=clip;
                if(action==Command.Copy)
                {
                    Status($"Copied {p.Name}. Ctrl+V pastes beside a layer. Ctrl+Shift+V pastes inside.");
                    return;
                }
            }
            if(action is Command.Delete or Command.Cut)
            {
                Edit(()=>{list.Remove(p);canvas.Selected=null;},true);
                if(action==Command.Cut)Status($"Cut {p.Name}. Choose a destination or press Ctrl+Z to restore.");
            }
            else
            {
                var index=list.IndexOf(p);
                Edit(()=>{list.RemoveAt(index);list.Insert(index+(action==Command.Forward?1:-1),p);},true);
            }
            canvas.Focus();
        }

        private LayoutPart? Parent(LayoutPart part)=>CombatLayout.Walk(layout.Nodes)
            .FirstOrDefault(x=>x.Children.Contains(part));

        private bool CanInsert(LayoutPart? parent,LayoutPart branch,int alreadyCounted=0)
        {
            static int Depth(LayoutPart p)=>1+p.Children.Select(Depth).DefaultIfEmpty().Max();
            var depth=Depth(branch);
            var parts=CombatLayout.Walk([branch]).ToList();
            if(CombatLayout.Walk(layout.Nodes).Count()+parts.Count-alreadyCounted>750)
            {
                status.Text="This would exceed the layout limit of 750 layers.";
                return false;
            }
            bool template=parts.Any(p=>p.Repeat!="");
            for(var a=parent;a!=null;a=Parent(a))
            {
                depth++;
                if(template && a.Repeat!="")
                {
                    status.Text="A repeating actor template cannot go inside another actor template.";
                    return false;
                }
            }
            // The document and each children array count toward JSON's 64-level limit.
            if(depth<=31)return true;
            status.Text="Choose a parent closer to the top of the layer tree.";
            return false;
        }

        private void Paste(LayerClip clip,bool inside)
        {
            var selected=canvas.Selected;
            var parent=inside?selected:selected!=null?Parent(selected):
                CombatLayout.Walk(layout.Nodes).FirstOrDefault(p=>p.Id==clip.ParentId);
            var list=parent?.Children??layout.Nodes;
            var copies=JsonSerializer.Deserialize<List<LayoutPart>>(clip.Json,CombatLayout.Json)!;
            if(copies.Any(copy=>!CanInsert(parent,copy)))return;
            var all=CombatLayout.Walk(copies).ToList();
            foreach(var item in all)item.Editing=LayoutFrame.Band(canvas.Preview);
            if(CombatLayout.Walk(layout.Nodes).Count()+all.Count>750){Status("Layout limit is 750 layers.");return;}
            var ids=items.Keys.Select(p=>p.Id).ToHashSet();
            bool move=clip.Cut && !all.Any(p=>ids.Contains(p.Id));
            if(!move)
            {
                FreshIds(copies);
                double delta=0;
                if(parent?.Id==clip.ParentId)
                {
                    var first=copies.First();
                    do{delta+=8;}while(list.Any(p=>p.X==first.X+delta && p.Y==first.Y+delta && p.Ax==first.Ax && p.Ay==first.Ay));
                }
                foreach(var copy in copies){
                    copy.Name+=" copy";copy.X=Math.Min(10000,copy.X+delta);copy.Y=Math.Min(10000,copy.Y+delta);
                }
            }
            Edit(()=>{
                int position=inside || selected==null?list.Count:list.IndexOf(selected)+1;
                list.InsertRange(position,copies);
                canvas.Others.Clear();
                foreach(var item in copies.SkipLast(1))canvas.Others.Add(item);
                canvas.Selected=copies.Last();
            },true);
            canvas.Focus();
        }
    }
}

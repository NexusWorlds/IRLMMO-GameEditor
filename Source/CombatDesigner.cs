using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private readonly MainWindow owner;
        private readonly CombatCanvas canvas = new(){Focusable=true,Authoring=true};
        private readonly TreeView tree = new(){BorderThickness=new(0),Background=Brushes.Transparent};
        private readonly StackPanel fields = new(){Margin=new(9,0,8,12)};
        private readonly TextBlock status = new(){Margin=new(6,5,4,2),Foreground=CombatCanvas.Brush("#24505C")};
        private readonly ScrollViewer viewport = new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=CombatCanvas.Brush("#202C3B"),Padding=new(12)};
        private readonly Dictionary<LayoutPart,TreeViewItem> items=[];
        private readonly ScrollViewer right=new();
        private readonly Grid workspace=new();
        private readonly Button undoButton,redoButton;
        private readonly WrapPanel insertTools;
        private sealed record Revision(string Nodes,string? Selection,int Index,string[] Others,string ViewName);
        private readonly List<Revision> undo=[],redo=[];
        private string? documentPath;
        private readonly bool inventory;
        private readonly bool character,skills,quests,crafting,npcs,social,guild,worldHud,accountUi;
        private string ScreenName=>sheetUi?SheetCatalog.Ids[sheetIndex]:accountUi?"Account":worldHud?"WorldHud":guild?"Guild":social?"Social":npcs?"Npcs":crafting?"Crafting":quests?"Quests":skills?"Talents":character?"Character":inventory?"Inventory":"Combat";
        private string baseline=>Path.Combine(AppContext.BaseDirectory,ScreenName+(inventory?".editor.json":".layout.json"));
        private CombatLayout layout=null!;
        private string saved="";
        private bool selecting,ready;
        private double zoom;
        private ComboBox devices=null!;
        private readonly string[] deviceNames=["Small phone","Standard phone","Large phone","Tall phone","Tablet","Foldable","Custom","Training phone"];
        private readonly (int W,int H)[] sizes=[(320,640),(412,892),(480,960),(393,945),(800,1280),(673,841),(412,892),(402,900)];
        private bool landscape;
        private int customWidth=412,customHeight=892;
        internal readonly DockPanel View=new(){Margin=new(6),Background=Brushes.White};
        private static Button Btn(string label,string tip,Action action)
        {
            var button=new Button{Content=label,ToolTip=tip,Margin=new(2),Padding=new(8,4,8,4)};
            button.Click+=(_,_)=>action();
            return button;
        }
        private static TextBlock Label(string text,bool heading=false)=>new(){Text=text,Margin=new(4,heading?9:2,3,4),
            FontSize=heading?13:12,FontWeight=heading?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=CombatCanvas.Brush(heading?"#124E59":"#344D62"),TextWrapping=TextWrapping.Wrap};
        private static WrapPanel Row(params UIElement[] elements)
        {
            var row=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            foreach(var element in elements) row.Children.Add(element);
            return row;
        }
        private static ComboBox Options(string[] options,int selected,string tip,Action<int> set)
        {
            var box=new ComboBox{ItemsSource=options,SelectedIndex=selected,ToolTip=tip,Margin=new(2),Padding=new(5,3,5,3)};
            box.SelectionChanged+=(_,_)=>{if(box.SelectedIndex>=0)set(box.SelectedIndex);};
            return box;
        }
        private static CheckBox Tick(string text,bool initial,string tip,Action<bool> set)
        {
            var box=new CheckBox{Content=text,IsChecked=initial,ToolTip=tip,Margin=new(5,6,5,4),VerticalAlignment=VerticalAlignment.Center};
            box.Click+=(_,_)=>set(box.IsChecked==true);
            return box;
        }
        private static void DockAt(DockPanel parent,UIElement child,Dock side)
        {DockPanel.SetDock(child,side);parent.Children.Add(child);}
        private void Run(Action action)
        {
            try { action(); }
            catch(Exception e){MessageBox.Show(owner,e.Message,ScreenName+" designer",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }
        internal CombatDesigner(MainWindow window,int screen=0)
        {
            owner=window;
            inventory=screen!=0;
            sheetIndex=screen-11;character=screen==2;skills=screen==3;quests=screen==4;crafting=screen==5;npcs=screen==6;social=screen==7;guild=screen==8;worldHud=screen==9;accountUi=screen==10;
            if(inventory){
                canvas.Preview=new(World:worldHud?new WorldHudPreview():null,Guild:guild?new GuildPreview():null,Social:social?new SocialPreview():null,Npc:npcs?new NpcPreview():null,Book:crafting?new RecipePreview():null,Journal:quests?new QuestPreview():null,Skills:skills?new SkillBuild():null,State:sheetUi?SheetCatalog.Views[sheetIndex][0]:accountUi?"Sign in":worldHud?"World map":guild?"Guild overview":social?"Friends":npcs?"NPC dialogue":crafting?"Recipe book":quests?"Active quests":skills?"Talents":character?"Avatar & Gear":"Inventory",Buffs:false,Cosmetic:0);
                backups=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "IRLMMO","GameEditor","Recovery",ScreenName));
            }
            undoButton=Btn("Undo","Undo the last change (Ctrl+Z).",()=>History(undo,redo));
            redoButton=Btn("Redo","Reapply the last undone change (Ctrl+Y or Ctrl+Shift+Z).",()=>History(redo,undo));
            devices=Options(deviceNames,1,"Choose the usable screen size in density-independent pixels.",_=>Device());
            DockAt(View,MainTools(),Dock.Top);
            if(!inventory)SetupScenes();
            DockAt(View,sheetUi?SheetTools():accountUi?AccountTools():worldHud?WorldTools():guild?GuildTools():social?SocialTools():npcs?NpcTools():crafting?RecipeTools():quests?QuestTools():skills?SkillTools():inventory?InventoryTools():PreviewTools(),Dock.Top);
            SetupFooter();
            SetupRecovery();
            workspace.ColumnDefinitions.Add(new(){Width=new(188)});
            workspace.ColumnDefinitions.Add(new());
            workspace.ColumnDefinitions.Add(new(){Width=new(253)});
            var left=new DockPanel();
            var switcher=new ComboBox{ItemsSource=UiScreenNames,SelectedIndex=screen,
                Margin=new(4,7,4,5),Padding=new(6,5,3,5),FontWeight=FontWeights.SemiBold,ToolTip="Switch interface. Each keeps its own edits and history."};
            switcher.SelectionChanged+=(_,_)=>{
                if(switcher.SelectedIndex==screen || switcher.SelectedIndex<0)return;
                ClosePalettes();comparison?.Close();
                Run(()=>owner.SwitchUi(switcher.SelectedIndex));
                switcher.SelectedIndex=screen;
            };
            DockAt(left,switcher,Dock.Top);
            insertTools=Insertion(false);
            DockAt(left,insertTools,Dock.Bottom);
            left.Children.Add(tree);workspace.Children.Add(left);
            viewport.Content=new Border{Child=canvas,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            viewport.SizeChanged+=(_,_)=>Fit();
            Grid.SetColumn(viewport,1);workspace.Children.Add(viewport);
            FieldMarkers.Mark(fields, FieldDelivery.Layout);
            right.Content=fields;right.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            Grid.SetColumn(right,2);workspace.Children.Add(right);
            workspace.ColumnDefinitions[0].MinWidth=182;
            workspace.ColumnDefinitions[1].MinWidth=120;
            workspace.ColumnDefinitions[2].MinWidth=242;
            foreach(int side in new[]{0,2}){
                var splitter=new GridSplitter{Width=4,Background=CombatCanvas.Brush("#D6E2E6"),
                    HorizontalAlignment=side==0?HorizontalAlignment.Right:HorizontalAlignment.Left,
                    VerticalAlignment=VerticalAlignment.Stretch,ResizeDirection=GridResizeDirection.Columns,
                    ResizeBehavior=side==0?GridResizeBehavior.CurrentAndNext:GridResizeBehavior.PreviousAndCurrent,
                    ToolTip="Drag to resize the panel."};
                Grid.SetColumn(splitter,side);workspace.Children.Add(splitter);
            }
            View.Children.Add(workspace);
            tree.SelectedItemChanged+=(_,e)=>{
                if(!selecting && e.NewValue is TreeViewItem{Tag:LayoutPart p}){canvas.Index=0;Solo(p);canvas.Reveal();}
            };
            canvas.Pick=Solo;canvas.Choose=SetSelection;canvas.Context=_=>ShowContext(canvas);LayerTree();canvas.Refresh=()=>Refresh(false);
            canvas.BeginDrag=()=>{
                var before=Capture();
                return ()=>{if(before.Nodes!=Snapshot())PushUndo(before);};
            };
            owner.PreviewKeyDown+=DesignerKeyDown;
            owner.Closing+=(_,e)=>{if(!e.Cancel && ready) e.Cancel=!CanLeave();};
            var staged=Path.Combine(owner.LayoutFolder,Path.GetFileName(baseline));
            Load(File.Exists(staged)?staged:baseline);
        }

        private void DrawWindow()
        {
            if(canvas.Clean){status.Text="Uncheck Preview before drawing.";return;}
            canvas.AreaTool=false;
            if(canvas.DrawPanel!=null){canvas.DrawPanel=null;Status();return;}
            status.Text="Drag on the screen to draw the new panel. Press Esc to cancel.";
            canvas.DrawPanel=rect=>{
                var previous=canvas.Selected;
                Add("Panel");
                if(canvas.Selected==previous)return;
                if(rect.Width<5 || rect.Height<5)rect=new Rect(rect.X,rect.Y,160,96);
                var parent=new Rect(0,0,canvas.Width,canvas.Height);
                var p=canvas.Selected!;
                p.Ax=rect.X+rect.Width/2<parent.Width/3?0:rect.X+rect.Width/2>2*parent.Width/3?100:50;
                p.Ay=rect.Y+rect.Height/2<parent.Height/3?0:rect.Y+rect.Height/2>2*parent.Height/3?100:50;
                p.Place(parent,rect,true);Refresh(false);
            };
        }
        private void Device()
        {
            int i=devices.SelectedIndex;
            if(i==6)
            {
                var w=new TextBox{Text=customWidth.ToString(),ToolTip="Width in dp, 240 to 2500."};
                var h=new TextBox{Text=customHeight.ToString(),ToolTip="Height in dp, 240 to 2500."};
                var body=new StackPanel{Margin=new(16)};
                var dialog=new Window{Title="Custom screen",Owner=owner,Content=body,Width=270,SizeToContent=SizeToContent.Height,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner};
                body.Children.Add(Label("Width in dp"));body.Children.Add(w);body.Children.Add(Label("Height in dp"));body.Children.Add(h);
                body.Children.Add(Btn("Apply","Use this preview size.",()=>{
                    if(int.TryParse(w.Text,out var a)&&int.TryParse(h.Text,out var b)&&a is >=240 and <=2500&&b is >=240 and <=2500)
                    {customWidth=a;customHeight=b;dialog.DialogResult=true;}
                    else MessageBox.Show(dialog,"Enter dimensions from 240 to 2500 dp.");
                }));
                dialog.ShowDialog();
            }
            ApplySize();
        }
        private void ApplySize()
        {
            var i=devices.SelectedIndex;
            var (w,h)=i==6?(customWidth,customHeight):sizes[i];
            Sim(canvas.Preview with{Width=landscape?h:w,Height=landscape?w:h});
        }
        private void Sim(CombatPreview sample){canvas.Preview=sample;Refresh(false);Fit();}
        private void Fit()
        {
            if(viewport.ActualWidth<40 || viewport.ActualHeight<40)return;
            canvas.Scale=zoom>0?zoom:Math.Max(.05,Math.Min((viewport.ActualWidth-32)/canvas.Width,(viewport.ActualHeight-32)/canvas.Height));
            canvas.LayoutTransform=new ScaleTransform(canvas.Scale,canvas.Scale);
            canvas.InvalidateVisual();
        }
        private void Load(string file)
        {
            var next=CombatLayout.Open(file);
            bool combined=inventory && !skills && !quests && !crafting && !npcs && !social && !guild && !worldHud && !accountUi && !sheetUi && next.Screen=="InventoryModal";
            if(combined)next=Separate(next,CombatLayout.Open(baseline),character);
            if(next.Screen!=(inventory?ScreenName+"Editor":"CombatEncounterActivity"))
                throw new InvalidDataException("Select the matching interface above Layers before opening this file.");
            bool legacy=next.Version<5;

            // Exported designs may omit artwork from slots that had been removed.
            if(!string.Equals(file,baseline,StringComparison.OrdinalIgnoreCase))
            {
                var sample=CombatLayout.Open(baseline);
                if(legacy)next.Upgrade(sample);
                if(ScreenName=="Progress")next.RestoreDungeonScenes(sample);
                foreach(var pair in sample.Images)next.Images.TryAdd(pair.Key,pair.Value);
            }
            next.Version=5;
            var images=next.Decode();
            if(inventory){canvas.BagMoves.Clear();previousWindows.Clear();canvas.Preview=canvas.Preview with{MoveSlot=-1};}
            documentPath=combined || legacy || string.Equals(file,baseline,StringComparison.OrdinalIgnoreCase)?null:file;
            clipboard=null;canvas.Others.Clear();canvas.OpenMenus.Clear();canvas.ResetScroll();
            canvas.CancelGesture();
            lastBackup="";
            layout=next;canvas.Feedback=next.Feedback;canvas.Roots=layout.Nodes;canvas.Art=images;
            undo.Clear();redo.Clear();saved=Snapshot();ready=true;
            canvas.Selected=null;canvas.Index=0;
            Refresh(true);Fit();RestartDemo();
            if(legacy)Status("Imported an earlier layout. Save As to keep your original version.");
            if(combined)Status("Imported the "+ScreenName+" portion. Save As to keep the combined original.");
        }
        private bool CanLeave()
        {
            if(!ready || Snapshot()==saved)return true;
            var answer=MessageBox.Show(owner,$"Export your {ScreenName} layout before leaving?","Unsaved layout",
                MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(answer==MessageBoxResult.No){TryBackup();return true;}
            if(answer!=MessageBoxResult.Yes)return false;
            bool ok=false;Run(()=>ok=Save());return ok;
        }
        private void Open()
        {
            var dlg=new OpenFileDialog{Filter=ScreenName+" layout|*.json"};
            if(dlg.ShowDialog(owner)==true && CanLeave())Load(dlg.FileName);
        }
        public void StageChanges(string folder){
            if(!ready || Snapshot()==saved)return;
            string path=Path.Combine(folder,"Layout-"+WorkspaceState.Hash(ScreenName)+".json");
            layout.Save(path);owner.StageLayout(path);
            saved=Snapshot();lastBackup="";Status();
        }
        private bool Save(bool ask=true)
        {
            var path=documentPath;
            if(ask || path==null)
            {
                var dlg=new SaveFileDialog{Filter=ScreenName+" layout|*.json",DefaultExt=".json",
                    FileName=path==null?"IRLMMO-"+ScreenName+".layout.json":Path.GetFileName(path)};
                if(path!=null)dlg.InitialDirectory=Path.GetDirectoryName(path);
                if(dlg.ShowDialog(owner)!=true)return false;
                path=dlg.FileName;
            }
            if(Directory.EnumerateFiles(AppContext.BaseDirectory,"Shared-*.component.json").Any(f=>string.Equals(f,path,StringComparison.OrdinalIgnoreCase)) ||
                new[]{"Inventory.editor.json","Character.editor.json","Talents.editor.json","Talents.samples.json","Quests.editor.json","Crafting.editor.json","Npcs.editor.json","Social.editor.json","Guild.editor.json","WorldHud.editor.json","Adventurers.editor.json","Gallery.editor.json","Moderation.editor.json","Progress.editor.json","Finder.editor.json","Notices.editor.json","Windows.editor.json","AccountPrompts.editor.json","ServicePrompts.editor.json","WorldPrompts.editor.json","SocialPrompts.editor.json","AdventurePrompts.editor.json","Housing.editor.json","Mercenaries.editor.json","Projects.editor.json","AuctionHouse.editor.json","Account.editor.json","Inventory.layout.json","Combat.layout.json","Combat.actor-defaults.json"}.Any(n=>
                string.Equals(path,Path.Combine(AppContext.BaseDirectory,n),StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Choose another name to preserve the original layout.");
            layout.Save(path);
            owner.OfferLayout(path);
            documentPath=path;saved=Snapshot();lastBackup="";Status();
            return true;
        }
        private sealed record Design(List<LayoutPart> Nodes,TextMotion Feedback);
        private string Snapshot()=>JsonSerializer.Serialize(new Design(layout.Nodes,layout.Feedback),CombatLayout.Json);
        private Revision Capture()=>new(Snapshot(),canvas.Selected?.Id,canvas.Index,canvas.Others.Select(p=>p.Id).ToArray(),canvas.Preview.State);
        private void Checkpoint()=>PushUndo(Capture());
        private void PushUndo(Revision before)
        {
            undo.Add(before);if(undo.Count>80)undo.RemoveAt(0);
            redo.Clear();
        }
        private void History(List<Revision> from,List<Revision> to)
        {
            if(from.Count==0 || canvas.Clean)return;
            canvas.CancelGesture();
            var revision=from[^1];to.Add(Capture());
            var design=JsonSerializer.Deserialize<Design>(revision.Nodes,CombatLayout.Json)!;
            layout.Nodes=design.Nodes;canvas.Feedback=layout.Feedback=design.Feedback;
            from.RemoveAt(from.Count-1);canvas.Roots=layout.Nodes;
            if(inventory && scenes.SelectedItem as string!=revision.ViewName)scenes.SelectedItem=revision.ViewName;
            canvas.Others.Clear();
            foreach(var p in CombatLayout.Walk(layout.Nodes).Where(p=>revision.Others.Contains(p.Id)))canvas.Others.Add(p);
            canvas.Index=revision.Index;
            canvas.Selected=CombatLayout.Walk(layout.Nodes).FirstOrDefault(p=>p.Id==revision.Selection);
            Refresh(true);
            canvas.Focus();
        }
        private void Status(string? message=null)
        {
            var s=canvas.Preview;
            var flag=Snapshot()!=saved?"   •   Unsaved":"";
            if(message==null && canvas.Preview.Modal && canvas.Warning=="")message=canvas.Clean?"Preview · Click controls to try the flow. Wheel to scroll.":"Edit the window here. Wheel to scroll. Enable Preview to try its buttons.";
            var note=message??(canvas.Warning!=""?canvas.Warning:canvas.Advisory!=""?canvas.Advisory:"Drag to move  ·  Pull a handle to resize  ·  Alt for fine movement");
            var file=documentPath==null?"":Path.GetFileName(documentPath)+"   ·   ";
            status.ToolTip=documentPath??"Original "+ScreenName+" layout";
            status.Text=$"{file}{s.Width} × {s.Height} dp{flag}     {note}";
            undoButton.IsEnabled=!canvas.Clean && undo.Count>0;
            redoButton.IsEnabled=!canvas.Clean && redo.Count>0;
        }
        private void Refresh(bool rebuild)
        {
            canvas.Compose();
            if(rebuild)
            {
                selecting=true;
                var expanded=items.Where(x=>x.Value.IsExpanded).Select(x=>x.Key.Id).ToHashSet();
                tree.Items.Clear();items.Clear();
                void Branch(ItemsControl host,List<LayoutPart> nodes)
                {
                    foreach(var p in nodes)
                    {
                        if(inventory && !canvas.Preview.LayerForView(p))continue;
                        if(inventory && host==tree && (canvas.Preview.Dialog || WindowViews.Service(canvas.Preview.State)) && p.When=="Always")continue;
                        var row=new TreeViewItem{Header=(p.Hidden?"○ ":"")+(p.Locked?"▣ ":"")+p.Name,Tag=p,
                            ToolTip=p.Binding.Length==0?p.Name:p.Binding,
                            IsExpanded=expanded.Contains(p.Id)||p.Id is "stage" or "actions" or "bagViewport" or "skillsFrame" or "bagFrame" or "sheetFrame" or "detailFrame",Padding=new(2,4,2,4)};
                        host.Items.Add(row);items[p]=row;Branch(row,p.Children);
                    }
                }
                Branch(tree,layout.Nodes);selecting=false;
            }
            Select(canvas.Selected);Status();QueueReview();
        }
        private void Select(LayoutPart? part)
        {
            if(canvas.Selected!=part)right.ScrollToTop();
            canvas.Selected=part;
            if(part==null && tree.SelectedItem is TreeViewItem previous)previous.IsSelected=false;
            if(part!=null && items.TryGetValue(part,out var row) && !row.IsSelected)
            {
                selecting=true;
                for(var parent=row.Parent as TreeViewItem;parent!=null;parent=parent.Parent as TreeViewItem)parent.IsExpanded=true;
                row.IsSelected=true;row.BringIntoView();selecting=false;
            }
            foreach(var pair in items)pair.Value.Background=canvas.Others.Contains(pair.Key)?CombatCanvas.Brush("#B0E6ED"):Brushes.Transparent;
            Properties();canvas.InvalidateVisual();
        }
    }
}

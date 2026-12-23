using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private Button checkStatus=null!,recoveryStatus=null!;
        private readonly List<Window> palettes=[];
        private static Button Tool(Button button,string glyph,string label="")
        {
            var icon=new TextBlock{FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=15,Text=glyph,VerticalAlignment=VerticalAlignment.Center};
            var content=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(icon);
            if(label!="")content.Children.Add(new TextBlock{Text=label,Margin=new(6,0,0,0),VerticalAlignment=VerticalAlignment.Center});
            button.Content=content;button.Background=Brushes.Transparent;button.Foreground=CombatCanvas.Brush("#153D4D");
            button.BorderThickness=new(0);button.Height=30;button.Padding=new(7,3,7,3);
            System.Windows.Automation.AutomationProperties.SetName(button,label!=""?label:button.ToolTip?.ToString()??"");
            return button;
        }
        private static FrameworkElement Divider()=>new Border{Width=1,Background=CombatCanvas.Brush("#CBDADD"),Height=20,Margin=new(5,0,5,0)};
        private Button Flyout(string title,string icon,Panel content,bool movable=false,bool upwards=false)
        {
            var button=new Button{Margin=new(2),ToolTip=title,Tag=content};
            Tool(button,icon,title+" ▾");
            var panel=new DockPanel{Margin=new(8)};
            var frame=new Border{Child=panel,BorderThickness=new(1),BorderBrush=CombatCanvas.Brush("#A6BECA"),Background=Brushes.White};
            var popup=new Popup{PlacementTarget=button,Placement=upwards?PlacementMode.Top:PlacementMode.Bottom,
                StaysOpen=false,AllowsTransparency=true,Child=frame,PopupAnimation=PopupAnimation.Fade};
            Window? palette=null;
            button.Click+=(_,_)=>{if(palette!=null){palette.Activate();return;}popup.IsOpen=!popup.IsOpen;};
            button.Unloaded+=(_,_)=>popup.IsOpen=false;
            button.IsEnabledChanged+=(_,_)=>{content.IsEnabled=button.IsEnabled;if(!button.IsEnabled)popup.IsOpen=false;};
            if(movable){
                var pin=Tool(Btn("Float","Open as a movable tool window.",()=>{
                    popup.IsOpen=false;
                    panel.Children.Remove(content);
                    var host=new Border{Child=content,Padding=new(5)};
                    palette=new Window{Title=title,Owner=owner.IsLoaded?owner:null,ShowInTaskbar=false,WindowStyle=WindowStyle.ToolWindow,
                        SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,Content=host,Background=Brushes.White};
                    palettes.Add(palette);
                    palette.Closed+=(_,_)=>{
                        host.Child=null;palettes.Remove(palette!);panel.Children.Add(content);palette=null;
                    };
                    if(owner.IsVisible)palette.Show();
                }),"\uE8A7","Float");
                DockAt(panel,pin,Dock.Top);
            }
            panel.Children.Add(content);
            content.AddHandler(System.Windows.Controls.Button.ClickEvent,new RoutedEventHandler((_,e)=>{
                if(e.OriginalSource is Button)popup.IsOpen=false;
            }),true);
            return button;
        }
        private void ClosePalettes(){foreach(var window in palettes.ToList())window.Close();}
        private WrapPanel MainTools()
        {
            var files=new StackPanel{Width=195};
            void FileItem(string name,string glyph,string tip,Action click){
                var button=Tool(Btn(name,tip,()=>Run(click)),glyph,name);button.HorizontalContentAlignment=HorizontalAlignment.Left;
                files.Children.Add(button);
            }
            FileItem("Open JSON…","\uE8E5","Open a layout (Ctrl+O).",Open);
            FileItem("Export JSON…","\uE792","Save a copy (Ctrl+Shift+S).",()=>Save());
            if(inventory && !skills && !quests && !crafting && !npcs && !social && !guild && !worldHud && !accountUi && !sheetUi)FileItem("Android 618 copy…","\uE74E","Combine supported Inventory and Character layers. New tabs and dialogs are editor-only.",ExportPair);
            FileItem("Original","\uE777","Open the bundled layout.",()=>{if(CanLeave())Load(baseline);});
            FileItem("Recovery…","\uE81C","Reopen an autosave.",Recovery);
            var options=new StackPanel{Width=190};
            options.Children.Add(Tick("Snap",true,"Snap to 4 dp. Hold Alt to bypass.",v=>canvas.Snap=v));
            options.Children.Add(Tick("Guides",true,"Snap to edges and centres.",v=>canvas.Guides=v));
            options.Children.Add(Tool(Btn("Select area","Shift+drag selects several layers.",()=>{
                if(canvas.Clean)return;
                canvas.CancelGesture();canvas.AreaTool=true;canvas.Focus();Status("Drag a selection rectangle. Esc cancels.");
            }),"\uE8B3","Select area"));
            var bar=Row(Flyout("File","\uE8E5",files),Tool(Btn("Save","Save (Ctrl+S).",()=>Run(()=>Save(false))),"\uE74E"),Divider(),
                Tool(undoButton,"\uE7A7"),Tool(redoButton,"\uE7A6"),EditMenu(),devices,
                Tool(Btn("Rotate","Rotate the device.",()=>{landscape=!landscape;ApplySize();}),"\uE7AD"),
                Options(["Fit","50%","75%","100%","150%","200%"],0,"Magnify the preview.",i=>{
                    zoom=new double[]{0,.5,.75,1,1.5,2}[i];Fit();}),
                Flyout("Tools","\uE713",options),Tick("Preview",false,"Try the layout without editing it.",PreviewMode),
                Tool(Btn("Compare","Compare phone and tablet previews and review layout issues.",()=>Run(Compare)),"\uE8A9","Compare"));
            if(!inventory)SetupPlayer(bar);
            bar.Background=CombatCanvas.Brush("#E7F0F3");bar.Margin=new(0,0,0,2);
            return bar;
        }
        private WrapPanel PreviewTools()
        {
            string[] counts=["1","2","3","4","5"];
            var settings=Row(Label("Non-combat pet",true),Options(CombatPets.Cosmetics,1,"Equipped cosmetic pet.",i=>Sim(canvas.Preview with{Cosmetic=i})),
                Tick("Class pets",true,"Show companions for pet classes.",v=>Sim(canvas.Preview with{ClassPets=v})),
                Tick("Party pets",false,"Equip teammates with pets.",v=>Sim(canvas.Preview with{PartyPets=v})),
                Label("Effects and loadout",true),
                Tick("Ready",false,"Clear sample cooldowns.",v=>Sim(canvas.Preview with{Ready=v})),
                Tick("Buffs",true,"Show beneficial effects.",v=>Sim(canvas.Preview with{Buffs=v})),
                Tick("Debuffs",true,"Show harmful effects.",v=>Sim(canvas.Preview with{Debuffs=v})),
                Tick("Low HP",false,"Start at 14% HP.",v=>Sim(canvas.Preview with{Low=v})),
                Tick("Swap 1/2",false,"Swap the first two slots.",v=>Sim(canvas.Preview with{Alternate=v})),
                Tick("Staff",false,"Enable the staff report preview.",StaffView),
                Label("Device and text",true),
                Options(["Top 6 dp","Top 24 dp","Top 40 dp","Top 48 dp"],1,"Top system or camera inset.",i=>Sim(canvas.Preview with{Safe=new[]{6,24,40,48}[i]})),
                Options(["Text 100%","Text 115%","Text 130%"],0,"Accessibility scaling.",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
            settings.Width=236;settings.Margin=new(5);
            foreach(var label in settings.Children.OfType<TextBlock>())label.Width=222;
            var row=Row(Label("Party"),Options(counts,2,"Party size.",i=>Sim(canvas.Preview with{Party=i+1})),
                Label("Enemies"),Options(counts,1,"Enemy count.",i=>Sim(canvas.Preview with{Enemies=i+1})),
                scenes,Options(CombatData.Classes.Select(c=>c.Name).ToArray(),0,"Active class.",i=>Sim(canvas.Preview with{ClassIndex=i})),
                Flyout("Options","\uE9E9",settings,true),
                Tick("Animate",false,"Loop sample timers and combat text.",v=>{canvas.Preview=canvas.Preview with{Animate=v};Motion();Refresh(false);}),
                Tool(Btn("Combat text","Style the scrolling numbers.",()=>Run(TextSettings)),"\uE8D2","Combat text"));
            row.Margin=new(0,0,0,4);return row;
        }
        private WrapPanel Insertion(bool inside)
        {
            var cells=new WrapPanel{Width=246,Margin=new(5)};
            void Item(string name,string icon,string tip,Action click){
                var b=Tool(Btn(name,tip,()=>Run(click)),icon,name);
                b.Tag=name;b.Width=119;b.HorizontalContentAlignment=HorizontalAlignment.Left;
                cells.Children.Add(b);
            }
            Item("Panel","\uE739","Add a window.",()=>{if(inside)Add("Panel","",true);else DrawWindow();});
            Item("Text","\uE8D2","Add a label.",()=>Add("Text","",inside));
            Item("Bar","\uE9D9","Add a meter and value.",()=>Add("Bar","",inside));
            Item("Button","\uE8FB","Add a bound action.",()=>Add("Button","",inside));
            Item("Image","\uEB9F","Insert an image file.",()=>Graphic(false,false,inside));
            Item("Icon","\uE91B","Choose a game icon.",()=>Graphic(true,false,inside));
            if(!inventory){
            Item("Buff","\uE898","Add a timed buff.",()=>Add("Buff","",inside));
            Item("Debuff","\uE896","Add a timed debuff.",()=>Add("Debuff","",inside));
            Item("Pet","\uE734","Insert a cosmetic pet.",()=>Add("Pet","",inside));
            Item("Class pet","\uE77B","Insert a class pet and its bars.",()=>Add("Class pet","",inside));
            }
            var button=Flyout(inside?"Insert inside":"Add element","\uE710",cells,!inside,true);
            var row=Row(button);
            if(!inside){
                button.Width=178;button.Background=CombatCanvas.Brush("#D7F1EA");
                row.Children.Add(Tool(Btn("Components","Save or insert a component.",Templates),"\uE8A5","Components"));
            }
            return row;
        }
        private void SetupFooter()
        {
            SetupReview();
            checkStatus=Btn("Checks","Review the current scene and compare devices.",()=>Run(Compare));
            recoveryStatus=Btn("Recovery","Browse automatic recovery copies.",()=>Run(Recovery));
            var footer=new DockPanel();
            DockAt(footer,checkStatus,Dock.Right);DockAt(footer,recoveryStatus,Dock.Right);
            status.TextTrimming=TextTrimming.CharacterEllipsis;footer.Children.Add(status);
            DockAt(View,footer,Dock.Bottom);
            View.Unloaded+=(_,_)=>{ClosePalettes();comparison?.Close();};
            View.Loaded+=(_,_)=>{RecoveryLabel();QueueReview();};
        }
    }
}

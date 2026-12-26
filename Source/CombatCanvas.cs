using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas : FrameworkElement
{
    internal record Instance(LayoutPart Part,Rect Parent,Rect Box,int Index,string Side,double Alpha,Instance? Container=null,Rect? Clip=null)
    {
        internal string State {get;init;}="Normal";
        internal LayerStyle? Style {get;init;}
        internal double Extent {get;init;}=Part.ScrollHeight;
    }
    internal CombatPreview Preview = new();
    internal List<LayoutPart> Roots = [];
    internal Dictionary<string,ImageSource> Art = [];
    internal LayoutPart? Selected;
    internal int Index;
    internal bool Snap=true;
    internal bool Clean;
    internal readonly List<Instance> VisibleParts=[];
    internal Instance? Current => VisibleParts.LastOrDefault(v=>v.Part==Selected && v.Index==Index)
        ?? VisibleParts.LastOrDefault(v=>v.Part==Selected);
    internal Action<LayoutPart>? Pick;
    internal Func<Action>? BeginDrag;
    private Action? finishDrag;
    private (double X,double Y,double W,double H) original;
    internal void CancelGesture()
    {
        chatDrag=null;ClearSkillDrag();ClearBankGesture();
        ClearGesture();DrawPanel=null;
        drawing=null;
        if(moved && drag is {Part:var p}) (p.X,p.Y,p.W,p.H)=original;
        finishDrag=null;
        if(IsMouseCaptured) ReleaseMouseCapture();
        Cursor=Cursors.Arrow;
        InvalidateVisual();
    }
    internal Action? Refresh;
    internal double Scale=1;
    private Instance? drag;
    private Point origin;
    private int handle;
    private bool moved;
    internal string Warning="";
    internal string Advisory="";
    internal Action<Rect>? DrawPanel;
    private Rect? drawing;
    internal static readonly string[] Names=["Rowan","Mira","Alden","Tess","Jory"];
    internal static readonly string[] Opponents=["Bone Warlord","Bone Soldier","Grey Wolf","Grave Guard","Ash Wolf"];
    private static readonly int[] Hp=[84,56,97,68,74];
    private static readonly int[] Foe=[63,88,46,75,91];
    internal static SolidColorBrush Brush(string value) => new((Color)ColorConverter.ConvertFromString(value));
    internal readonly Dictionary<int,int> BagMoves=[];
    internal InventorySample? Bag;
    // Match HousingLayout.slot on Android. The viewport clips the grid independently
    // of its row pitch, including when a user makes one panel taller in the editor.
    private bool HousingSlots(LayoutPart p) =>
        p.Binding is ("ui.vault" or "ui.bag" or "ui.chests") &&
        Preview.State is ("Shared Storage" or "Wardrobe" or "Weapons Rack" or "Jewelry Stand");

    private double? GridHeight(LayoutPart p,Rect box) =>
        HousingSlots(p) && p.Binding!="ui.chests" ? ((p.Children.Count+3)/4)*box.Width/4 : null;

    internal Rect ChildBounds(Instance v)=>new(v.Box.X,v.Box.Y-Offset(v),v.Box.Width,
        GridHeight(v.Part,v.Box) ?? Math.Max(v.Box.Height,v.Extent));
    internal void Compose()
    {
        string band=LayoutFrame.Band(Preview);
        Bag=Preview.Inventory?new(Preview,BagMoves):null;
        if(Authoring)foreach(var part in CombatLayout.Walk(Roots))part.Editing=band;
        Width=Preview.Width; Height=Preview.Height;Advisory="";
        ClipToBounds=true; VisibleParts.Clear(); Warning="";
        var screen=new Rect(0,0,Width,Height);
        void Add(List<LayoutPart> nodes, Rect bounds, int index, string side,double opacity,Instance? container=null,Rect? clip=null)
        {
            double cursor=bounds.Top;
            foreach(var p in nodes)
            {
                if(p.Hidden || p.Frame(band).Hide || !(Fight!=null?VisibleInFight(p,index):(Preview.ShowsPart(p,index)||TutorialState!=null&&p.When=="Buffs")) || !Available(p,container))continue;
                if(Bag!=null?!Bag.Show(p,index,side):!ActorVisible(p,index))continue;
                int count=Preview.Training?1:p.Repeat switch{"party"=>Preview.Party,"enemy"=>Preview.Enemies,"slots"=>Bag?.Capacity??0,"bags"=>4,_=>1};
                for(int i=0;i<count;i++)
                {
                    bool stacked=Bag!=null && container?.Part.Flow=="stack";
                    var parent=p.Repeat==""?bounds:Bag!=null?Bag.Cell(bounds,p.Repeat=="bags",i):Preview.Slot(bounds,p.Repeat=="party",i);
                    if(stacked){parent.Y=cursor;parent.Height=container!.Box.Height;}
                    if(p.Safe)parent=new Rect(parent.X,parent.Y+Preview.Safe,parent.Width,Math.Max(1,parent.Height-Preview.Safe));
                    if(Preview.World is {} world){
                        parent.Y+=world.QuestShift(p,parent,band,container);
                        if(container==null)parent.Y+=world.DockOffset(p.Binding,screen,band,Roots);
                    }
                    var box=stacked?Bag!.StackBox(p,parent,band):p.Frame(band).Bounds(parent);
                    if(container!=null && HousingSlots(container.Part)){
                        if(container.Part.Binding=="ui.chests"){
                            var sideLength=Math.Min(box.Width,box.Height);
                            box=new Rect(box.X+(box.Width-sideLength)/2,box.Y+(box.Height-sideLength)/2,sideLength,sideLength);
                        } else box.Height=box.Width;
                    }
                    if(Preview.World is {} hud){
                        if(p.Binding=="hud.mapFocus")
                            box=WorldHudPreview.MapFocus(box,parent,band,Roots);
                        if(p.Binding=="hud.party")
                            box=hud.FitRoster(box,parent,band,Roots);
                        box=hud.Fit(p,box,parent,band,container,VisibleParts);
                        box=hud.WindowBounds(p,box,parent,band,container,VisibleParts,Clean);
                    }
                    if(Preview.Guild is {} guild && p.Binding=="guild.progress")box.Width*=guild.Progress;
                    if(Preview.Social?.Fraction(p.Binding) is double fill)box.Width*=fill;
                    if(stacked)cursor=box.Bottom;
                    if(Bag==null)ActorFrame(p,index,band,ref parent,ref box,container);
                    if(Bag==null && p.Repeat!="" && box.Height<84)Advisory="Crowded actor rows. Try fewer fighters or rotate the preview.";
                    if(p.Id=="row" && box.Width/8 < 40 && Advisory=="")Advisory="Narrow action buttons. Check labels at 100% zoom.";
                    var row=p.Repeat==""?index:i;
                    var group=p.Repeat==""?side:p.Repeat;
                    int slot=CombatBindings.Slot(p.Binding);
                    bool unavailable=Live && slot>=0 && p.Binding=="action."+slot && p.MenuAction=="" && !CanUse(slot);
                    var state=ResolveState(p,row,container,unavailable);
                    var style=StateStyle(p,state);
                    if(Bag!=null && !(Preview.Skills!=null && style!=null))style=Bag.Style(p,row,style);
                    if(Preview.Skills!=null && state=="Pressed" && p.Kind is "Panel" or "Text" && p.Binding.StartsWith("skill.") && !p.States.ContainsKey("Pressed"))
                        style=(style??LayerStyle.From(p)) with{Line=2,Stroke="#FFE4A9",Fill="#684A26"};
                    double alpha=opacity*(style?.Opacity??p.Opacity)*(unavailable && style==null?.64:1);
                    if(Fight is {} fight && p.Repeat!=""){
                        var u=p.Repeat=="party"?fight.Team[row]:fight.Foes[row];
                        alpha*=!u.Alive?.36:fight.Tick-u.LastHit<3?.7:1;
                    }
                    var v=new Instance(p,parent,box,row,group,alpha,container,clip){State=state,Style=style,Extent=GridHeight(p,box)??Preview.World?.QuestExtent(p,box,band)??Bag?.Extent(p,box,band)??p.ScrollHeight};
                    VisibleParts.Add(v);
                    if(Warning=="" && clip==null && !screen.Contains(box)) Warning=p.Name+" extends outside the screen.";
                    Rect? next=clip;
                    if(p.ScrollHeight>0 || HousingSlots(p))
                    {
                        next=clip is Rect c?Rect.Intersect(c,box):box;
                        box=ChildBounds(v);
                    }
                    Add(p.Children,box,row,group,v.Alpha,v,next);
                }
            }
        }
        Add(Roots,screen,0,"",1);
        if(Clean && Preview.Guild?.Bank.Inspecting==true)Add(GuildBankPreview.Details.Value,screen,0,"",1);
        InvalidateVisual();
    }

    private static readonly Lazy<ImageSource> DiscardIcon=new(()=>{
        var file=System.IO.Path.Combine(AppContext.BaseDirectory,"discard_item.webp");
        var frame=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(file));
        var image=new System.Windows.Media.Imaging.CroppedBitmap(frame,new Int32Rect(224,224,576,576));
        image.Freeze();
        return image;
    });

    private void Paint(DrawingContext dc,Instance v)
    {
        var p=v.Part; var b=v.Box;
        if(v.Container?.Part.Id.StartsWith("equipment")==true && (p.Id.StartsWith("eqIcon")||p.Id.StartsWith("gearArt"))){
            double side=Math.Min(b.Width,b.Height);
            b=new Rect(b.X+(b.Width-side)/2,b.Y+(b.Height-side)/2,side,side);
        }
        var style=v.Style??LayerStyle.From(p);
        if(Preview.Training && v.Style==null){
            if(p.Id=="encounter")style=style with{Ink="#FF7065"};
            if(p.Id=="network")style=style with{Ink="#FFE08B"};
        }
        dc.PushOpacity(v.Alpha);
        bool health=p.Id is "partyHp" or "enemyHp" or "partyPetHealth" && p.Kind=="Meter";
        if(health)b.Inflate(-Math.Min(1.5,b.Width*.25),-Math.Min(1.5,b.Height*.25));
        dc.DrawRoundedRectangle(WebsiteTheme.Fill(Brush(style.Fill).Color),null,b,style.Radius,style.Radius);
        if(Preview.World is {} world && p.Kind=="Panel")DrawHudControl(dc,world,p,b,style.Ink);
        else if(Preview.Guild is {} guild && p.Binding is "guild.vaultGrid" or "guild.bagGrid")guild.DrawGrid(dc,b,Art,p.Binding=="guild.vaultGrid");
        else if(Preview.Training && p.Id=="enemyActor" && p.Art=="skeleton_warlord")DrawTrainingDummy(dc,b);
        else if(p.Id=="target" && p.Text=="⊕"){
            var center=new Point(b.X+b.Width/2,b.Y+b.Height/2);
            foreach(var pen in new[]{new Pen(Brush("#302015"),4),new Pen(Brush(style.Ink),2)}){
                dc.DrawEllipse(null,pen,center,8,8);
                for(int i=0;i<4;i++){
                    dc.PushTransform(new RotateTransform(90*i,center.X,center.Y));
                    dc.DrawLine(pen,new Point(center.X+8,center.Y),new Point(center.X+14,center.Y));dc.Pop();
                }
                dc.DrawEllipse(null,pen,center,3,3);
            }
        }
        else if(p.Kind=="Text" && p.Binding is "party.cast" or "enemy.cast")DrawCast(dc,v,style);
        else if(p.Kind=="Image")
        {
            var key=Picture(v);
            if(Art.TryGetValue(key,out var image))
            {
                var ratio=p.Fit=="Crop"?Math.Max(b.Width/image.Width,b.Height/image.Height):Math.Min(b.Width/image.Width,b.Height/image.Height);
                var w=image.Width*ratio;var h=image.Height*ratio;
                dc.PushClip(new RectangleGeometry(b,style.Radius,style.Radius));
                if(p.Binding=="enemy.visual" && Preview.State=="Boss" && v.Index==0)
                {w*=1.75;h*=1.75;}
                bool flip=Mirror(v);
                if(flip)dc.PushTransform(new ScaleTransform(-1,1,b.X+b.Width/2,0));
                double top=p.Binding.EndsWith(".classPet.sprite")?b.Bottom-h:b.Y+(b.Height-h)/2;
                var destination=p.Fit=="Stretch"?b:new Rect(b.X+(b.Width-w)/2,top,w,h);
                if(p.Id=="focusFace" && key.StartsWith("player") && p.Fit=="Crop")
                    destination=new Rect(b.X-b.Width*.8,b.Y,b.Width*1.8,b.Height*1.8);
                dc.DrawImage(image,destination);
                if(flip)dc.Pop();
                dc.Pop();
            }
        }
        else if(p.Kind=="Meter")
        {
            var ratio=Ratio(v);
            dc.DrawRoundedRectangle(Brush(v.Style==null && p.Binding.EndsWith(".health") && ratio<=.25?"#FF3A34":style.Ink),null,
                new Rect(b.X,b.Y,b.Width*ratio,b.Height),style.Radius,style.Radius);
            if(health)for(int i=1;i<=3;i++){
                var x=b.X+b.Width*i/4;
                dc.DrawLine(new Pen(Brush("#5AFFFFFF"),.7),new(x,b.Top+1),new(x,b.Bottom-1));
            }
        }
        else if(Preview.World is {} sample && p.Binding.StartsWith("hud.questDetail.")){
            var lines=sample.Detail(RecipePreview.Index(p.Binding));
            dc.PushClip(new RectangleGeometry(b));
            for(int i=0;i<lines.Length;i++){
                var line=b.Height/lines.Length;
                HudText(dc,lines[i],new Rect(b.X,b.Y+line*i,b.Width,line),FontSizeFor(v),style.Ink,true);
            }
            dc.Pop();
        }
        else if(p.Kind=="Text" && p.Text.Length>0)
        {
            double size=FontSizeFor(v);
            var caption=p.Id=="sheetTitle" && p.Text.Contains("{value}") ? p.Text.Replace("{value}","Rowan") : Caption(v);
            var textBounds=b;
            if(p.Binding is "item.discard" or "ui.discardGear" || p.Id is "discardPromptButton1" or "permanentPromptButton1"){
                var side=Math.Min(22,Math.Min(b.Width*.28,b.Height-4));
                if(side>0){
                    dc.DrawImage(DiscardIcon.Value,new Rect(b.Left+5,b.Y+(b.Height-side)/2,side,side));
                    b=new Rect(b.Left+side+9,b.Top,Math.Max(1,b.Width-side-14),b.Height);
                }
            }
            if(p.Binding.StartsWith("account.field."))b=AccountField(dc,p,b);
            bool multiline=InventoryWrap(p) || p.Binding is "ui.passage" or "ui.noStories" || p.Id is "reward_speech" or "guide_speech" || p.Id is "arena_help" or "arena_line" || p.Binding is "security.Help" or "security.Required" or "security.Instructions" or "security.QrFallback" or "security.Hint";
            bool fit=!multiline && FitText(v);
            var formatted=new FormattedText(caption,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,p.Bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
                size,Brush(style.Ink),VisualTreeHelper.GetDpi(this).PixelsPerDip)
            { MaxTextWidth=b.Width,TextAlignment=p.Align=="Left" || p.Binding=="server.rewards"?TextAlignment.Left:p.Align=="Right"?TextAlignment.Right:TextAlignment.Center,
              MaxLineCount=multiline?Math.Max(1,(int)Math.Round(b.Height/(size*1.27))):p.Text.Contains("{result}")||p.Text.Contains('\n')?10:1,Trimming=TextTrimming.CharacterEllipsis };
            if(fit)
            {
                var measure=new FormattedText(caption,CultureInfo.CurrentCulture,FlowDirection.LeftToRight, 
                    new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,p.Bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),
                    size,Brush(style.Ink),1);
                double factor=Math.Min(1,Math.Min(b.Width/Math.Max(1,measure.Width),b.Height/Math.Max(1,measure.Height)));
                if(p.Binding is "hud.player.name" or "hud.player.class" or "hud.player.healthText"){
                    // Leave room for pixel rounding on long names. Keep a readable minimum size.
                    if(measure.Width>b.Width*.96)factor*=.96;
                    factor=Math.Max(.75,factor);
                }
                formatted.SetFontSize(Math.Max(1,size*factor*(CombatPets.IsPet(p.Binding)?.94:Preview.Skills!=null && measure.Width>b.Width*.94?.95:1)));
            }
            dc.PushClip(new RectangleGeometry(b));
            dc.DrawText(formatted,new Point(b.X,b.Y+(b.Height-formatted.Height)/2));dc.Pop();
            b=textBounds;
        }
        if(style.Line>0)dc.DrawRoundedRectangle(null,new Pen(WebsiteTheme.Rim(Brush(style.Stroke).Color),style.Line),b,style.Radius,style.Radius);
        dc.Pop();
    }
    private static Point[] Corners(Rect b)=>[b.TopLeft,b.TopRight,b.BottomRight,b.BottomLeft,
        new(b.Left+b.Width/2,b.Top),new(b.Right,b.Top+b.Height/2),new(b.Left+b.Width/2,b.Bottom),new(b.Left,b.Top+b.Height/2)];
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brush("#10161E"),null,new Rect(RenderSize));
        if(Preview.World is {} hud)DrawHudScene(dc,hud);
        bool numbersDrawn=false;
        foreach(var v in VisibleParts)
        {
            if(!numbersDrawn && (v.Part.Menu || v.Part.Id is "header" or "actions")){
                if(Fight==null)PaintFeedback(dc);else FightFeedback(dc);
                numbersDrawn=true;
            }
            if(v.Clip is Rect clip)
            {
                if(!clip.IntersectsWith(v.Box))continue;
                dc.PushClip(new RectangleGeometry(clip));
            }
            // Match InventoryIconStandard. Keep artwork and captions inside the semantic frame.
            var cell=v.Container;
            while(cell!=null && cell.Part.Repeat=="")cell=cell.Container;
            bool framed=cell!=null && cell.Part.Repeat is "slots" or "bags";
            if(framed){
                var outline=cell!.Style??LayerStyle.From(cell.Part);
                var inside=cell.Box;
                double inset=Math.Min(outline.Line/2,Math.Min(inside.Width,inside.Height)/2);
                inside.Inflate(-inset,-inset);
                double radius=Math.Max(0,outline.Radius-inset);
                dc.PushClip(new RectangleGeometry(inside,radius,radius));
            }
            // The stage clips its intentionally oversized background inside the gold rim.
            if(v.Part.Id=="sheetScene" && v.Container is {Part.Id:"sheetStage"} stage){
                var rim=stage.Style??LayerStyle.From(stage.Part);
                var inside=stage.Box;
                var inset=Math.Min(rim.Line,Math.Min(inside.Width,inside.Height)/2);
                inside.Inflate(-inset,-inset);
                double radius=Math.Max(0,rim.Radius-inset);
                dc.PushClip(new RectangleGeometry(inside,radius,radius));
                Paint(dc,v);
                dc.Pop();
            }else Paint(dc,v);
            if(v.Part.Binding=="skill.links" && Preview.Skills is {} skills)DrawLinks(dc,v,skills);
            if(framed)dc.Pop();
            if(Fight!=null)FightOverlay(dc,v);
            if(v.Clip!=null)dc.Pop();
        }
        if(!numbersDrawn){if(Fight==null)PaintFeedback(dc);else FightFeedback(dc);}
        PaintSelection(dc);
        foreach(var v in VisibleParts.Where(v=>v.Extent>v.Box.Height && ActiveWindow(v)))
        {
            var b=v.Box;double k=b.Height/v.Extent;
            dc.DrawRoundedRectangle(Brush("#B2D9B872"),null,new Rect(b.Right-3,b.Top+Offset(v)*k,3,b.Height*k),1,1);
        }
        PaintSkillDrag(dc);PaintBankGesture(dc);
        if(drawing is {} box)
            dc.DrawRectangle(Brush("#661A9393"),new Pen(Brush("#3DF2F0"),1.5/Scale),box);
        if(Clean || Current is not {} active)return;
        var pen=new Pen(Brush("#3DF2F0"),1.5/Scale);
        foreach(var v in VisibleParts.Where(x=>x.Part==Selected))
        {
            if(v.Clip is Rect clip)dc.PushClip(new RectangleGeometry(clip));
            dc.DrawRectangle(null,v==active?pen:new Pen(Brush("#973DF2F0"),1/Scale),v.Box);
            if(v.Clip!=null)dc.Pop();
        }
        if(!active.Part.Locked && Others.Count==0)
            foreach(var point in Corners(active.Box).Where(pt=>Contains(active,pt)))dc.DrawEllipse(Brush("#11232C"),pen,point,3.6/Scale,3.6/Scale);
    }
    private int Handle(Point point) => Others.Count==0 && Current is {Part.Locked:false} v && (v.Clip==null || v.Clip.Value.Contains(point)) ?
        Array.FindIndex(Corners(v.Box),corner=>(point-corner).Length<6/Scale):-1;
    private bool ActiveWindow(Instance v){
        if(!Preview.Dialog)return true;
        while(v.Container!=null)v=v.Container;
        return v.Part.When==Preview.State;
    }
    internal Instance? At(Point point)=> VisibleParts.LastOrDefault(v=>!v.Part.Locked && ActiveWindow(v) && Contains(v,point));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if(Clean)
        {
            Focus();
            if(Preview.World is {Menu:>0} && !VisibleParts.Any(v=>v.Part.Binding=="hud.menu" && Contains(v,e.GetPosition(this)))){
                Activate?.Invoke("hud.dismiss");e.Handled=true;return;
            }
            if(ActionAt(e.GetPosition(this)) is string key){
                if(StartChatDrag(key,e.GetPosition(this))){
                    if(!CaptureMouse())chatDrag=null;
                    e.Handled=true;return;
                }
                BeginSkillDrag(key,e.GetPosition(this));BeginBankGesture(key,e.GetPosition(this));Press(key);
                if(!CaptureMouse()){ClearSkillDrag();ClearBankGesture();Press(null);}
                e.Handled=true;
            }
            return;
        }
        Focus(); origin=e.GetPosition(this);
        if(DrawPanel!=null)
        {
            drawing=new Rect(origin,origin); CaptureMouse(); e.Handled=true; return;
        }
        append=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var hit=At(origin);
        handle=append?-1:Handle(origin);
        if(AreaTool || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || hit==null && handle<0)
        {
            marquee=new Rect(origin,origin);CaptureMouse();e.Handled=true;return;
        }
        pendingToggle=append?hit?.Part:null;
        var prior=Current;
        drag=handle>=0 || (append && prior is {Part.Locked:false} && Contains(prior,origin))?prior:hit;
        if(drag==null)return;
        if(!append && !Chosen(drag.Part)){Index=drag.Index;Pick?.Invoke(drag.Part);}
        moved=false;CaptureMouse();e.Handled=true;
    }
    internal static Rect DragBounds(Instance start, Vector change, int handle, bool snap)
    {
        var p=start.Part;var b=start.Box;
        double Step(double n)=>snap?Math.Round(n/4)*4:Math.Round(n,2);
        double dx=Step(change.X),dy=Step(change.Y);
        if(handle<0)return new(b.X+dx,b.Y+dy,b.Width,b.Height);
        bool left=handle is 0 or 3 or 7, top=handle is 0 or 1 or 4;
        double w=Math.Clamp(b.Width+(left?-dx:handle is 4 or 6?0:dx),p.MinW,p.MaxW);
        double h=Math.Clamp(b.Height+(top?-dy:handle is 5 or 7?0:dy),p.MinH,p.MaxH);
        if(p.LockAspect)
        {
            double lo=Math.Max(p.MinW/b.Width,p.MinH/b.Height);
            double hi=Math.Min(p.MaxW/b.Width,p.MaxH/b.Height);
            double ratio=Math.Clamp(Math.Abs(w/b.Width-1)>=Math.Abs(h/b.Height-1)?w/b.Width:h/b.Height,lo,hi);
            w=b.Width*ratio;h=b.Height*ratio;
        }
        return new(left?b.Right-w:handle is 4 or 6?b.X+(b.Width-w)/2:b.X,
            top?b.Bottom-h:handle is 5 or 7?b.Y+(b.Height-h)/2:b.Y,w,h);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(Clean){
            if(IsMouseCaptured && MoveChat(e.GetPosition(this))){e.Handled=true;return;}
            if(IsMouseCaptured && (MoveBankGesture(e.GetPosition(this)) || MoveSkillDrag(e.GetPosition(this)))){e.Handled=true;return;}
            Cursor=ActionAt(e.GetPosition(this)) switch{"hud.move"=>Cursors.SizeAll,"hud.resize"=>Cursors.SizeNWSE,null=>Cursors.Arrow,_=>Cursors.Hand};return;
        }
        var pt=e.GetPosition(this);
        if(marquee!=null || AreaTool)
        {
            Cursor=Cursors.Cross;
            if(marquee!=null){marquee=new Rect(origin,pt);InvalidateVisual();}
            return;
        }
        if(DrawPanel!=null)
        {
            Cursor=Cursors.Cross;
            if(drawing!=null){drawing=new Rect(origin,new Point(Math.Clamp(pt.X,0,Width),Math.Clamp(pt.Y,0,Height)));InvalidateVisual();}
            return;
        }
        if(!IsMouseCaptured || drag==null)
        {
            Cursor=Handle(pt) switch{0 or 2=>Cursors.SizeNWSE,1 or 3=>Cursors.SizeNESW,4 or 6=>Cursors.SizeNS,
                5 or 7=>Cursors.SizeWE,_=>At(pt)==null?Cursors.Arrow:Cursors.SizeAll};
            return;
        }
        if(!moved && (pt-origin).Length*Scale<2)return;
        if(!moved)
        {
            var p=drag.Part;
            if(!Chosen(p)){Index=drag.Index;Pick?.Invoke(p);}
            pendingToggle=null;
            foreach(var other in Selection.Where(q=>q!=p && !q.Locked))companions.Add((other,other.X,other.Y));
            original=(p.X,p.Y,p.W,p.H);
            finishDrag=BeginDrag?.Invoke();
            moved=true;
        }
        var rect=DragBounds(drag,pt-origin,handle,Snap && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        if(Guides && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && !(handle>=0 && drag.Part.LockAspect))
            rect=SnapToParts(drag,rect,handle);
        else guideX=guideY=null;
        foreach(var (p,x,y) in companions){p.X=x+rect.X-drag.Box.X;p.Y=y+rect.Y-drag.Box.Y;}
        if(Preview.World is {} hud)rect=hud.SavedBounds(drag,rect,LayoutFrame.Band(Preview));
        drag.Part.Place(drag.Parent,rect,handle>=0);
        Compose();
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
        if(MoveChat(e.GetPosition(this))){chatDrag=null;ReleaseMouseCapture();e.Handled=true;return;}
        if(EndBankGesture(e.GetPosition(this))){e.Handled=true;return;}
        if(EndSkillDrag(e.GetPosition(this))){
            if(IsMouseCaptured)ReleaseMouseCapture();
            e.Handled=true;return;
        }
        if(pressed!=null){
            var key=pressed;
            ReleaseMouseCapture();Press(null);
            if(ActionAt(e.GetPosition(this))==key)Activate?.Invoke(key);
            e.Handled=true;return;
        }
        var toggle=pendingToggle;var area=marquee;
        var box=drawing;var create=DrawPanel;
        DrawPanel=null;
        if(IsMouseCaptured)ReleaseMouseCapture();
        if(box.HasValue)create?.Invoke(box.Value);
        else if(area is Rect select)FinishArea(select);
        else if(toggle!=null)Toggle(toggle);
    }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        chatDrag=null;ClearSkillDrag();ClearBankGesture();
        if(pressed!=null)Press(null);
        companions.Clear();pendingToggle=null;marquee=null;AreaTool=false;guideX=guideY=null;
        drawing=null;InvalidateVisual();drag=null;
        if(moved)
        {
            finishDrag?.Invoke();
            finishDrag=null;
            Refresh?.Invoke();
        }
        moved=false;
    }
}

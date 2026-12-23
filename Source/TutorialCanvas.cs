using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace IRLMMO.GameEditor;

internal sealed partial class TutorialWorkspace
{
    private static Rect Fit(Rect box,Rect limits,double minW=20,double minH=20){
        var w=Math.Clamp(box.Width,Math.Min(minW,limits.Width),limits.Width);var h=Math.Clamp(box.Height,Math.Min(minH,limits.Height),limits.Height);
        return new(Math.Clamp(box.X,limits.Left,limits.Right-w),Math.Clamp(box.Y,limits.Top,limits.Bottom-h),w,h);
    }
    private static void Place(Canvas c,FrameworkElement e,Rect b){e.Width=b.Width;e.Height=b.Height;Canvas.SetLeft(e,b.X);Canvas.SetTop(e,b.Y);c.Children.Add(e);}
    private CombatCanvas HUD(LessonMoment m){var(w,h)=Size;var cls=Array.FindIndex(SkillBuild.Profiles,x=>x.Id==course.Id);
        var c=new CombatCanvas{Clean=true,Roots=combat.Nodes,Art=combatArt,Preview=new(Party:1,Enemies:1,State:"Training",Width:w,Height:h,ClassIndex:Math.Max(0,cls),Ready:true,Buffs:false,Debuffs:false),TutorialCourse=course,TutorialState=m.State,TutorialSlot=m.Slot,TutorialEvent=m.Event};c.Compose();
        if(course.Id=="bard"){
            var engine=c.VisibleParts.Single(v=>v.Part.Id=="engine");var status=c.VisibleParts.Single(v=>v.Part.Id=="status");var box=engine.Box;
            // The native status row reserves 96 dp for Harmony and 64 dp for PHRASES.
            var left=new Rect(box.X,box.Y,96,30);var right=new Rect(box.Right-64,box.Y,64,30);
            var center=new Rect(left.Right+4,box.Y,Math.Max(1,right.X-left.Right-8),box.Height);
            c.VisibleParts[c.VisibleParts.IndexOf(engine)]=engine with{Box=center};
            c.VisibleParts[c.VisibleParts.IndexOf(status)]=status with{Box=new Rect(center.X,status.Box.Y,center.Width,status.Box.Height)};
            void Badge(string key,string text,Rect area,string fill){var part=new LayoutPart{Id=key,Binding=key,Name=text,Kind="Text",Text=text,Font=9.5,Ink="#EEE6FF",Fill=fill,Stroke="#BEA5F5",Radius=7,Line=1};c.VisibleParts.Add(new(part,box,area,0,"",1));}
            Badge("tutorial.harmony",m.State.Shifted?"HARMONY: CONCORDANT":"HARMONY: DISSONANT",left,"#493548");
            Badge("tutorial.phrases","PHRASES",right,"#CD2F244A");
        }
        if(m.State.Focused&&c.VisibleParts.FirstOrDefault(v=>v.Part.Id=="partyPetSprite") is {} pet){
            var box=new Rect(pet.Box.X,Math.Max(0,pet.Box.Top-10),18,18);
            string icon=course.Id=="necromancer"?"ability_necromancer_command_undead_violet":"ability_art_paw";
            var part=new LayoutPart{Id="tutorialPetFocus",Binding="tutorial.petFocus",Kind="Image",Art=icon};
            c.VisibleParts.Add(new(part,pet.Box,box,0,"party",1));
        }
        if(c.VisibleParts.FirstOrDefault(v=>v.Part.Id=="enemyBuff") is {} effect){
            var box=new Rect(effect.Box.X,effect.Box.Bottom-8,18,10);var duration=course.Id=="hunter"?8:m.State.Ticks*2;
            var label=new LayoutPart{Id="tutorialEffectTimer",Kind="Text",Text=duration+"s",Font=7,Ink="#FFFFFF",Fill="#EB0A0E11",Radius=3};c.VisibleParts.Add(new(label,effect.Box,box,0,"enemy",1));
        }
        return c;}
    private FrameworkElement RenderFrame(Row r,bool editing,Action? advance=null,Action? options=null){
        var p=r.Page;var m=r.Section.Moment;var(w,h)=Size;var screen=new Rect(0,0,w,h);bool adventure=r.Section.Group.Screen!="combat_training";var hud=adventure?AdventureHud(r):HUD(m);var grid=new Grid{Width=w,Height=h,ClipToBounds=true,Background=Brushes.Black};grid.Children.Add(hud);
        var layer=new Canvas{Width=w,Height=h,Background=Brushes.Transparent};grid.Children.Add(layer);
        string binding=adventure?AdventureBindings.GetValueOrDefault(p.Target,""):Bindings.GetValueOrDefault(p.Target,p.Target.StartsWith("slot_")?"action."+p.Target[5..]:"");
        if(p.Target=="mechanic"&&course.Id is not ("priest" or "paladin"))binding="class.engine";
        if(p.Target is "required_slot" or "last_slot")binding="action."+Math.Max(0,m.Slot);
        Rect? tray=null,warning=null;
        if(m.Event is "tonic_target" or "companion_target"){
            var slot=hud.VisibleParts.FirstOrDefault(v=>v.Part.Binding=="action."+Math.Max(0,m.Slot))?.Box??throw new InvalidOperationException("Practice tray slot unavailable");
            bool tonic=m.Event=="tonic_target";
            var cell=tonic?new Rect(Math.Clamp(slot.X+slot.Width/2-30,8,w-68),Math.Max(36,slot.Top-70),60,60):new Rect(slot.X,Math.Max(0,slot.Top-72),slot.Width,68);tray=cell;
            var popup=new Border{CornerRadius=new(8),BorderBrush=CombatCanvas.Brush("#BC9854"),BorderThickness=new(1),Background=CombatCanvas.Brush("#E01A2638")};
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};popup.Child=stack;
            var iconKey=tonic?"icon_inventory_minor_healing_tonic":course.Id=="necromancer"?"ability_necromancer_command_undead_violet":"ability_art_paw";
            if(!combatArt.ContainsKey(iconKey)&&tonic)iconKey="ability_consumable";
            if(combatArt.TryGetValue(iconKey,out var img))stack.Children.Add(new Image{Source=img,Width=33,Height=33});
            stack.Children.Add(new TextBlock{Text=m.Event=="tonic_target"?"Healing potion":"Focus Target",FontSize=10,Foreground=Brushes.Wheat,TextAlignment=TextAlignment.Center});
            Place(layer,popup,cell);
        }
        if(m.Event=="heavy_warning"&&hud.VisibleParts.FirstOrDefault(v=>v.Part.Id=="stage") is {} stage){
            var box=new Rect(Math.Max(0,stage.Box.Right-224),Math.Max(stage.Box.Top,stage.Box.Bottom-226),150,38);warning=box;
            var warn=new Border{Background=CombatCanvas.Brush("#E10C1215"),BorderBrush=CombatCanvas.Brush("#FFB84C"),BorderThickness=new(1),CornerRadius=new(10),Child=new TextBlock{Text="HEAVY TELL",Foreground=Brushes.White,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            Place(layer,warn,box);
        }
        if(p.Target=="interaction"&&m.Event=="ally_target")binding="party.participant";
        Rect? anchor=string.IsNullOrEmpty(binding)?null:hud.VisibleParts.FirstOrDefault(v=>v.Part.Binding==binding)?.Box;
        if(p.Target=="grid")anchor=hud.VisibleParts.FirstOrDefault(v=>v.Part.Id=="row")?.Box;
        if(p.Target=="enemy_focus")anchor=hud.VisibleParts.FirstOrDefault(v=>v.Part.Id=="focusFace")?.Box;
        if(p.Target=="companion"){
            var parts=hud.VisibleParts.Where(v=>v.Part.Id is "partyPetName" or "partyPetHealth" or "partyPetShield").Select(v=>v.Box).ToArray();
            if(parts.Length>0)anchor=parts.Aggregate(Rect.Union);
        }
        if(p.Target=="interaction"&&tray!=null)anchor=tray.Value;
        if(p.Target=="warning"&&warning!=null)anchor=warning.Value;
        if(p.Target=="interaction"&&m.Event=="ally_target"){
            var actor=hud.VisibleParts.FirstOrDefault(v=>v.Part.Id=="partyActor")?.Box;
            if(actor is {} avatar&&anchor is {} cardBox)anchor=Rect.Union(avatar,cardBox);
        }
        if(!p.Action&&p.Layout.Focus is {} customFocus)anchor=customFocus.Resolve(screen);
        if(p.Action&&anchor==null)throw new InvalidOperationException("Required target missing: "+p.Target+" ("+binding+")");
        grid.Tag=(p.Target, anchor, m.Event, binding);
        if(anchor==null&&editing&&p.Target!="none")status.Text="Highlight unavailable in this state: "+p.Target+". No unrelated control will be highlighted.";
        var raw=anchor??new Rect(w/2,h/2,0,0);
        var focus=raw;focus.Inflate(3,3);focus.Intersect(screen);
        var root=Clone(style.Nodes.Single(x=>x.When=="Combat tutorial coach"));var target=root.Children.Single(x=>x.Binding=="ui.focus");var pointer=root.Children.Single(x=>x.Binding=="ui.arrow");var panel=root.Children.Single(x=>x.Binding=="ui.frame");
        if(p.Layout.HighlightColor is {} highlight){target.Stroke=highlight;pointer.Ink=highlight;}
        if(p.Layout.DimColor is {} dim)root.Fill=dim;if(p.Layout.PanelFill is {} fill)panel.Fill=fill;
        var b=panel.Bounds(screen);
        if(p.Layout.Panel==null&&!p.Layout.Parts.ContainsKey("explanation")){
            var part=panel.Children.Single(x=>x.Binding=="ui.explanation");var textBox=part.Bounds(new Rect(0,0,b.Width,b.Height));
            var text=new FormattedText(Sample(p.Text,m),System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Bold"),p.Layout.BodyFont??part.Font,Brushes.White,1){MaxTextWidth=Math.Max(1,textBox.Width-4)};
            b.Height=Math.Min(h,Math.Max(b.Height,b.Height+text.Height+8-textBox.Height));
        }
        double above=Math.Max(0,raw.Top-22),below=Math.Max(0,h-raw.Bottom-22);bool up=above>=b.Height&&(below<b.Height||raw.Top>=h/2d)||below<b.Height&&above>=below;
        double room=up?above:below,ph=room>=86?Math.Min(b.Height,room):b.Height;var automatic=new Rect((w-b.Width)/2,Math.Clamp(up?raw.Top-16-ph:raw.Bottom+16,0,Math.Max(0,h-ph)),b.Width,ph);
        b=p.Layout.Panel?.Resolve(screen)??automatic;bool blocked=b.Width<180||b.Height<100||p.Action&&b.IntersectsWith(raw);if(blocked)b=automatic;
        var hole=new RectangleGeometry(focus,target.Radius,target.Radius);layer.Children.Add(new System.Windows.Shapes.Path{Data=anchor==null?new RectangleGeometry(screen):new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(screen),hole),Fill=CombatCanvas.Brush(root.Fill),IsHitTestVisible=false});
        if(anchor!=null){
        for(int i=3;i>=1;i--){var halo=focus;halo.Inflate(i*2+2,i*2+2);var glow=new System.Windows.Shapes.Path{Data=new RectangleGeometry(halo,target.Radius+i*2,target.Radius+i*2),Stroke=CombatCanvas.Brush(target.Stroke),StrokeThickness=target.Line+2,Opacity=.2+(3-i)*.12,IsHitTestVisible=false};layer.Children.Add(glow);if(SystemParameters.ClientAreaAnimation)glow.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(glow.Opacity,Math.Min(.8,glow.Opacity+.22),TimeSpan.FromMilliseconds(800)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});}
        layer.Children.Add(new System.Windows.Shapes.Path{Data=hole,Stroke=CombatCanvas.Brush(target.Stroke),StrokeThickness=target.Line,IsHitTestVisible=false});layer.Children.Add(new System.Windows.Shapes.Path{Data=hole,Stroke=CombatCanvas.Brush(target.Ink),StrokeThickness=1,IsHitTestVisible=false});
        var arrow=new TextBlock{Text=b.Top>=raw.Bottom?"▲":"▼",Foreground=CombatCanvas.Brush(pointer.Ink),FontSize=pointer.BaseH,Width=30,TextAlignment=TextAlignment.Center,IsHitTestVisible=false};Canvas.SetLeft(arrow,focus.X+focus.Width/2-15);Canvas.SetTop(arrow,b.Top>=raw.Bottom?focus.Bottom:focus.Top-18);layer.Children.Add(arrow);
        }
        var children=new Canvas{Width=b.Width,Height=b.Height,ClipToBounds=true};var card=new Border{Width=b.Width,Height=b.Height,Background=CombatCanvas.Brush(panel.Fill),BorderBrush=CombatCanvas.Brush(panel.Stroke),BorderThickness=new(panel.Line),CornerRadius=new(panel.Radius),Child=children};Place(layer,card,b);
        var local=new Rect(0,0,b.Width,b.Height);var boxes=new Dictionary<string,Rect>();
        foreach(var part in panel.Children.Where(x=>!x.Hidden)){
            string key=part.Binding.Replace("ui.","");if(key=="next"&&p.Action)continue;
            var rect=p.Layout.Parts.TryGetValue(key,out var custom)?custom.Resolve(local):part.Bounds(local);rect=Fit(rect,local,1,1);boxes[key]=new Rect(b.X+rect.X,b.Y+rect.Y,rect.Width,rect.Height);
            FrameworkElement element;
            if(part.Kind=="Image"&&coachArt.TryGetValue(part.Art,out var portrait))element=new Image{Source=portrait,Stretch=Stretch.UniformToFill};
            else{string text=key switch{"speaker"=>adventure?(p.Title==""?"Adventure guide":p.Title)+$"  -  {r.Section.Group.Frames.IndexOf(p)+1}/{r.Section.Group.Frames.Count}":p.Title==""?course.Mentor:Sample(p.Title,m),"explanation"=>Sample(p.Text,m),"next"=>p.Button==""?"Next":p.Button,"options" when adventure=>"Skip",_=>part.Text};
                var label=new TextBlock{Text=text,FontSize=key=="explanation"?p.Layout.BodyFont??part.Font:part.Font,FontWeight=part.Bold?FontWeights.Bold:FontWeights.Normal,Foreground=CombatCanvas.Brush(key=="explanation"?p.Layout.TextColor??part.Ink:part.Ink),TextAlignment=part.Align=="Left"?TextAlignment.Left:TextAlignment.Center,TextWrapping=key=="explanation"?TextWrapping.Wrap:TextWrapping.NoWrap,TextTrimming=key=="speaker"?TextTrimming.CharacterEllipsis:TextTrimming.None,VerticalAlignment=key=="explanation"?VerticalAlignment.Top:VerticalAlignment.Center};
                if(key=="explanation")element=new ScrollViewer{Content=label,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};else element=new Border{Background=CombatCanvas.Brush(part.Fill),BorderBrush=CombatCanvas.Brush(part.Stroke),BorderThickness=new(part.Line),CornerRadius=new(part.Radius),Child=label};
            }
            Place(children,element,rect);
        }
        if(!editing){grid.PreviewMouseLeftButtonDown+=(_,e)=>{var pt=e.GetPosition(grid);if(boxes.TryGetValue("options",out var opt)&&opt.Contains(pt)){options?.Invoke();e.Handled=true;return;}if(p.Action?raw.Contains(pt)&&!b.Contains(pt):boxes.TryGetValue("next",out var next)&&next.Contains(pt)){advance?.Invoke();e.Handled=true;}else if(!b.Contains(pt))e.Handled=true;};return grid;}
        int tool=editTool.SelectedIndex;string? dragPart=null;Rect start=Rect.Empty,limit=screen;Point mouse=new();bool resizing=false,newRegion=false;
        var ghost=new Rectangle{Stroke=Brushes.Cyan,StrokeThickness=1.5,StrokeDashArray=new DoubleCollection{4,3},Fill=Brushes.Transparent,Visibility=Visibility.Collapsed,IsHitTestVisible=false};layer.Children.Add(ghost);
        void Outline(Rect rect){ghost.Width=rect.Width;ghost.Height=rect.Height;Canvas.SetLeft(ghost,rect.X);Canvas.SetTop(ghost,rect.Y);ghost.Visibility=Visibility.Visible;}
        void Handle(Rect rect){var edge=new Rectangle{Width=10,Height=10,Fill=Brushes.Cyan,Stroke=Brushes.Black,StrokeThickness=1,IsHitTestVisible=false};Canvas.SetLeft(edge,rect.Right-9);Canvas.SetTop(edge,rect.Bottom-9);layer.Children.Add(edge);}
        if(tool==0)Handle(b);else if(tool==1)foreach(var rect in boxes.Values)Handle(rect);else if(tool==3&&!p.Action)Handle(focus);
        grid.PreviewMouseLeftButtonDown+=(_,e)=>{
            var pt=e.GetPosition(grid);
            if(e.ClickCount==2 && tool is 0 or 1){var edit=boxes.FirstOrDefault(x=>x.Value.Contains(pt)&&x.Key is "speaker" or "explanation" or "next");if(edit.Key!=null){var tb=new TextBox{Text=edit.Key=="speaker"?p.Title:edit.Key=="explanation"?p.Text:p.Button,AcceptsReturn=edit.Key=="explanation",TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new(10),MinHeight=edit.Key=="explanation"?170:30};var host=new DockPanel();var dialog=new Window{Title="Edit "+edit.Key,Owner=Window.GetWindow(this),Width=440,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=host};var save=ButtonFor("Apply",()=>dialog.DialogResult=true);DockPanel.SetDock(save,Dock.Bottom);host.Children.Add(save);host.Children.Add(tb);if(dialog.ShowDialog()==true){if(edit.Key=="speaker")p.Title=tb.Text;else if(edit.Key=="explanation")p.Text=tb.Text;else p.Button=tb.Text;Commit(r.Section);Inspect();}e.Handled=true;return;}}
            if(tool==2){if(p.Action){status.Text="This action is pinned to the real required control.";return;}var targets=(adventure?AdventureBindings.Where(x=>TargetsFor(r.Section.Group.Screen).Contains(x.Key)):Bindings.Where(x=>x.Key is not ("required_slot" or "last_slot" or "interaction" or "warning"))).SelectMany(x=>hud.VisibleParts.Where(v=>v.Part.Binding==(x.Key=="mechanic"&&course.Id is not ("priest" or "paladin")?"class.engine":x.Value)&&v.Box.Contains(pt)).Select(v=>(Key:x.Key,Box:v.Box))).Concat(hud.VisibleParts.Where(v=>v.Part.Binding.StartsWith("action.")&&v.Part.Binding.Length==8&&v.Part.Binding[^1] is >= '0' and <= '6'&&v.Box.Contains(pt)).Select(v=>(Key:"slot_"+v.Part.Binding[^1],Box:v.Box))).OrderBy(x=>x.Box.Width*x.Box.Height).ToList();if(targets.Count>0){p.Target=targets[0].Key;p.Layout.Focus=null;Commit(r.Section);Inspect();}else status.Text="Click a live HUD element, or select Draw / move highlight for a custom area.";e.Handled=true;return;}
            if(tool==0 && b.Contains(pt)){dragPart="panel";start=b;limit=screen;}
            else if(tool==1){var selected=boxes.Where(x=>x.Value.Contains(pt)).OrderBy(x=>x.Value.Width*x.Value.Height).FirstOrDefault();if(selected.Key!=null){dragPart=selected.Key;start=selected.Value;limit=b;}}
            else if(tool==3&&!p.Action){dragPart="focus";limit=screen;newRegion=!focus.Contains(pt);start=newRegion?new Rect(pt,new Size(1,1)):raw;}
            if(dragPart==null)return;mouse=pt;resizing=!newRegion&&Math.Abs(pt.X-start.Right)<15&&Math.Abs(pt.Y-start.Bottom)<15;grid.CaptureMouse();Outline(start);e.Handled=true;
        };
        Rect Proposed(Point pt){var d=pt-mouse;if(newRegion)return Fit(new Rect(mouse,pt),limit);var candidate=resizing?new Rect(start.X,start.Y,Math.Max(1,start.Width+d.X),Math.Max(1,start.Height+d.Y)):new Rect(start.X+d.X,start.Y+d.Y,start.Width,start.Height);return Fit(candidate,limit,dragPart=="panel"?180:16,dragPart=="panel"?100:16);}
        grid.PreviewMouseMove+=(_,e)=>{if(dragPart!=null&&grid.IsMouseCaptured){Outline(Proposed(e.GetPosition(grid)));e.Handled=true;}};
        grid.PreviewMouseLeftButtonUp+=(_,e)=>{if(dragPart==null)return;var dest=Proposed(e.GetPosition(grid));if(!newRegion&&dest==start){grid.ReleaseMouseCapture();dragPart=null;ghost.Visibility=Visibility.Collapsed;e.Handled=true;return;}var normalized=TutorialRect.From(dest,limit);if(dragPart=="panel"){if(p.Action&&dest.IntersectsWith(raw)){status.Text="The coach cannot cover the required action. Choose another location.";grid.ReleaseMouseCapture();dragPart=null;Draw();return;}p.Layout.Panel=normalized;}else if(dragPart=="focus")p.Layout.Focus=normalized;else p.Layout.Parts[dragPart]=normalized;grid.ReleaseMouseCapture();dragPart=null;Commit(r.Section);Draw();e.Handled=true;};
        return grid;
    }
    private void Play(){var rows=Rows(false);if(rows.Count==0)return;int index=0;var(w,h)=Size;
        var window=new Window{Title=$"Play tutorial - {onboarding?.Name??course.Name}",Width=Math.Min(w+62,SystemParameters.WorkArea.Width),Height=Math.Min(h+114,SystemParameters.WorkArea.Height),Owner=Window.GetWindow(this),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=CombatCanvas.Brush("#1D2939")};
        var dock=new DockPanel();var bar=new WrapPanel{Margin=new(4)};var label=new TextBlock{Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new(6)};var viewport=new ContentControl{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var sc=new ScrollViewer{Content=viewport,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};DockPanel.SetDock(bar,Dock.Top);dock.Children.Add(bar);dock.Children.Add(sc);window.Content=dock;
        LessonState free=rows.Last().Section.Moment.State;
        void Finish(){if(onboarding!=null){label.Text="Complete";viewport.Content=new TextBlock{Text="Tutorial complete!",FontSize=20,Foreground=Brushes.Gold};return;}label.Text="Practice - free finish";var m=new LessonMoment("free_finish",free,-1,"","Finish");var h=HUD(m);var board=new Grid{Width=Size.W,Height=Size.H};board.Children.Add(h);if(free.Target<=0){var win=new Border{Background=CombatCanvas.Brush("#E0192637"),CornerRadius=new(12),Padding=new(18),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};win.Child=new TextBlock{Text="Tutorial complete!\nPractice only — no rewards granted.",FontSize=19,Foreground=Brushes.Gold,TextAlignment=TextAlignment.Center};board.Children.Add(win);label.Text="Complete";}else h.PreviewMouseLeftButtonDown+=(_,e)=>{var point=e.GetPosition(h);var slot=h.VisibleParts.FirstOrDefault(v=>v.Part.Binding.StartsWith("action.")&&v.Part.Binding.Length==8&&v.Box.Contains(point));if(slot==null)return;int i=slot.Part.Binding[^1]-'0';if(i>=7||i<0||course.Moves[i].Id=="bard_phrasebook"||course.Moves[i].Cost>free.Mana)return;free=free.Act(course,i);Finish();};viewport.Content=board;}
        void Show(){if(index>=rows.Count){Finish();return;}label.Text=$"Frame {index+1} of {rows.Count}";viewport.Content=RenderFrame(rows[index],false,()=>{index++;Show();},()=>{if(onboarding!=null){index=rows.Count;Finish();}else if(MessageBox.Show(window,"Restart this preview?","Tutorial options",MessageBoxButton.YesNo)==MessageBoxResult.Yes){index=0;Show();}});}
        bar.Children.Add(ButtonFor("Restart",()=>{index=0;free=rows.Last().Section.Moment.State;Show();}));bar.Children.Add(ButtonFor("Close",window.Close));bar.Children.Add(label);Show();window.ShowDialog();
    }
}



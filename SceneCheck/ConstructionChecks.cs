using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void ConstructionChecks()
    {
        var library=new DungeonArtLibrary(AppContext.BaseDirectory);
        var images=new DungeonImages(Path.GetFullPath("construction-art"));
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../art"));
        var sheets=library.Sheets.Where(s=>s.IsBaseArtwork && s.Width==64 && s.ColorNumber==1).ToArray();
        foreach (var sheet in sheets)
            images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[root])!);
        TerrainBrush Ground(string pack,string? name=null)
        {
            var art=sheets.Single(s=>s.Pack==pack).Asset;
            return library.Families(art).Select(f=>TerrainBrush.Create(art,f)).OfType<TerrainBrush>()
                .First(b=>name==null ? b.Layer==DungeonLayer.Floor : b.Family.Name==name);
        }
        var dungeon=Ground("Dungeon");
        var trim=Ground("Dungeon","Plain purple trim");
        var snow=Ground("Frostlight");
        var project=new DungeonProject();
        TerrainStroke Stroke(DungeonDefinition m,TerrainBrush b)=>new(m,b,images,[b],1,b.Fills,30,false,12);
        var workshop=Ground("Workshop");
        var workshopWall=library.Families(workshop.Art).First(f=>f.SmartWall);
        foreach(int width in new[]{11,16}){
            var plan=new DungeonConstruction(new(){Width=64,Height=56},new(workshop.Art,workshopWall),library,Stroke);
            Check(plan.Connect(new(13,13),new(47,40),workshop,width,true),plan.Message);
            Check(plan.Passage!.All(plan.Draft.IsWalkable),"Wide corner blocked");
            DungeonDefinition Half(){
                var half=new DungeonDefinition{Width=32,Height=32};
                foreach(var p in TerrainBrush.Cells(DungeonPrefabs.Bounds(half)))
                    half.Paint(p,DungeonLayer.Floor,new(){Layer=DungeonLayer.Floor,Cell=p,AssetId=workshop.Art.Id,Index=0});
                return half;
            }
            var joined=new DungeonStitch(Half(),Half(),StitchSide.East,6,width,new(20,15),new(11,15),
                workshop,new(workshop.Art,workshopWall),library,Stroke);
            Check(joined.Ready,joined.Error);
            joined.Create(new DungeonProject(),"Wide hall");
            for(int x=32;x<38;x++)Check(Enumerable.Range(0,32).Count(y=>joined.Map.IsWalkable(new(x,y)))==width,"Stitch width changed");
        }
        Console.WriteLine("PASS 11- and 16-tile corridors, corners and stitched passages");
        int rooms=0;
        foreach (var sheet in sheets)
        foreach (var wall in library.Families(sheet.Asset).Where(f=>f.SmartWall))
        foreach (var door in Enum.GetValues<RoomOpening>())
        {
            var m=new DungeonDefinition {Width=19,Height=16};
            var build=new DungeonConstruction(m,new(sheet.Asset,wall),library,Stroke);
            var area=new DungeonArea(new(2,2),new(14,12));
            Check(build.BuildRoom(area,Ground(sheet.Pack),trim,door,"Example"),build.Message);
            Check(m.Tiles.Count==0 && m.Rooms.Count==0,"Preview wrote to map");
            build.Commit(project);
            var entry=door switch
            {
                RoomOpening.West => new DungeonCell(2,7),
                RoomOpening.East => new DungeonCell(14,7),
                RoomOpening.North => new DungeonCell(8,2),
                _ => new DungeonCell(8,12)
            };
            Check(m.IsWalkable(area.Center) && !m.IsWalkable(area.Start),"Centre or corner "+wall.Name);
            Check(m.IsWalkable(entry)==(door!=RoomOpening.None),"Opening "+wall.Name+" "+door);
            var delta=new DungeonCell(Math.Sign(8-entry.X),Math.Sign(7-entry.Y));
            if (door!=RoomOpening.None) Check(m.IsWalkable(entry.Offset(delta)),"Inner opening "+wall.Name+" "+door);
            Check(m.Rooms.Single().Area==area && m.Tiles.Any(t=>t.Layer==DungeonLayer.FloorOverlay),"Trim and label");
            Check(!new DungeonConstruction(m,null,library,Stroke).BuildRoom(area,snow,null,door,"Overlap"),"Overlapping room");
            rooms++;
        }
        int routes=0;
        var failures=new List<string>();
        foreach (var sheet in sheets)
        foreach (var wall in library.Families(sheet.Asset).Where(f=>f.SmartWall))
        foreach (var width in new[]{1,2,3})
        foreach (var offset in new[]{new DungeonCell(22,0),new DungeonCell(0,18),new DungeonCell(22,18)})
        {
            var m=new DungeonDefinition {Width=42,Height=36};
            var area=new DungeonArea(new(2,2),new(14,14));
            var floor=Ground(sheet.Pack);
            DungeonConstruction Make()=>new(m,new(sheet.Asset,wall),library,Stroke);
            foreach (var a in new[]{area,area.Offset(offset)})
            {
                var rb=Make();
                Check(rb.BuildRoom(a,floor,null,RoomOpening.None,"Room"),rb.Message);
                rb.Commit(project);
            }
            var road=Make();
            if (!road.Connect(area.Center,area.Center.Offset(offset),floor,width,true))
            {
                failures.Add($"{wall.Name} {width} {offset} {road.Message}");
                continue;
            }
            road.Commit(project);
            if (wall.HasWallProfile) DungeonWallFaces.Refresh(m,sheet.Asset.Id,wall);
            Check(road.Passage!.All(m.IsWalkable),"Blocked after wall refresh "+wall.Name);
            routes++;
        }
        Check(failures.Count==0,string.Join(Environment.NewLine,failures));
        Console.WriteLine($"PASS {routes} room connections after wall refresh.");
        var region=new DungeonDefinition {Width=10,Height=9};
        var dust=Stroke(region,snow);
        dust.Add(TerrainBrush.Cells(new(new(0,0),new(9,8))));dust.Commit(project);
        for(int y=0;y<9;y++) region.Paint(new(4,y),DungeonLayer.Walls,new() {Cell=new(4,y),Layer=DungeonLayer.Walls});
        region.Paint(new(2,2),DungeonLayer.Floor,new() {Cell=new(2,2),AssetId=dungeon.Art.Id});
        Check(DungeonFlood.Region(region,new(0,0),DungeonLayer.Floor,[snow]).Count==35,"Mixed flood leaks");
        Check(DungeonFlood.Region(region,new(0,0),DungeonLayer.Floor,[snow],new(new(0,0),new(1,1))).Count==4,"Selection limit");
        Check(DungeonFlood.Region(region,new(4,4),DungeonLayer.Floor,[snow]).Count==0,"Flood on wall");
        var obstacles=new DungeonDefinition {Width=32,Height=18,Entrance=new(0,0),Exit=new(31,17)};
        obstacles.Objects.Add(new() {Cell=new(16,8),Id="actor",Kind=DungeonObjectKind.Npc});
        obstacles.Rooms.Add(new("other","Other",new(new(10,3),new(15,12))));
        foreach (var width in new[]{1,2,3,4})
        {
            var cells=DungeonRoute.Find(obstacles,new(3,8),new(28,8),width);
            Check(cells!=null && !cells.Any(obstacles.Rooms[0].Area.Contains) && !cells.Contains(new(16,8)),"Obstacle bypass");
        }
        Check(DungeonRoute.Find(obstacles,new(0,0),new(22,8),3)==null,"Oversized path at edge");
        region.Entrance=new(1,1);
        var scatter=new DecorationStroke(region,snow.Art,[new("Bush",[new(default,187)],true)],10,100,1,true,snow,90);
        scatter.Drag(new(4,4));
        Check(scatter.Props.Count>0 && !region.Objects.Any(),"Missing decoration preview");
        foreach (var prop in scatter.Props)
            Check(prop.BlocksMovement && region.IsWalkable(prop.Cell) && prop.Cell!=new DungeonCell(2,2) &&
                prop.Cell.DistanceTo(region.Entrance.Value)>1 &&
                scatter.Props.All(p=>p==prop || Math.Max(Math.Abs(p.Cell.X-prop.Cell.X),Math.Abs(p.Cell.Y-prop.Cell.Y))>1),
                "Placement filter or spacing");
        Console.WriteLine($"PASS {rooms} smart room configurations, collision, flood boundaries, spacing and routing.");
        BuildControls();
    }

    static void ArenaControls(string output)
    {
        var owner=new MainWindow();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var ws=Activator.CreateInstance(type,flags,null,[owner],null)!;
        T Field<T>(string name)=>(T)type.GetField(name,flags)!.GetValue(ws)!;
        type.GetMethod("NewArena",flags)!.Invoke(ws,["Frostlight Snowgrounds"]);
        var view=(FrameworkElement)type.GetProperty("View",flags)!.GetValue(ws)!;
        ((ContentControl)owner.FindName("EditorHost")).Content=view;
        var arena=Field<DungeonDefinition>("map");
        Check(arena?.Arena!=null,Field<TextBlock>("status").Text);
        var canvas=Field<DungeonCanvas>("canvas");
        var inspector=(TabControl)Field<ContentControl>("inspector").Content;
        var tab=(TabItem)inspector.SelectedItem;
        Check((string)tab.Header=="Arena","Arena tab");
        var panel=(StackPanel)((ScrollViewer)tab.Content).Content;
        var buttons=panel.Children.OfType<WrapPanel>().SelectMany(w=>w.Children.OfType<Button>());
        var clock=buttons.Single(b=>b.Content.ToString()=="Timer");
        view.Measure(new Size(1600,960));view.Arrange(new Rect(0,0,1600,960));view.UpdateLayout();canvas.Fit();
        Shot(view,1600,960,Path.Combine(output,"MapEditor.png"));
        Check(buttons.Any(b=>Equals(b.Content,"Scoreboard"))&&buttons.Any(b=>Equals(b.Content,"Team 2 name")),"independent scoreboard controls");
        Check(((TabItem)inspector.Items[5]).Visibility==Visibility.Collapsed,"No party settings on arena");
        clock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        canvas.BeginStroke!();canvas.PressCell!(new(7,15),true);canvas.FinishStroke!(true);
        Check(arena!.Objects.Count(o=>o.ArenaRole=="clock")==5,"place extra clock");
        type.GetMethod("RestoreHistory",flags)!.Invoke(ws,[false]);
        Check(Field<DungeonDefinition>("map").Objects.Count(o=>o.ArenaRole=="clock")==4,"undo extra clock");
        type.GetMethod("New",flags)!.Invoke(ws,[false]);
        var map=Field<DungeonDefinition>("map");
        TabControl Tabs()=>(TabControl)Field<ContentControl>("inspector").Content;
        StackPanel Info()=>(StackPanel)((ScrollViewer)((TabItem)Tabs().Items[0]).Content).Content;
        IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject {
            if(root is T match)yield return match;
            foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach(var nested in Find<T>(child))yield return nested;
        }
        void Pick(MapKind kind)=>Find<ComboBox>(Info()).First().SelectedIndex=(int)kind;
        Pick(MapKind.AdventureZone);
        Check(map.Zone!=null&&((TabItem)Tabs().Items[5]).Visibility==Visibility.Collapsed,"Instance controls");
        var inputs=Find<TextBox>(Info()).Take(2).ToArray();
        inputs[0].Text="22";inputs[1].Text="10";
        var apply=Find<Button>(Info()).Single(b=>Equals(b.Content,"Apply instance settings"));
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(map.Zone==new AdventureZone(),"Reject invalid caps");
        inputs[1].Text="36";apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(map.Zone==new AdventureZone(22,36),"Apply caps");
        Pick(MapKind.Event);
        Check(map.Kind==MapKind.Event&&map.Zone!.HardCap==36&&!map.CombatTools,"Event picker retains limits");
        Shot(view,1600,960,Path.Combine(output,"EventInfo.png"));
        var combat=Find<CheckBox>(Info()).Single(b=>Equals(b.Content,"Enable combat tools"));
        combat.IsChecked=true;combat.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(map.CombatTools&&((TabItem)Tabs().Items[3]).Visibility==Visibility.Visible,"Combat controls");
        Tabs().SelectedIndex=8;
        Shot(view,1600,960,Path.Combine(output,"EventTools.png"));
        Tabs().SelectedIndex=0;Pick(MapKind.Arena);
        Check(map.Arena!=null&&map.Zone==null&&map.HasTab(8),"Arena picker");
        Pick(MapKind.Dungeon);
        Check(map.Kind==MapKind.Dungeon&&map.HasTab(5),"Dungeon picker");
    }

    static void BuildControls()
    {
        var owner=new MainWindow();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var ws=Activator.CreateInstance(type,flags,null,[owner],null)!;
        T Field<T>(string name)=>(T)type.GetField(name,flags)!.GetValue(ws)!;
        void Call(string name,params object[] args)=>type.GetMethod(name,flags)!.Invoke(ws,args);
        void Choose(string name)
        {
            var buttons=Field<System.Collections.IDictionary>("buildButtons");
            var key=buttons.Keys.Cast<object>().Single(k=>k.ToString()==name);
            ((Button)buttons[key]!).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        var project=(DungeonProject)typeof(MainWindow).GetField("dungeonProject",flags)!.GetValue(owner)!;
        var original=new DungeonDefinition {Id="build-check",Width=44,Height=27};
        project.Dungeons.Add(original);
        Call("OpenMapRecord",original);
        DungeonDefinition Map()=>Field<DungeonDefinition>("map");
        var canvas=Field<DungeonCanvas>("canvas");
        var view=(FrameworkElement)type.GetProperty("View",flags)!.GetValue(ws)!;
        ((ContentControl)owner.FindName("EditorHost")).Content=view;
        Field<TabControl>("sidebarTabs").SelectedIndex=2;
        void Drag(int x,int y,int x2,int y2,bool commit=true)
        {
            canvas.BeginStroke!();canvas.PressCell!(new(x,y),true);
            if (x!=x2 || y!=y2) canvas.PressCell!(new(x2,y2),false);
            canvas.FinishStroke!(commit);
        }
        string Status()=>Field<TextBlock>("status").Text;
        Field<ComboBox>("packs").SelectedItem="Dungeon";
        Choose("Room");
        Drag(1,1,14,12,false);Check(Map().Tiles.Count==0,"Cancel room");
        Field<TextBox>("roomName").Text="Vault";
        Drag(14,12,1,1);
        Check(Map().Rooms.Single().Name=="Vault","Failed room "+Status());
        Drag(27,13,41,25);
        Check(Map().Rooms.Count==2,"Second room "+Status());
        Shot(view,1350,810,"room.png");canvas.Fit();Shot(view,1350,810,"room.png");
        Choose("Corridor");
        Check(Field<ComboBox>("routeWidth").Items.Contains(16),"Wide corridor option");
        int before=Map().Tiles.Count;
        Drag(7,6,7,6);Check(Map().Tiles.Count==before,"First click changed map");
        canvas.HoverCell!(new(34,19));
        Check(canvas.Construction?.Passage!=null,"Corridor preview "+Status());
        var route=canvas.Construction!.Passage!;
        Drag(34,19,34,19);
        Check(Map().Tiles.Count>before && route.All(Map().IsWalkable),"Corridor "+Status());
        Shot(view,1350,810,"corridor.png");
        Call("RestoreHistory",false);Check(Map().Tiles.Count==before,"Undo corridor");
        Call("RestoreHistory",true);Check(route.All(Map().IsWalkable),"Redo corridor");
        var picker=Field<ComboBox>("buildPack");
        picker.SelectedItem=picker.Items.OfType<ComboBoxItem>().First(i=>i.Content.ToString()!.StartsWith("Frostlight"));
        Check(Equals(Field<ComboBox>("packs").SelectedItem,"Frostlight"),"Build artwork selection");
        Choose("Flood");
        Drag(7,6,7,6);
        var ice=Map().GetTile(new(7,6),DungeonLayer.Floor)!.AssetId;
        Check(project.Assets.Any(a=>a.Id==ice && a.Name.StartsWith("Frostlight")),"Flood "+Status());
        Check(Map().GetTile(new(34,19),DungeonLayer.Floor)!.AssetId==ice,"Connected floor flood");
        Call("RestoreHistory",false);
        Check(Map().GetTile(new(7,6),DungeonLayer.Floor)!.AssetId!=ice,"Undo flood");
        Call("RestoreHistory",true);
        Map().Entrance=new(7,6);Map().Exit=new(34,19);
        Call("Changed",false);
        Choose("Decorate");
        Call("SetGallery",false);
        Field<WrapPanel>("scatterGallery").Children.OfType<CheckBox>().Single(c=>((Decoration)c.Tag).Name=="Little spruce").IsChecked=true;
        Field<Slider>("scatterRate").Value=100;
        Drag(5,5,11,8,false);Check(!Map().Objects.Any(),"Cancel decorations");
        Drag(5,5,11,8);
        Check(Map().Objects.Count>0 && Map().Objects.All(o=>o.SpriteTiles?.Length==4 && o.CanPlaceAt(Map(),o.Cell)),"Multi-tile brush "+Status());
        Shot(view,1350,810,"decoration.png");
        Call("RestoreHistory",false);Check(!Map().Objects.Any(),"Undo decorations");
        Call("RestoreHistory",true);
        var world=new ContentSnapshot {SchemaVersion=1,Source="offline",Revision="test"};
        ContentFiles.SaveDraft("build.draft.json",world,world,dungeons:project);
        var opened=ContentFiles.OpenDraft("build.draft.json").Dungeons!;
        var result=opened.Dungeons.Single();
        Check(result.Rooms.Count==2 && result.Objects.Count>0 && route.All(result.IsWalkable),"Reopen build");
        var play=new DungeonPlaytest(result,result.Entrance!.Value);
        Check(play.CanWalk(result.Entrance.Value) && play.CanWalk(result.Exit!.Value),"Blocked playtest markers");
        DungeonFiles.Export("build.zip",result,opened,world,world,Field<DungeonImages>("images"));
        Console.WriteLine("PASS actual editor controls, cancel, undo/redo, multi-tile props, save, reopen and export.");
    }
}

using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void MapToolChecks()
    {
        var lib=new DungeonArtLibrary(AppContext.BaseDirectory);
        var images=new DungeonImages(Path.GetFullPath("map-art"));
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../art"));
        foreach (var s in lib.Sheets) images.RegisterLibrarySheet(s.Asset,DungeonArtLibrary.Locate(s,[root])!);
        var sheet=lib.Sheets.Single(s=>s.Pack=="Frostlight" && s.Width==64);
        var sets=lib.Families(sheet.Asset).Select(f=>TerrainBrush.Create(sheet.Asset,f)).OfType<TerrainBrush>().ToArray();
        var snow=sets.First(t=>t.Family.Name=="Powder snow");
        var path=sets.First(t=>t.Family.Name=="Hearthstone path");
        var pond=sets.First(t=>t.Family.Name=="Frozen pond");
        var shadow=lib.Sheets.First(s=>s.Pack=="Dungeon" && s.BaseSeries=="Shadows" && s.Width==64).Asset;
        var project=new DungeonProject {Assets={shadow}};
        TerrainStroke Brush(DungeonDefinition d,TerrainBrush b)=>new(d,b,images,sets,1,b.Fills,30,false,84);
        DungeonDefinition Section(string id,int w,int h)
        {
            var map=new DungeonDefinition {Id=id,Name=id,Width=w,Height=h,Entrance=new(2,2),Exit=new(w-3,h-3)};
            var fill=Brush(map,snow);fill.Add(TerrainBrush.Cells(DungeonPrefabs.Bounds(map)));fill.Commit(project);
            return map;
        }
        var left=Section("North",14,12);
        var right=Section("Garden",18,14);
        project.Dungeons.AddRange([left,right]);
        var prop=new DungeonObject {Kind=DungeonObjectKind.Prop,Id="pine",Name="Pine",AssetId=sheet.Asset.Id,
            Cell=new(5,4),SpriteTiles=[new(default,195),new(new(1,0),196),new(new(0,1),211),new(new(1,1),212)],BlocksMovement=true};
        left.Objects.Add(prop);
        var manual=new DungeonTile {Cell=new(7,5),Layer=DungeonLayer.Shadows,Index=9,AssetId=shadow.Id};
        left.Paint(manual.Cell,manual.Layer,manual);
        Check(DungeonShadows.Apply(left,shadow,true,true)==4,"Shadow shape or overwrite");
        Check(left.GetTile(manual.Cell,manual.Layer)==manual && left.IsWalkable(new(6,6)),"Manual shadow or collision");
        prop.Cell=new(8,5);
        DungeonShadows.Apply(left,shadow,true,true);
        Check(left.GetTile(new(6,6),manual.Layer)==null && left.GetTile(new(10,7),manual.Layer)?.GeneratedShadow==true,"Move shadow");
        Check(DungeonShadows.Apply(left,null,false,false,new(new(8,7),new(10,7)))==3,"Selected clear");
        DungeonShadows.Apply(left,shadow,true,true);
        var road=Brush(right,path);road.Drag(new(2,6));road.Drag(new(9,6));road.Drag(new(9,9));road.Commit(project);
        var replace=new DungeonConstruction(right,null,lib,Brush);
        Check(replace.Replace(new(9,6),DungeonLayer.Floor,null,sets,pond,new(),false),replace.Message);
        Check(replace.MatchCount==11 && right.Tiles.Count(path.Matches)==11,"Preview or material scope");
        replace.Commit(project);
        Check(right.Tiles.Count(pond.Matches)==11 && right.Tiles.All(t=>!path.Matches(t)),"Connected replacement");
        var old=right.GetTile(new(3,3),DungeonLayer.Floor)!;
        var single=new DungeonConstruction(right,null,lib,Brush);
        Check(single.Replace(old.Cell,old.Layer,new(old.Cell,old.Cell),sets,null,new(){AssetId=sheet.Asset.Id,Index=3},true)
            && single.MatchCount==1,"Exact frame in selection");
        var poolA=TerrainBrush.Create(sheet.Asset,new("Test","Green",[12,13],PreferredLayer:DungeonLayer.Floor,Terrain:new([12,13])))!;
        var poolB=TerrainBrush.Create(sheet.Asset,new("Test","Tan",[13,14],PreferredLayer:DungeonLayer.Floor,Terrain:new([13,14])))!;
        var pools=new DungeonDefinition {Width=12,Height=8};
        foreach(var (x,index) in new[]{(0,12),(1,13),(2,13),(7,13),(8,14)})
            pools.Paint(new(x,2),DungeonLayer.Floor,new(){Cell=new(x,2),Layer=DungeonLayer.Floor,Index=index,AssetId=sheet.Asset.Id});
        var change=new DungeonConstruction(pools,null,lib,Brush);
        Check(change.Replace(new(0,2),DungeonLayer.Floor,null,[poolA,poolB],snow,new(),false)
            && change.MatchCount==3,"Detached pond with shared water changed");
        var logic=Section("Mechanism",15,9);
        logic.Objects.AddRange([
            new(){Id="lever",Kind=DungeonObjectKind.Switch,Name="Lever",Cell=new(2,2)},
            new(){Id="gate",Kind=DungeonObjectKind.Gate,Name="Gate",Cell=new(4,2),BlocksMovement=true},
            new(){Id="portal",Kind=DungeonObjectKind.Teleport,Name="Portal",Cell=new(3,4),Passage=new(){Landing="land",Switch="lever"}},
            new(){Id="land",Kind=DungeonObjectKind.Landing,Name="Arrival",Cell=new(5,4)}
        ]);
        logic.Rules.Add(new(){Id="open",Trigger=DungeonTrigger.Interact,SourceId="lever",Action=DungeonAction.Open,TargetId="gate"});
        Check(DungeonPrefabs.Capture(logic,new(new(1,1),new(4,5)),"Partial",out _)==null,"External portal target allowed");
        var prefab=DungeonPrefabs.Capture(logic,new(new(1,1),new(6,5)),"Lock",out var problem) ?? throw new Exception(problem);
        project.Prefabs.Add(prefab);
        var target=new DungeonDefinition {Width=15,Height=8};
        var stamp=DungeonAreaContent.Capture(prefab,DungeonPrefabs.Bounds(prefab),out _)!;
        stamp.Paste(target,default,()=>Guid.NewGuid().ToString("N"));
        stamp.Paste(target,new(8,0),()=>Guid.NewGuid().ToString("N"));
        Check(target.Objects.Select(o=>o.Id).Distinct().Count()==8 && target.Rules.Count==2,"Prefab duplicated IDs");
        foreach (var portal in target.Objects.Where(o=>o.Kind==DungeonObjectKind.Teleport))
            Check(target.Destination(portal)?.Cell==portal.Cell.Offset(new(2,0)) &&
                target.Rules.Single(r=>r.SourceId==portal.Passage!.Switch).TargetId==target.Objects.Single(o=>o.Cell==portal.Cell.Offset(new(1,-2))).Id,
                "Prefab local wiring");
        var gate=Section("Route",12,8);
        foreach(int x in new[]{4,8})
            for(int y=0;y<8;y++) if(x!=4 || y!=3)
                gate.Paint(new(x,y),DungeonLayer.Walls,new(){Cell=new(x,y),Layer=DungeonLayer.Walls});
        gate.Objects.Add(new(){Id="gate",Kind=DungeonObjectKind.Gate,Cell=new(4,3),BlocksMovement=true});
        var report=new DungeonConnectivity(gate);
        Check(report.Blocked.Count==0,"Clear gate flagged as blocked");
        Check(report.Open.Contains(new(3,3)) && report.Locked.Contains(new(6,3)) &&
            report.Isolated.Contains(new(10,3)) && report.Issues.Count>0,"Connectivity classification");
        var blockedJoin=new DungeonStitch(left,gate,StitchSide.East,2,1,left.Exit!.Value,gate.Entrance!.Value,snow,null,lib,Brush);
        Check(blockedJoin.Ready && blockedJoin.RouteNote.Contains("unreachable"),"Disconnected exit warning");
        var original=JsonSerializer.Serialize(new[]{left,right});
        foreach (var side in Enum.GetValues<StitchSide>())
        {
            var join=new DungeonStitch(left,right,side,3,1,left.Exit!.Value,right.Entrance!.Value,snow,null,lib,Brush);
            Check(join.RouteNote=="",join.RouteNote);
            Check(join.Ready,side+" "+join.Error);
            Check(side is StitchSide.East or StitchSide.West ? join.From.Y==join.To.Y : join.From.X==join.To.X,"Point alignment");
            Check(join.Map.Entrance==left.Entrance!.Value.Offset(join.First.Start) && join.Map.Exit==right.Exit!.Value.Offset(join.Second.Start),
                "Endpoint movement");
            join.Create(project,side.ToString());
            Check(new DungeonPlaytest(join.Map,join.Map.Entrance!.Value).Reachable().Contains(join.Map.Exit!.Value),"Unreachable seam");
        }
        Check(original==JsonSerializer.Serialize(new[]{left,right}),"Modified a source map");
        var world=new ContentSnapshot {SchemaVersion=1,Source="offline",Revision="test"};
        ContentFiles.SaveDraft("map-tools.draft.json",world,world,dungeons:project);
        var reopened=ContentFiles.OpenDraft("map-tools.draft.json").Dungeons!;
        Check(reopened.Prefabs.Single().Rules.Count==1 && reopened.Dungeons[0].Tiles.Any(t=>t.GeneratedShadow),"Draft lost prefab or shadows");
        DungeonFiles.Export("stitched.zip",reopened.Dungeons.Last(),reopened,world,world,images);
        using var archive=ZipFile.OpenRead("stitched.zip");
        using var reader=new StreamReader(archive.GetEntry("dungeon.json")!.Open());
        var json=reader.ReadToEnd();
        Check(!json.Contains("generatedShadow") && !json.Contains("prefabs") && json.Contains(shadow.Id),"Editor data leaked or lost shadow art");
        Console.WriteLine("PASS shadows, replacement, prefab links, conditional routing, four map joins, save and export.");
        MapToolUI();
    }

    static void MapToolUI()
    {
        var owner=new MainWindow();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var ws=Activator.CreateInstance(type,flags,null,[owner],null)!;
        T Field<T>(string name)=>(T)type.GetField(name,flags)!.GetValue(ws)!;
        void Call(string name,params object[] args)=>type.GetMethod(name,flags)!.Invoke(ws,args);
        var project=(DungeonProject)typeof(MainWindow).GetField("dungeonProject",flags)!.GetValue(owner)!;
        var map=new DungeonDefinition {Id="test-tools",Width=24,Height=18,Entrance=new(2,2),Exit=new(21,15)};
        project.Dungeons.Add(map);
        Call("OpenMapRecord",map);
        var view=(FrameworkElement)type.GetProperty("View",flags)!.GetValue(ws)!;
        ((ContentControl)owner.FindName("EditorHost")).Content=view;
        var canvas=Field<DungeonCanvas>("canvas");
        Field<ComboBox>("packs").SelectedItem="Frostlight";
        Call("SetSelectedArea",new DungeonArea(default,new(23,17)));
        Call("FillTerrain");
        Field<ComboBox>("matchingSets").SelectedIndex=1;
        Call("BeginReplacement");
        Call("StageReplacement",new DungeonCell(3,3));
        Check(canvas.Construction?.MatchCount==432,"Replacement preview");
        Call("ApplyReplacement");
        Check(map.Tiles.All(t=>t.Index>=9),"Replacement commit");
        Call("RestoreHistory",false);
        map=Field<DungeonDefinition>("map");
        Check(map.Tiles.All(t=>t.Index<9),"Replacement undo");
        for(int y=0;y<18;y++) map.Paint(new(10,y),DungeonLayer.Walls,new() {Cell=new(10,y),Layer=DungeonLayer.Walls});
        Call("GenerateShadows",false);
        Check(map.Tiles.Any(t=>t.GeneratedShadow),"Automatic shadows control");
        Field<CheckBox>("showRoutes").IsChecked=true;
        Call("RefreshConnectivity");
        Check(canvas.Connectivity!.Isolated.Count>0,"Connectivity overlay");
        Call("SetSelectedArea",new DungeonArea(new(1,1),new(5,5)));
        Call("SavePrefab");Call("StampPrefab");
        Check(Field<object>("tool").ToString()=="PasteArea","Arm prefab");
        Call("SetSelectedArea",new DungeonArea(new(1,1),new(5,5)));
        Check(project.Prefabs.Count==1,"Save preset");
        Shot(view,1350,810,"map-tools.png");canvas.Fit();Shot(view,1350,810,"map-tools.png");
        var blank=new DungeonDefinition {Id="copy",Name="Copy",Width=20,Height=10};
        project.Dungeons.Add(blank);
        Call("OpenMapRecord",blank);
        Call("StampPrefab");
        Call("PlaceSelectedArea",new DungeonCell(1,1),false);
        Call("PlaceSelectedArea",new DungeonCell(9,1),false);
        Check(blank.Tiles.Count(t=>t.Layer==DungeonLayer.Floor)==50,"Repeated prefab placement across maps");
        blank.Entrance=new(1,3);
        blank.Exit=new(12,3);
        DungeonDefinition? combined=null;
        var floor=type.GetProperty("BuildFloor",flags)!.GetValue(ws);
        Check(floor!=null,"Missing connector selection");
        var dialog=(DockPanel)type.GetMethod("BuildStitcher",flags)!.Invoke(ws,
            [blank,new[]{map},floor,new Action<DungeonDefinition>(d=>combined=d)])!;
        var preview=dialog.Children.OfType<DungeonCanvas>().Single();
        Shot(dialog,1020,710,"stitch.png");
        preview.PressCell!(new(13,3),true);
        Shot(dialog,1020,710,"stitch.png");
        Check(preview.StitchFrom==new DungeonCell(13,3) && preview.Construction?.Passage!=null,"Clickable stitch preview");
        static IEnumerable<Button> Buttons(DependencyObject root)
        {
            if (root is Button button) yield return button;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var item in Buttons(child)) yield return item;
        }
        var create=Buttons(dialog).Single(b=>Equals(b.Content,"Create combined map"));
        Check(create.IsEnabled,"Valid stitch disabled");
        create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(combined!=null && project.Dungeons.Contains(combined),"Combined map creation");
        Console.WriteLine("PASS editor map controls, repeated stamps, stitch preview, creation and undo.");
    }
}

using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void TerrainChecks()
    {
        var lib = new DungeonArtLibrary(AppContext.BaseDirectory);
        var images = new DungeonImages(Path.GetFullPath("terrain-assets"));
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../art"));
        var sheets = lib.Sheets;
        int profiles = 0, spans = 0, walls = 0;
        foreach (var sheet in sheets)
        {
            var path = DungeonArtLibrary.Locate(sheet,[root]) ?? throw new Exception("Missing "+sheet.Path);
            images.RegisterLibrarySheet(sheet.Asset,path);
            foreach (var family in lib.Families(sheet.Asset))
            {
                if (family.SmartWall) walls++;
                if (family.SmartPerimeter && family.RepeatAxis != DungeonRepeatAxis.Both)
                {
                    var strip = family.Pattern!;
                    Check((family.RepeatAxis==DungeonRepeatAxis.Vertical ? strip.Length==3 : strip.All(row=>row.Length==3))
                        && strip.SelectMany(row=>row).All(i=>i<0 || sheet.Frames.Contains(i)),"Invalid span "+family.Name);
                    spans++;
                }
                var brush = TerrainBrush.Create(sheet.Asset,family);
                if (family.SmartPerimeter && family.RepeatAxis == DungeonRepeatAxis.Both)
                    Check(brush!=null,"No smart brush "+family.Name);
                if (family.Terrain != null) Check(brush != null,"Invalid terrain "+sheet.Name+" "+family.Name);
                if (brush == null) continue;
                profiles++;
                Check(brush.Fills.All(sheet.Frames.Contains),"Empty fill in "+sheet.Name+" "+family.Name);
                if (family.Terrain?.EdgeVariants is { } edges)
                    Check(edges.SelectMany(e=>e).All(sheet.Frames.Contains),"Empty edge "+family.Name);
                if (brush.Border == null) continue;
                foreach (int mask in TerrainBrush.Masks)
                {
                    var (art,index) = brush.Shape(mask,images);
                    if (family.AnimatedSheet != null)
                    {
                        var animation = brush.Animation(art,index)!;
                        Check(animation.Frames.Length==4 && animation.Frames[0]==index &&
                            animation.Frames.All(i=>i>=0 && i<art.Count && images.Tile(art,i)!=null),"Invalid cycle "+family.Name);
                    }
                    Check(images.Tile(art,index)!=null && brush.Matches(new(){Layer=brush.Layer,AssetId=art.Id,Index=index}),"Invalid shape");
                }
                for (int i=0;i<9;i++)
                {
                    int frame = brush.Border[i/3][i%3];
                    if (frame < 0) continue;
                    int mask = 0;
                    for (int k=0;k<8;k++)
                    {
                        var p = new DungeonCell(i%3,i/3).Offset(TerrainBrush.Directions[k]);
                        if (p.X>=0 && p.Y>=0 && p.X<3 && p.Y<3) mask |= 1<<k;
                    }
                    Check(brush.Shape(mask,images).Frame==frame,"Rectangle disagreement "+brush.Family.Name);
                }
            }
        }
        Check(sheets.Count>=50 && profiles>=156 && spans>=66 && walls>0 && TerrainBrush.Masks.Length==47,"Missing profiles");
        TerrainBrush Get(string pack,string name)
        {
            var art=sheets.First(s=>s.IsBaseArtwork && s.Pack==pack && s.Width==64 && s.ColorNumber==1).Asset;
            return TerrainBrush.Create(art,lib.Families(art).First(f=>f.Name==name))!;
        }
        var snow=Get("Frostlight","Powder snow");
        var pathSet=Get("Frostlight","Hearthstone path");
        var pond=Get("Frostlight","Frozen pond");
        var trim=Get("Dungeon","Carved purple trim");
        var stone=Get("Dungeon","Purple masonry");
        var grass=Get("Grassland","Grass and clearings");
        var dirt=Get("Grassland","Dirt paths and corners");
        var garden=Get("Grassland","Dark grass transition");
        var lake=Get("Grassland","Grassy water edges");
        var town=Get("Town","Grass, flowers and edges");
        var paving=Get("Town","Cobbled square and corners");
        var lane=Get("Town","Mixed stone and grass path");
        var sets=new[]{pathSet,pond,trim,dirt,garden,lake,paving,lane};
        var project=new DungeonProject();
        var map=new DungeonDefinition{Id="terrain",Width=25,Height=16,Entrance=new(0,0),Exit=new(24,15)};
        project.Dungeons.Add(map);
        TerrainStroke Stroke(TerrainBrush b,int width=3,bool remove=false,int? variation=null) =>
            new(map,b,images,sets.Where(s=>s.Layer==b.Layer).ToArray(),width,b.Fills,variation ?? b.Family.Terrain?.Chance ?? 30,remove,73);
        void Paint(TerrainBrush b,int width,params DungeonCell[] points)
        {
            var stroke=Stroke(b,width);
            foreach(var p in points) stroke.Drag(p);
            stroke.Commit(project);
        }
        void Fill(TerrainBrush b,int x,int y,int w,int h,int? amount=null)
        {
            var stroke=Stroke(b,variation:amount);
            stroke.Add(TerrainBrush.Cells(new(new(x,y),new(x+w-1,y+h-1))));
            stroke.Commit(project);
        }
        DungeonTile Floor(int x,int y)=>map.GetTile(new(x,y),DungeonLayer.Floor)!;
        void Render(string name)
        {
            var canvas=new DungeonCanvas {Dungeon=map,Playtest=new DungeonPlaytest(map,new(0,0)),
                Artwork=(id,i)=>images.Tile(project.Assets.Single(a=>a.Id==id),i)};
            canvas.Measure(new Size(1036,676));canvas.Arrange(new Rect(0,0,1036,676));canvas.Fit();
            Shot(canvas,1036,676,name+".png");
        }
        Paint(trim,3,new DungeonCell(0,0));
        Check(map.Tiles.Count==0,"Overlay without ground");
        Fill(snow,0,0,25,16,0);
        Check(map.Tiles.Count==400 && map.Tiles.All(t=>t.Index==0),"Base only");
        Fill(snow,1,1,22,13,100);
        Check(Floor(0,0).Index==0 && map.Tiles.Count(t=>t.Index>0)==286,"Selection bounds and variation");
        Fill(snow,0,0,25,16);
        var canceled=Stroke(pathSet,1);
        canceled.Drag(new(5,5));canceled.Drag(new(9,9));
        Check(canceled.Count==9 && !map.Tiles.Any(pathSet.Matches),"Preview changed floor or left diagonal holes");
        Paint(pathSet,1,new(2,6),new(11,6));
        Check(Floor(6,6).Index==pathSet.Shape(10,images).Frame,"Thin straight");
        Paint(pathSet,1,new(6,2),new(6,10));
        Check(Floor(6,6).Index==pathSet.Shape(15,images).Frame,"Crossing");
        var erase=Stroke(pathSet,1,true);
        erase.Drag(new(6,6));erase.Commit(project);
        Check(Floor(6,6).Index==0 && Floor(5,6).Index==pathSet.Shape(8,images).Frame,"Erase and recap");
        Paint(pathSet,1,new DungeonCell(6,6));
        Paint(pathSet,4,new(2,12),new(14,12),new(14,4));
        Check(Enumerable.Range(0,16).Count(y=>pathSet.Matches(Floor(8,y)))==5,"Even width");
        Fill(pond,18,2,6,7);Paint(pond,3,new(19,7),new(19,12),new(22,12));
        Check(Floor(18,2).Index==77 && Floor(20,4).Index==244,"Native pond edges");
        Render("frostlight");
        int Reflections()=>map.Tiles.Count(t=>t.AssetId==pond.Art.Id && pond.PatternOffsets.ContainsKey(t.Index));
        Check(Reflections()==16,"Extend pond without damaging reflection");
        Paint(snow,1,new DungeonCell(20,4));
        Check(Reflections()==0,"No partial reflections after cut");
        Fill(snow,0,0,25,16);
        Fill(pond,2,2,5,5,100);
        Check(Reflections()==0,"Small pond");
        Fill(pond,2,2,10,10,100);
        Check(Reflections()==64,"Four full reflections");
        Fill(pond,2,2,10,10,0);
        Check(Reflections()==0,"Plain ice");
        Fill(snow,0,0,25,16);
        for (int x=0;x<5;x++) Paint(pond,1,new(x,0),new(x,5));
        var widen=Stroke(pond,1);
        widen.Drag(new(5,0));widen.Drag(new(5,5));
        Check(Reflections()==0,"Reflection preview modified map");
        widen.Commit(project);
        Check(Reflections()==16,"Reflection after widening one tile at a time");
        var straight=new TerrainStroke(map,pathSet,images,sets,1,pathSet.Fills,0,false,1,straight:true);
        straight.Drag(new(0,0));straight.Drag(new(7,2));straight.Drag(new(12,8));
        Check(straight.Count==13 && straight.Tip==new DungeonCell(12,0),"Straight road");
        Fill(grass,0,0,25,16);
        Paint(dirt,3,new(1,2),new(12,2),new(12,13),new(5,13));
        Paint(dirt,2,new(5,2),new(5,7),new(12,7));
        Fill(garden,0,6,4,6);Fill(lake,16,1,8,8);Paint(lake,4,new(19,9),new(19,13),new(16,13));
        Paint(dirt,1,new(9,3),new(9,7));
        Check(!map.IsWalkable(new(18,4)) && map.IsWalkable(new(4,4)),"Water collision");
        Render("grassland");
        Fill(town,0,0,25,16);
        Paint(paving,4,new(1,2),new(11,2),new(11,12),new(4,12));
        Paint(lane,3,new(16,3),new(22,3),new(22,12),new(16,12));
        Paint(lane,1,new(17,4),new(17,12));
        Render("town");
        Fill(stone,0,0,25,16);
        Paint(trim,4,new(3,3),new(20,3),new(20,12),new(6,12),new(6,6));
        Check(map.Tiles.Count(t=>t.Layer==DungeonLayer.Floor)==400 && map.IsWalkable(new(4,3)),"Trim layer");
        Render("trim");
        var waterArt=sheets.First(s=>s.Series=="Water" && s.Width==64).Asset;
        var water=TerrainBrush.Create(waterArt,lib.Families(waterArt).First(f=>f.Name=="Animated grassy shoreline"))!;
        var animated=new TerrainStroke(map,water,images,[water],1,water.Fills,0,false,3);
        animated.Drag(new(1,1));animated.Drag(new(7,1));animated.Drag(new(7,2));animated.Commit(project);
        Check(Floor(7,1).Animation?.Frames.Length==4 && !map.IsWalkable(new(7,1)),"Animated corner collision");
        var dry=new TerrainStroke(map,water,images,[water],1,water.Fills,0,true,3,restoreArt:grass.Art);
        dry.Drag(new(1,1));dry.Commit(project);
        Check(Floor(1,1).AssetId==grass.Art.Id && Floor(1,1).Index==17 && Floor(2,1).Animation!=null,"Restore grass from animated water");
        var world = new ContentSnapshot{SchemaVersion=1,Source="offline",Revision="test"};
        ContentFiles.SaveDraft("brush.draft.json",world,world,dungeons:project);
        var reopened=ContentFiles.OpenDraft("brush.draft.json").Dungeons!;
        Check(reopened.Dungeons.Single().GetTile(new(7,1),DungeonLayer.Floor)!.Animation!.Frames
            .SequenceEqual(Floor(7,1).Animation!.Frames),"Lost animation after save");
        DungeonFiles.Export("terrain-export.zip",reopened.Dungeons.Single(),reopened,world,world,images);
        using var archive=ZipFile.OpenRead("terrain-export.zip");
        Check(archive.Entries.Count(e=>e.FullName.StartsWith("assets/"))>=2,"Missing transition art");
        Check(archive.Entries.Any(e=>e.Name==water.Extra!.File),"Animated corner missing from export");
        TerrainControls();
        Console.WriteLine($"Passed terrain, UI, draft and export checks across {sheets.Count} sheets, {profiles} terrain profiles, {spans} spans and {walls} wall profiles including palette and resolution variants.");
    }

    private static void TerrainControls()
    {
        var owner=new MainWindow();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var ws=Activator.CreateInstance(type,flags,null,[owner],null)!;
        T Field<T>(string name)=>(T)type.GetField(name,flags)!.GetValue(ws)!;
        void Call(string name,params object[] args)=>type.GetMethod(name,flags)!.Invoke(ws,args);
        void Click(string name)=>Field<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var project=(DungeonProject)typeof(MainWindow).GetField("dungeonProject",flags)!.GetValue(owner)!;
        var map=new DungeonDefinition {Id="test-ui",Width=20,Height=15};
        project.Dungeons.Add(map);
        Call("OpenMapRecord",map);
        Field<TabControl>("sidebarTabs").SelectedIndex=1;
        Field<ComboBox>("packs").SelectedItem="Frostlight";
        var canvas=Field<DungeonCanvas>("canvas");
        void Drag(int x,int y,int x2,int y2,bool commit=true)
        {
            canvas.BeginStroke!();canvas.PressCell!(new(x,y),true);canvas.PressCell!(new(x2,y2),false);canvas.FinishStroke!(commit);
        }
        var controls=Field<System.Windows.Controls.Primitives.UniformGrid>("terrainTools");
        controls.Children.OfType<Button>().Single(b=>Equals(b.Content,"Select rectangle"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Drag(0,0,19,14);
        Check(Field<Button>("fillButton").IsEnabled,"Disabled selection");
        Click("fillButton");Check(map.Tiles.Count==300,"UI fill");
        Field<ComboBox>("matchingSets").SelectedIndex=1;
        Click("terrainButton");Field<ComboBox>("terrainWidth").SelectedItem=3;
        Drag(3,5,14,5,false);
        Check(map.Tiles.All(t=>t.Index<=8),"Cancel");
        Drag(3,5,14,5);Check(map.Tiles.Count(t=>t.Index>8)==42,"Drag width");
        Call("RestoreHistory",false);Check(Field<DungeonDefinition>("map").Tiles.All(t=>t.Index<=8),"Single stroke undo");
        Call("RestoreHistory",true);Check(Field<DungeonDefinition>("map").Tiles.Count(t=>t.Index>8)==42,"Redo");
        var view=(FrameworkElement)type.GetProperty("View",flags)!.GetValue(ws)!;
        ((ContentControl)owner.FindName("EditorHost")).Content=view;
        Shot(view,1350,810,"tools.png");canvas.Fit();Shot(view,1350,810,"tools.png");
        Field<ComboBox>("packs").SelectedItem="Town";
        canvas.SampleCell!(new(2,4));
        Check(Field<TerrainBrush>("terrain").Family.Name=="Hearthstone path" && Field<object>("tool").ToString()=="Terrain","Sample a corner");
        Field<ComboBox>("matchingSets").SelectedIndex=2;
        Check(Field<Button>("mixButton").Visibility==Visibility.Visible,"Pond mix unavailable");
        Click("fillButton");
        Check(Field<DungeonDefinition>("map").Tiles.Any(t=>t.Index==239),"No pond reflection");
        Field<ComboBox>("matchingSets").SelectedIndex=0;
        var frames=Field<ListBox>("frames");
        frames.SelectedItems.Add(frames.Items[3]);
        Click("fillButton");
        var tiles=Field<DungeonDefinition>("map").Tiles;
        Check(tiles.All(t=>t.Index is 0 or 3) && tiles.Select(t=>t.Index).Distinct().Count()==2,"Exact selected variant subset");
        frames.SelectedIndex=2;
        frames.UnselectAll();
        frames.SelectedItem=frames.Items[2];
        Click("fillButton");
        Check(Field<DungeonDefinition>("map").Tiles.All(t=>t.Index==2),"Single selected tile");
        void SelectSet(string pack,string name)
        {
            Field<ComboBox>("packs").SelectedItem=pack;
            var family=Field<DungeonTileFamily[]>("sheetFamilies").First(f=>f.Name==name);
            Field<ComboBox>("categories").SelectedItem=family.Category;
            Field<ComboBox>("matchingSets").SelectedItem=family;
        }
        SelectSet("Interior","Straight bar");
        Click("quickTool");Drag(2,8,11,10);
        var current=Field<DungeonDefinition>("map");
        Check(current.Objects.Single().SpriteTiles?.Length==20 && current.Objects.Single().BlocksMovement &&
            current.Tiles.Count==300,"Stretch counter as one object");
        SelectSet("Interior","Shadow edges and corners");
        Click("terrainButton");Drag(3,3,5,3);
        Check(current.GetTile(new(3,3),DungeonLayer.Shadows)?.ShadowOverWalls==true,"Interior shadows");
        SelectSet("Grassland","Animated grassy shoreline");
        Click("terrainButton");Field<ComboBox>("terrainWidth").SelectedItem=1;Drag(10,2,15,2);Drag(15,2,15,6);
        Check(current.GetTile(new(15,2),DungeonLayer.Floor)?.Animation?.Frames.Length==4,"Animated UI");
        SelectSet("Town","Cobbled square and corners");
        canvas.SampleCell!(new(15,2));
        Check(Field<TerrainBrush>("terrain").Family.Name=="Animated grassy shoreline","Sample synthesized corner");
        Field<CheckBox>("animateEffects").IsChecked=false;
        Drag(12,12,17,12);
        Check(current.GetTile(new(15,12),DungeonLayer.Floor) is {Animation:null, ImpassableTerrain:true},"Static water toggle");
    }
}

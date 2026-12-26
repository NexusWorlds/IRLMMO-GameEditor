using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.GameEditor;

internal partial class SceneCheck {
    static void Check(bool pass, string msg) { if (!pass) throw new Exception(msg); }
    static void Shot(FrameworkElement e, int w, int h, string file) {
        e.Measure(new Size(w,h));e.Arrange(new Rect(0,0,w,h));e.UpdateLayout();
        var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);image.Render(e);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream=File.Create(file);encoder.Save(stream);
    }
    [STAThread] static void Main() {
        if(Environment.GetCommandLineArgs() is [_, "--festival-readiness",var app791,var output791]){
            CheckFestivalReadiness(Path.GetFullPath(app791),Path.GetFullPath(output791));return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--festival788",var folder788,var output788]){
            Festival788(Path.GetFullPath(folder788),output788);return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--escort",var escortApp, var escortOut]){EscortCheck(Path.GetFullPath(escortApp),escortOut);return;}
        if(Environment.GetCommandLineArgs() is [_, "--story-preview",var storyFolder]){JournalPreview(storyFolder);return;}
        if(Environment.GetCommandLineArgs() is [_, "--services",var baseDir,var testDraft,var serviceOutput]){
            Services(Path.GetFullPath(baseDir),testDraft,serviceOutput);return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--factory",var appDir,var source,var factoryOut]){
            Factory(Path.GetFullPath(appDir),source,factoryOut);return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--check-toy-picker"]){CheckToyRoomPicker();return;}
        if(Environment.GetCommandLineArgs() is [_, "--toy-workshop",var prototype]){
            ToyWorkshop(Path.GetFullPath(prototype));return;
        }
        var app=new App{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        if(Environment.GetCommandLineArgs() is [_, "--website-theme",var themeOut]){
            app.InitializeComponent();
            VerifyWebsiteTheme(Path.GetFullPath(themeOut));
            app.Shutdown();
            return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--achievements",var awardDraft,var awardOutput]){
            try{CheckAchievementCatalogue(Path.GetFullPath(awardDraft),Path.GetFullPath(awardOutput));}
            catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
            app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--discord-settings",var discordOutput]){
            CheckDiscordSettings(discordOutput);app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--feed-rehearsal")){CheckQuickWindow(true);app.Shutdown();return;}
        if(Environment.GetCommandLineArgs() is [_, "--shop-editors",var input790,var output790]){
            CheckShopEditors(Path.GetFullPath(input790),Path.GetFullPath(output790));app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--quest-editors",var input789,var output789]){
            CheckQuestEditors(Path.GetFullPath(input789),Path.GetFullPath(output789));app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--npc-finder",var draftPath]){
            VerifyNpcFinder(draftPath);app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--quick-window")){CheckQuickWindow();app.Shutdown();return;}
        if(Environment.GetCommandLineArgs().Contains("--quick-release")){CheckQuickRelease();app.Shutdown();return;}
        if(Environment.GetCommandLineArgs().Contains("--locations")){CheckLocations();app.Shutdown();return;}
        if(Environment.GetCommandLineArgs() is [_, "--workspace",var repo]){CheckSingleWorkspace(repo);app.Shutdown();return;}
        if(Environment.GetCommandLineArgs() is [_, "--guild-project",var assets, var outputDir]){
            CheckGuild(assets,outputDir);return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--arena",var output]){
            var season=SeasonWorkspace.Festival();
            Check(season.Arena==null,"old festival remains optional");
            Directory.CreateDirectory(output);
            var library=new DungeonArtLibrary(AppContext.BaseDirectory);
            var images=new DungeonImages(Path.Combine(output,"art-cache"));
            var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../art"));
            var sheet=library.Sheets.Single(s=>s.Pack=="Frostlight" && s.Width==64);
            images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[root])!);
            var project=new DungeonProject();
            var arenaMap=DungeonFiles.Snowgrounds(project,library,images,"frostlight_snowgrounds");
            project.Dungeons.Add(arenaMap);
            CheckMapTypes(project,arenaMap);
            var history=new DungeonEditHistory(arenaMap);
            arenaMap.Arena!.PickupMs=950;
            history.Record(arenaMap);
            Check(history.Undo()!.Arena!.PickupMs==850&&history.Redo()!.Arena!.PickupMs==950,"arena settings history");
            var world=ContentFiles.OpenSnapshot(Path.Combine(AppContext.BaseDirectory,"starter-content.json"));
            var path=Path.Combine(output,"Snowgrounds.draft.json");
            ContentFiles.SaveDraft(path,world,world,dungeons:project);
            var restored=ContentFiles.OpenDraft(path);
            var arena=restored.Dungeons!.Dungeons.Single();
            var errors=DungeonFiles.Check(arena,restored.Dungeons,restored.Working,images);
            Check(errors.Count==0,string.Join("\n",errors));
            season.Arena=DungeonFiles.CompileArena(arena,restored.Dungeons);
            using(var input=new MemoryStream(Convert.FromBase64String(season.Arena.Layout!)))
            using(var gzip=new System.IO.Compression.GZipStream(input,System.IO.Compression.CompressionMode.Decompress))
            using(var layout=System.Text.Json.JsonDocument.Parse(gzip)){
                var dungeon=layout.RootElement.GetProperty("dungeon");
                foreach(var key in new[]{"entrance","exit"})Check(dungeon.GetProperty(key).GetProperty("y").GetInt32()==11,"Android scene anchors");
            }
            Check(season.Arena.Rows[11][4]=='#'&&season.Arena.Rows[5][5]=='W',"scoreboard and wall collision");
            var canvas=new DungeonCanvas{Dungeon=arena,Artwork=(id,i)=>images.Tile(sheet.Asset,i)};
            canvas.Measure(new Size(1344,1024));canvas.Arrange(new Rect(0,0,1344,1024));canvas.Fit();
            Shot(canvas,1344,1024,Path.Combine(output,"Snowgrounds.png"));
            canvas.Playtest=new DungeonPlaytest(arena,arena.Entrance!.Value);
            canvas.InvalidateVisual();
            Shot(canvas,1344,1024,Path.Combine(output,"SnowgroundsPlay.png"));
            var draft=Path.Combine(output,"arena-preview.json");
            season.Save(draft);
            var saved=SeasonDefinition.Open(draft);
            Check(saved.Arena?.PickupMs==950,"round-trip");
            var bundle=Path.Combine(output,"arena-preview.zip");saved.Export(bundle);
            using var zip=System.IO.Compression.ZipFile.OpenRead(bundle);
            using var info=System.Text.Json.JsonDocument.Parse(zip.GetEntry("definition.json")!.Open());
            Check(info.RootElement.GetProperty("arena").GetProperty("rows").GetArrayLength()==24,"publication");
            File.WriteAllText(Path.Combine(output,"arena-rules.json"),info.RootElement.GetProperty("arena").GetRawText());
            ArenaControls(output);
            var panels=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"AdventurePrompts.editor.json"));
            var ui=new CombatCanvas{Clean=true,Roots=panels.Nodes,Art=panels.Decode()};
            foreach(var scene in new[]{"Lobby","Match","Results"}){
                var state="Snowgrounds · "+scene;
                Check(SheetCatalog.Known(state),"editor list "+state);
                foreach(var (screenWidth,screenHeight) in new[]{(320,640),(720,320)}){
                    ui.Preview=new(State:state,Width:screenWidth,Height:screenHeight);
                    ui.ResetScroll();ui.Compose();
                    Check(ui.VisibleParts.Any(p=>p.Part.Binding==(scene=="Lobby"?"ui.duel":scene=="Match"?"ui.clock":"ui.result")),"editor preview "+state);
                    Shot(ui,screenWidth,screenHeight,Path.Combine(output,scene+screenWidth+".png"));
                }
            }
            Console.WriteLine("PASS dungeon arena, validation, history, publication, inspector placement and canvas captures");
            app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs() is [_, "--check-map-draft",var draftFile]){
            CheckMapDraft(draftFile);app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--pull-maps")){
            DungeonPullChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--festival-edges")){
            FestivalEdges();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--season-sync")){
            SeasonSyncChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--festival-publish")){
            FestivalPublishChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--daily")){
            FrostlightDaily();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--festival-menu")){
            var doc=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Social.editor.json"));
            var sample=new SocialPreview();
            sample.Open(12);
            var view=new CombatCanvas{Clean=true,Roots=doc.Nodes,Art=doc.Decode()};
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                view.Preview=new(State:sample.Scene,Width:w,Height:h,Social:sample);
                view.ResetScroll();view.Compose();
                var rows=view.VisibleParts.Where(p=>p.Part.Binding.StartsWith("social.shortcut.")).ToArray();
                Check(rows.Length==6&&rows.All(r=>r.Box.Height==50)&&view.Art.ContainsKey("festival"),"Six social shortcuts and bell artwork");
                Shot(view,w,h,$"FestivalMenu-{w}.png");
            }
            Console.WriteLine("PASS Social menu preview");
            app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--forest")){
            FrostlightForest();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--linked")){
            LinkedMaps();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--frostlight")){
            FrostlightVillage();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--map-tools")){
            MapToolChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--construction")){
            ConstructionChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--terrain")){
            TerrainChecks();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--furniture-seed")){
            var book=FurnitureBook.Starter();
            const int designCount=84;
            Check(book.Pieces.Count==designCount,"Expected 84 designs");
            book.Save("sample.furniture.json");
            var saved=FurnitureBook.Open("sample.furniture.json");
            saved.Stage("furniture");
            saved.Export("sample.furniture.server.json");
            var originals=FurnitureBook.Originals.Value;
            void Review(IEnumerable<DecorPiece> items,int columns,string file){
                var panel=new System.Windows.Controls.Primitives.UniformGrid{Columns=columns,Background=new SolidColorBrush(Color.FromRgb(47,69,85))};
                foreach(var p in items)foreach(var hash in p.Art.Where(h=>h!=""))
                    panel.Children.Add(new System.Windows.Controls.Image{Source=FurnitureBook.Decode((p.Reference?originals:saved).Images[hash]),Margin=new Thickness(5)});
                Shot(panel,columns*116,(int)Math.Ceiling(panel.Children.Count/(double)columns)*108,file);
            }
            Review(originals.Pieces.Where(x=>x.Rotation=="directional"),4,"heritage.png");
            Review(saved.Pieces.Skip(38).Take(19),8,"tiers.png");
            Review(saved.Pieces.Skip(75),3,"tabletop.png");
            Review(saved.Pieces.Skip(57).Take(18),3,"flat.png");
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=8};
            foreach(var p in saved.Pieces.Take(18))foreach(var hash in p.Art)
                grid.Children.Add(new System.Windows.Controls.Image{Source=FurnitureBook.Decode(saved.Images[hash]),Margin=new Thickness(3)});
            Shot(grid,880,990,"furniture-faces.png");
            var page=new FurnitureWorkshop(Environment.GetCommandLineArgs().Last(),Path.Combine(Environment.CurrentDirectory,"editor-test"),new());
            Shot(page,1110,650,"furniture-starter.png");
            page.Select(page.Book.Pieces[11]);
            Shot(page,1110,650,"furniture-lamp.png");
            Check(page.Scene.Backdrop!=null&&page.Book.Layout.Count==8,"Starter Cottage sources");
            foreach(var item in page.Book.Layout)Check(page.Scene.Problem(item)==null,item.Id+" "+page.Scene.Problem(item));
            Check(saved.Pieces.Concat(originals.Pieces).All(p=>p.Category switch{
                "Rugs"=>p.Rotation=="rotate"&&p.LayerType=="floor_decoration",
                "Tabletop"=>p.Rules.Attach&&p.Art[0]!="",
                "Wall decor"=>p.Rotation=="upright"&&p.LiftCm>0,
                _=>p.Rotation=="directional"&&p.Art.All(hash=>hash!="")}),"Incomplete artwork");
            var lamp=page.Scene.Selected!;
            Check(page.Library.Items.Count==91&&page.Book.Pieces.All(p=>p.Category.Length>0),"Categorised catalogue");
            page.TypeFilter.SelectedItem="Lighting";
            page.Group.SelectedItem="Garden";
            page.LocationFilter.SelectedItem="Home yard";
            page.FeatureFilter.SelectedItem="Lights with glow";
            page.Search.Text="keeper";
            Check(page.Library.Items.Count==1&&page.Library.SelectedItem!=null,"Stacked lamp filters");
            page.Select(page.Book.Pieces[11],lamp);
            Check(page.Search.Text=="keeper"&&page.Library.Items.Count==1,"Keep filters while selecting in room");
            page.Search.Clear();
            page.Group.SelectedIndex=page.LocationFilter.SelectedIndex=0;
            Check(page.Library.Items.Count==5,"Lighting includes the grand spire and brazier");
            Check(page.Scene.Problem(lamp with{X=0,Y=0})?.StartsWith("Overlaps")==true,"Solid overlap");
            Check(page.Scene.Problem(lamp with{X=-180,Y=-180})=="Keep access clear","Protected exit");
            var lamps=new System.Windows.Controls.Primitives.UniformGrid{Columns=4,Background=new SolidColorBrush(Color.FromRgb(30,53,73))};
            for(int side=0;side<4;side++){
                page.Angle.SelectedIndex=side;
                Check(page.Scene.Selected==lamp with{Angle=90*side},"Lamp moved during rotation");
                var image=(BitmapSource)page.Icon.Source;
                Check(image.PixelWidth==256&&image.PixelHeight==320,"Lantern dimensions");
                lamps.Children.Add(new System.Windows.Controls.Image{Source=image,Margin=new Thickness(5)});
            }
            Shot(lamps,800,252,"lamp-views.png");
            page.Tabs.SelectedIndex=2;
            var light=page.Book.Pieces[11];
            Check(page.Strength.IsEnabled&&light.BrightnessPercent==100&&light.GlowAlpha(0)==135,"Default lamp intensity");
            page.Brightness.Value=0;
            Check(!light.EmitsLight&&page.LightPreview.Fill==null&&page.Icon.Source!=null,"Glow off must preserve artwork");
            page.Brightness.Value=50;
            Check(light.GlowAlpha(0)==67&&page.LightPreview.Fill!=null,"Dimmed light");
            page.Brightness.Value=200;
            Check(light.GlowAlpha(942)==255,"Bright pulse cannot wrap");
            page.Brightness.Value=165;
            page.Glow.SelectedItem="none";
            Check(!page.Strength.IsEnabled&&light.GlowAlpha(0)==0,"No glow");
            page.Glow.SelectedItem="firelight";
            Check(page.Strength.IsEnabled&&light.BrightnessPercent==165,"Restore previous brightness");
            Shot(page,1110,650,"furniture-light.png");
            page.TypeFilter.SelectedIndex=page.FeatureFilter.SelectedIndex=0;
            page.FeatureFilter.SelectedItem="Placed in this room";
            Check(page.Library.Items.Count==8,"Cottage placement filter");
            page.FeatureFilter.SelectedIndex=0;
            page.Tabs.SelectedIndex=0;page.UpdateLayout();
            page.Category.Text="Festival lanterns";
            Check(light.Category=="Festival lanterns"&&page.TypeFilter.Items.Contains(light.Category),"Custom category binding");
            page.TypeFilter.SelectedItem="Festival lanterns";
            Check(page.Library.Items.Count==1,"Filter by user category");
            page.TypeFilter.SelectedIndex=0;
            page.Category.SelectedItem="Lighting";
            Check(light.Category=="Lighting","Category dropdown");
            page.Select(page.Book.Pieces[9]);
            Check(!page.Strength.IsEnabled&&page.Brightness.Value==100,"Stool lighting isolated from lantern");
            page.Glow.SelectedItem="arcane";
            page.Brightness.Value=0;
            page.Category.Text="Custom stools";
            page.Angle.SelectedIndex=2;
            page.Hue.Value=295;
            page.CreateColours(true);
            Check(page.Book.Pieces.Count==designCount+FurnitureBook.Colours.Length,"Palette");
            var edited=page;
            page=new FurnitureWorkshop(Environment.GetCommandLineArgs().Last(),Path.Combine(Environment.CurrentDirectory,"gallery-test"),new());
            page.Group.SelectedItem="Frostlight";page.TypeFilter.SelectedItem="Wall decor";
            Check(page.Library.Items.Count==9,"Holiday wall options");
            var lights=page.Book.Pieces.Single(p=>p.Id.EndsWith(".frostlight_lights"));
            page.Select(lights);page.Add(page,new RoutedEventArgs());
            Check(page.Scene.Selected!.Y==245&&page.Scene.Problem(page.Scene.Selected)==null,"Hang lights on cottage wall");
            foreach(var (key,x,y) in new[]{("frostlight_bell_wreath",-430,245),("rug_runner",30,-155),("frostlight_stockings",365,135)})
                page.Book.Layout.Add(new(FurnitureBook.Prefix+key,page.Scene.Room!.Key,x,y,0));
            page.Scene.Guides=false;page.Outline.IsChecked=false;page.Select(lights);page.Tabs.SelectedIndex=2;
            page.Status.Text="Frostlight  ·  Drag the wall decorations to reposition them. Use Height above centre under Design for fine adjustments.";
            Shot(page,1220,740,"frostlight-room.png");
            var wall=page.Scene;
            var wreath=page.Book.Pieces.Single(p=>p.Id.EndsWith(".frostlight_ice_wreath"));
            var test=new DecorPlacement(wreath.Id,wall.Room!.Key,0,0,0);
            Check(wall.Problem(test)!=null,"No floating wall furniture");
            var left=wall.SnapWall(test,new Point(-583,180))!;
            Check(left is {X:-520,Y:160,Angle:90}&&wall.Problem(left)==null,"Left wall perspective");
            page.Book.Layout.Add(left);test=test with{Instance="another"};
            var right=wall.SnapWall(left,step:15)!;
            Check(right.Angle==270&&right.X==490&&wall.Problem(right)==null,"Right wall perspective");
            page.Book.Layout.Add(right with {Instance="other",Id=FurnitureBook.Prefix+"frostlight_star"});
            Check(wall.SnapWall(test,new Point(-583,180))!=left,"Avoid neighbouring wall art");
            page.Select(wreath,left);
            page.Status.Text="Drag to a clear section of wall. Use the arrows to switch walls.";
            Shot(page,1440,850,"wall-cottage.png");
            var testRoom=new FurnitureRoom{Book=new FurnitureBook(),Piece=wall.Piece};
            testRoom.Room=wall.Room;testRoom.Book.Layout.Add(test);
            Check(testRoom.Rehang()==1&&testRoom.Rehang()==0&&testRoom.Problem(testRoom.Book.Layout.Single())==null,"Rehang old floating samples once");
            testRoom.Book.Layout.Clear();
            int checkedAnchors=0;
            foreach(var room in SampleRoom.All()){
                testRoom.Room=room;
                var empty=test with{Room=room.Key};
                if(room.Yard){
                    var mount=testRoom.SnapWall(empty)!;
                    Check(mount!=null&&mount.Angle==0&&mount.X!=0&&testRoom.Problem(mount)==null,"Front-facing yard section");
                    Check(testRoom.SnapWall(mount!,step:15) is {} adjacent&&adjacent!=mount&&adjacent.Angle==0,"Cycle yard sections");
                    Check(testRoom.Problem(empty)!=null,"No hanging on the lawn");
                }
                foreach(var row in FurnitureRoom.Runs[room.Key]){
                    foreach(var piece in page.Book.Pieces.Where(p=>p.Wall)){
                        for(int pos=row[2];pos<=row[3];pos+=5){
                            if(pos-piece.Width/2d<row[2]||pos+piece.Width/2d>row[3])continue;
                            var anchor=new DecorPlacement(piece.Id,room.Key,row[0]==0?pos:row[1],row[0]==0?row[1]:pos,row[0]);
                            var error=testRoom.Problem(anchor);
                            Check(error==null,$"{room.Name} {anchor} {error}");
                            checkedAnchors++;
                        }
                    }
                }
            }
            Console.WriteLine($"Validated {checkedAnchors} wall positions");
            page.Rooms.SelectedIndex=2;
            foreach(var (key,x,y) in new[]{("lights",-1220,365),("icicles",1220,365),("bell_wreath",0,750),("stockings",-1220,-320),("tapestry",1220,-320)}){
                var copy=new DecorPlacement(FurnitureBook.Prefix+"frostlight_"+key,wall.Room!.Key,0,0,0);
                var at=wall.SnapWall(copy,new Point(x,y))!;
                Check(wall.Problem(at)==null,"Expanded cottage wall "+key);
                page.Book.Layout.Add(at);
            }
            page.Select(lights);Shot(page,1440,850,"wall-expanded.png");
            foreach(var side in new[]{90,270}){
                var run=IRLMMO.Walls.WallRun.Read(FurnitureRoom.Runs[wall.Room!.Key]).First(r=>r.Angle==side);
                var m=run.Plane(lights.Id);
                Check(m.M11==0&&m.M21*run.Side>0&&m.M22>0&&m.M12*run.Side<0,"String must follow wall and hang inward");
                Check(run.Plane(wreath.Id).M11>0,"Upright wreath");
            }
            var closeups=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
            foreach(var (x,label) in new[]{(-1220,"left"),(1220,"right")}){
                const double scale=1.55;
                var close=new FurnitureRoom{Book=page.Book,Piece=wall.Piece,Room=wall.Room,Backdrop=wall.Backdrop,
                    Source=wall.Source,Guides=false,GridLines=false,Zoom=scale*wall.Room!.Shell.Width/330,
                    Pan=new Vector(-x*scale,365*scale)};
                Shot(close,330,460,"cord-"+label+".png");
                closeups.Children.Add(close);
            }
            Shot(closeups,660,460,"wall-lights.png");
            foreach(int index in new[]{1,3,4}){
                page.Rooms.SelectedIndex=index;
                Check(wall.Room!.Yard&&wall.Backdrop!=null,"Yard backdrop");
                page.Select(lights);
                page.Where.SelectedItem="indoor";
                Check(wall.SnapWall(new(lights.Id,wall.Room.Key,0,0,0))==null,"Indoor-only items cannot hang outside");
                page.Where.SelectedItem="indoor_or_outdoor";
                page.Add(page,new RoutedEventArgs());
                Check(wall.Selected?.Id==lights.Id&&wall.Problem(wall.Selected)==null,"Place lights outdoors");
                foreach(var (id,x,y) in new[]{("bell_wreath",-400,760),("ice_wreath",395,760),("garland",-500,-900),("icicles",460,-900)}){
                    if(y<0&&index==1)continue;
                    var piece=new DecorPlacement(FurnitureBook.Prefix+"frostlight_"+id,wall.Room.Key,0,0,0);
                    if(wall.SnapWall(piece,new Point(x,index==4?y*3:y)) is {} at){
                        Check(wall.Problem(at)==null,"Valid facing wall "+id);
                        page.Book.Layout.Add(at);
                    }
                }
                var yardPreview=new FurnitureRoom{Book=page.Book,Piece=wall.Piece,Room=wall.Room,Backdrop=wall.Backdrop,Source=wall.Source,Guides=false,GridLines=false};
                Shot(yardPreview,920,750,"yard-"+index+".png");
            }
            page.Rooms.SelectedIndex=5;
            foreach(var (id,x,y) in new[]{("lights",-2880,1050),("icicles",2880,1050),("tapestry",-1560,1980)}){
                var copy=new DecorPlacement(FurnitureBook.Prefix+"frostlight_"+id,wall.Room!.Key,0,0,0);
                var at=wall.SnapWall(copy,new Point(x,y))!;
                Check(wall.Problem(at)==null,"Guild wall "+id);
                page.Book.Layout.Add(at);
            }
            page.Select(lights);Shot(page,1440,850,"wall-hall.png");
            page.Group.SelectedIndex=page.TypeFilter.SelectedIndex=0;
            page.Rooms.SelectedIndex=5;page.Select(page.Book.Pieces[12]);page.Add(page,new RoutedEventArgs());
            Check(page.Scene.Room!.Hall&&page.Scene.Backdrop!=null,"Guild Hall art");
            page.Zoom.Value=1.75;
            Shot(page,1110,650,"furniture-hall.png");
            var cottagePreview=page;
            page=edited;
            page.Book.Save("check.furniture.json");
            var check=FurnitureBook.Open("check.furniture.json");
            Check(check.Pieces[9].Category=="Custom stools"&&check.Pieces.Last().Category=="Custom stools","Category saved with variations");
            Check(check.Pieces[11].BrightnessPercent==165&&check.Pieces.Last().BrightnessPercent==0,"Brightness draft and variants");
            using(var packed=System.Text.Json.JsonDocument.Parse(check.Pack()["catalog.json"])){
                var entries=packed.RootElement.GetProperty("entries");
                Check(entries[11].GetProperty("brightnessPercent").GetInt32()==165&&entries[9].GetProperty("brightnessPercent").GetInt32()==0,"Brightness catalogue");
                Check(!entries[0].TryGetProperty("brightnessPercent",out _),"Keep default pack unchanged");
            }
            Check(check.Layout.SequenceEqual(page.Book.Layout)&&check.Pieces.Last().Art.SequenceEqual(page.Book.Pieces.Last().Art),"Multi-room draft round trip");
            Check(FurnitureBook.Starter().Pieces.Count==designCount,"Starter must stay pristine");
            var legacy=FurnitureBook.Starter();
            legacy.Edition=0;legacy.Pieces.RemoveRange(38,46);legacy.Pieces[0].Name="Local chair";
            legacy.Layout.Add(lamp);
            Check(legacy.Upgrade()==46&&legacy.Pieces[0].Name=="Local chair"&&legacy.Layout.Single()==lamp,"Upgrade preserves local work");
            legacy.Pieces.RemoveAt(40);
            Check(legacy.Upgrade()==0&&legacy.Pieces.Count==83,"Do not restore deleted items on every load");
            cottagePreview.Rooms.SelectedIndex=0;cottagePreview.Tabs.SelectedIndex=0;
            cottagePreview.Status.Text="Starter Cottage  ·  Select a design to inspect its dimensions and artwork.";
            void Cottage(string collection,(string Key,int X,int Y,int Angle)[] placements){
                cottagePreview.Book.Layout.Clear();
                foreach(var (key,x,y,angle) in placements)
                    cottagePreview.Book.Layout.Add(new(FurnitureBook.Prefix+key,cottagePreview.Scene.Room!.Key,x,y,angle));
                cottagePreview.Scene.Guides=false;cottagePreview.Outline.IsChecked=false;
                cottagePreview.Group.SelectedItem=collection;
                cottagePreview.Select(cottagePreview.Book.Pieces.Single(p=>p.Id==cottagePreview.Book.Layout[0].Id));
                foreach(var place in cottagePreview.Book.Layout)
                    Check(cottagePreview.Scene.Problem(place)==null,place.Id+" "+cottagePreview.Scene.Problem(place));
                Shot(cottagePreview,1220,740,collection+".png");
            }
            {
                var demo=cottagePreview;var scene=demo.Scene;
                demo.Book.Layout.Clear();
                var desk=demo.Book.Pieces.Single(p=>p.Id.EndsWith(".artisan_desk"));
                var prop=demo.Book.Pieces.Single(p=>p.Id.EndsWith(".tabletop_books"));
                var table=new DecorPlacement(desk.Id,scene.Room!.Key,0,0,0);
                demo.Book.Layout.Add(table);
                var books=scene.Drag(new DecorPlacement(prop.Id,table.Room,0,0,0),new Point(-34,desk.LiftCm+desk.Depth*.33));
                Check(books.Adjustment.ParentFurnishingId==table.Instance,"Attach books");
                demo.Book.Layout.Add(books);
                var before=scene.Position(books);
                demo.Select(desk,table);
                for(int i=0;i<16;i++)scene.Nudge(1,0);
                Check(scene.Selected!.Adjustment.X==25&&Math.Abs(scene.Position(books).X-before.X-25)<.01,"Nudge cap and parent");
                scene.Nudge(0,0);
                scene.Replace(scene.Selected! with{Angle=180,X=25});
                Check(scene.Position(books).X>25&&demo.Book.Layout[1].X==25,"Turn and carry");
                scene.Replace(scene.Selected! with{Angle=0,X=0});
                demo.Select(prop,demo.Book.Layout[1]);
                Check(demo.PreviousTurn.Visibility==Visibility.Collapsed&&scene.Nudge(1,0),"Nudge without rotation");
                demo.PrecisionMode.SelectedItem="Fixed";
                Check(!scene.Nudge(1,0)&&demo.Nudges.Visibility==Visibility.Collapsed,"Fixed item");
                demo.PrecisionMode.SelectedItem="Free";
                var standalone=scene.Drag(scene.Selected!,new Point(-167,-48));
                Check(!standalone.Adjustment.Attached&&scene.Position(standalone)==new Point(-167,-48),"Free detach");
                demo.Book.Save("position-test.json");
                var reopened=FurnitureBook.Open("position-test.json");
                Check(reopened.Layout[1].Adjustment==scene.Selected!.Adjustment&&reopened.Layout[0].Instance==table.Instance,"Attachment round-trip");
                demo.Select(desk,demo.Book.Layout[0]);demo.Tabs.SelectedIndex=4;
                demo.Zoom.Value=2;demo.Status.Text="Starter Cottage   |   Select the books to move them. Move the table to carry them.";
                Shot(demo,1460,890,"positioning.png");
                demo.Zoom.Value=1;demo.Tabs.SelectedIndex=0;
            }
            Cottage("Simple",[("simple_bench",10,-110,0),("simple_table",10,15,0),("simple_chair",-130,15,90),
                ("simple_shelves",-395,145,0),("simple_bedside",-245,145,0),("simple_bed",295,-120,0),
                ("simple_trunk",-340,-75,0),("simple_barrel",320,55,0),("rug_gingham",10,0,0)]);
            Cottage("Artisan",[("artisan_sofa",-280,150,0),("rug_acorn",-280,-5,0),("artisan_chair",-115,-5,270),
                ("artisan_clock",-40,160,0),("artisan_desk",95,120,0),("artisan_planter",305,80,0),
                ("artisan_brazier",310,-110,0),("artisan_sideboard",30,-160,0)]);
            Console.WriteLine($"PASS {saved.Pieces.Count} pieces and {saved.Images.Count} sprites");
            return;
        }
        if(Environment.GetCommandLineArgs().Contains("--seasons")){
            var page = new SeasonWorkspace(Environment.GetCommandLineArgs().Last(),Environment.CurrentDirectory,()=>new());
            var festival=SeasonWorkspace.Festival();
            festival.Save("frostlight.season.json");
            Check(SeasonDefinition.Open("frostlight.season.json").Links.Count==41&&!festival.Enabled&&festival.StaffOnly,"Frostlight links and closed default");
            festival.Export("frostlight.season.zip");
            Shot(page,960,570,"frostlight-editor.png");
            var eventDoc = new SeasonDefinition();
            page.ShowEvent(eventDoc,null);
            Shot(page,960,570,"season-schedule.png");
            page.Tabs.SelectedIndex=1;
            page.Fill(page,new RoutedEventArgs());
            Check(eventDoc.Art.Count==20,"Artwork generation failed. "+page.Status.Text);
            Shot(page,960,570,"season-art.png");
            page.Keys.SelectedIndex=19;
            Shot(page,960,570,"season-yard.png");
            eventDoc.Links.AddRange(SeasonDefinition.Kinds.Select(k=>new SeasonLink(k,"test_id")));
            eventDoc.Save("sample.season.json");
            var saved=SeasonDefinition.Open("sample.season.json");
            Check(saved.Art.Count==20 && saved.Links.Count==10 && !saved.Enabled && saved.StaffOnly,"draft roundtrip");
            Console.WriteLine(saved.Export("sample.season.zip"));
            saved.Enabled=true;
            saved.StartsUtc=DateTime.UtcNow;
            saved.EndsUtc=saved.StartsUtc.Value.AddHours(1);
            Check(saved.Status(saved.StartsUtc.Value)=="Active for staff" && saved.Status(saved.EndsUtc.Value)=="Ended","schedule");
            saved.EndsUtc=saved.StartsUtc;
            try { saved.Validate(); throw new Exception("accepted zero length"); } catch(InvalidDataException){}
            Console.WriteLine("PASS seasonal editor");
            return;
        }
        if(Environment.GetCommandLineArgs().Contains("--dungeon-confirmation")){
            const string name="Dungeon confirmation";
            Check(SheetCatalog.Views[Array.IndexOf(SheetCatalog.Ids,"Finder")].Contains(name),"missing Finder scene");
            var doc=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Finder.editor.json"));
            var canvas=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
            foreach(var (width,height) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                canvas.Preview=new(State:name,Width:width,Height:height);
                canvas.Compose();
                Shot(canvas,width,height,"dungeon-confirmation-"+width+".png");
                var ids=canvas.VisibleParts.Select(p=>p.Part.Id).ToHashSet();
                foreach(var key in new[]{"heading","close","list","message","roleTitle","role","roleAlt","confirmRole","leaveParty"}){
                    if(height>=640||key is "heading" or "close" or "list")
                        Check(ids.Contains("finder_ready_"+key),$"missing {key} at {width}");
                }
            }
            Console.WriteLine("PASS Finder preview at four sizes");
            app.Shutdown();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--npc-outfit") is int outfit && outfit>0){
            NpcOutfitCheck(Environment.GetCommandLineArgs()[outfit+1]);app.Shutdown();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--variation") is int variation && variation>0){
            var args=Environment.GetCommandLineArgs();
            EnemyVariationCheck(args[variation+1],args[variation+2]);app.Shutdown();return;
        }
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--gear") is int gear && gear>0){
            GearCheck(Environment.GetCommandLineArgs()[gear+1]);app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--routes")){
            CheckCatalogueRoutes();app.Shutdown();return;
        }
        if(Environment.GetCommandLineArgs().Contains("--expansion")){
            Expansion(); app.Shutdown(); return;
        }
        var accountPage=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Account.editor.json"));
        const string content="Game content update";
        Check(AccountPreview.Views.Contains(content),"Game content update must be selectable");
        var preview=new CombatCanvas{Clean=true,Roots=accountPage.Nodes,Art=accountPage.Decode()};
        foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
            preview.Preview=new(State:content,Width:w,Height:h);
            preview.ResetScroll();preview.Compose();
            var panel=preview.VisibleParts.Single(v=>v.Part.When==content);
            foreach(var id in new[]{"account99","account100","account101","account102"}){
                var item=preview.VisibleParts.Single(v=>v.Part.Id==id);
                Check(panel.Box.Contains(item.Box),"Content update outside account panel "+id);
            }
            Shot(preview,w,h,"content-"+w+".png");
        }
        Console.WriteLine("Content update preview checked at four sizes.");
        var accounts=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"AccountPrompts.editor.json"));
        foreach(var scene in new[]{"Account & sessions","Account security fields"}){
            Check(SheetCatalog.Views[7].Contains(scene),"Account scene missing");
            var sample=new CombatCanvas{Clean=true,Roots=accounts.Nodes,Art=accounts.Decode()};
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                sample.Preview=new(State:scene,Width:w,Height:h);
                sample.Compose();
                Check(sample.VisibleParts.Any(v=>v.Part.Id==(scene=="Account & sessions"?"secTitle":"secInstructions")),"Security preview missing "+scene);
                if(w==412)Shot(sample,w,h,scene=="Account & sessions"?"security-page.png":"security-fields.png");
            }
        }
        Console.WriteLine("Account security previews checked.");
        var skills=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Talents.editor.json"));
        var combat=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Combat.layout.json"));
        var skillView=new CombatCanvas{Clean=true,Roots=skills.Nodes,Art=skills.Decode()};
        var combatView=new CombatCanvas{Clean=true,Roots=combat.Nodes,Art=combat.Decode()};
        var count=0;
        for(int i=0;i<SkillBuild.Profiles.Length;i++) {
            var b=new SkillBuild(i);
            Check(b.Class.Abilities.All(a=>skillView.Art.ContainsKey(a.Icon)),b.Class.Id+" missing ability art");
            Check(b.Class.Abilities.Select(a=>a.Icon).Distinct().Count()==b.Class.Abilities.Length,b.Class.Id+" duplicate art keys");
            Check(b.Class.Trees.All(t=>skillView.Art.ContainsKey(t.Icon) && t.Nodes.All(n=>skillView.Art.ContainsKey(n.Icon))),b.Class.Id+" missing talent art");
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}) {
                b.SelectPage("Abilities");
                skillView.Preview=new(State:"Abilities",Width:w,Height:h,Skills:b);
                skillView.Compose();
                var retreat=skillView.VisibleParts.Single(v=>v.Part.Binding=="skill.bar.7.icon");
                var bag=skillView.VisibleParts.Single(v=>v.Part.Binding=="skill.bar.6.icon");
                Check(skillView.Picture(retreat)=="ability_retreat" && skillView.Picture(bag)=="ability_consumable","skill retreat binding");
                foreach(var v in skillView.VisibleParts.Where(v=>v.Part.Kind=="Image"))Check(skillView.Art.ContainsKey(skillView.Picture(v)),"missing skill image "+skillView.Picture(v));
                combatView.Preview=new(Party:1,Enemies:1,State:"Fighting",Width:w,Height:h,ClassIndex:i);
                combatView.Compose();
                var retreatCombat=combatView.VisibleParts.Single(v=>v.Part.Binding=="action.7.drawable");
                var bagCombat=combatView.VisibleParts.Single(v=>v.Part.Binding=="action.6.drawable");
                Check(combatView.Picture(retreatCombat)=="ability_retreat" && combatView.Picture(bagCombat)=="ability_consumable","combat retreat binding");
                foreach(var v in combatView.VisibleParts.Where(v=>v.Part.Kind=="Image"))Check(combatView.Picture(v)=="" || combatView.Art.ContainsKey(combatView.Picture(v)),"missing combat image "+combatView.Picture(v));
                if(i==0 && w==412){Shot(skillView,w,h,"ability-preview.png");Shot(combatView,w,h,"combat-preview.png");}
                count++;
            }
        }
        Console.WriteLine($"{count} class/viewport checks passed; all ability and talent art loads, retreat/consumable bindings are distinct.");
        var tutorials=TutorialDocument.Open(Path.Combine(AppContext.BaseDirectory,"Tutorials.json"));
        tutorials.Validate();
        Check(tutorials.Tutorials.Count>=68,"tutorial group count");
        Check(SheetCatalog.Known("Combat tutorial coach"),"missing coach scene");
        var coach=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"AdventurePrompts.editor.json"));
        var overlay=coach.Nodes.Single(p=>p.When=="Combat tutorial coach");
        Check(overlay.Children.Single(x=>x.Binding=="ui.frame").Children.Count==5,"coach bindings");
        var editor=new TutorialWorkspace();
        int framesChecked=0;
        foreach(var c in TutorialCourse.All)foreach(var mode in new[]{"guided","class"}){
            var expected=c.Steps.Skip(mode=="guided"?0:2).Select(s=>c.Moves[s.Slot].Id);
            Check(editor.CheckActions(c.Id,mode).SequenceEqual(expected),c.Id+" "+mode+" authored timeline differs from lesson");
            var countFrames=editor.FrameCount(c.Id,mode);
            foreach(int i in Enumerable.Range(0,countFrames)){
                var page=editor.CheckFrame(c.Id,mode,i,0);
                var (target,anchor,evt,binding)=((string,Rect?,string,string))page.Tag;
                Check(anchor is {} rect && rect.Width>0 && rect.Height>0,c.Id+" "+mode+" "+i+" missing actual anchor "+target+" "+evt);
                var hud=(CombatCanvas)((System.Windows.Controls.Grid)page).Children[0];
                if(target=="mechanic")Check(binding==(c.Id is "priest" or "paladin"?"party.classMechanic":"class.engine"),c.Id+" wrong class-mechanic anchor");
                if(target=="effects"){var effect=hud.VisibleParts.Single(v=>v.Part.Binding=="enemy.effects");Check(hud.Picture(effect)==hud.TutorialState!.EnemyEffect(c)&&hud.Art.ContainsKey(hud.Picture(effect)),c.Id+" wrong or missing effect art");}
                if(c.Companion!=""){var hp=hud.VisibleParts.Single(v=>v.Part.Binding=="party.classPet.health");Check(hud.Ratio(hp)==1,c.Id+" pet HP incorrectly follows owner");}
                if(c.Id=="dark_knight"){var resource=hud.VisibleParts.Single(v=>v.Part.Binding=="party.resource");Check(hud.Ratio(resource)==hud.TutorialState!.Stacks/100d,"Corruption bar uses incorrect resource");}
                if(c.Id=="hunter"&&mode=="guided"&&target=="effects")Shot(page,412,892,"hunter-opening.png");
                framesChecked++;
            }
        }
        Check(editor.CheckActions("hunter","guided").Last()=="hunter_trick_shot","Hunter final action not Trick Shot");
        Check(editor.CheckIsolatedEdit(),"class/mode visual edit did not round-trip independently");
        var hunterCount=editor.FrameCount("hunter","guided");
        for(int band=0;band<4;band++){
            var page=editor.CheckFrame("hunter","guided",hunterCount-2,band);Shot(page,(int)page.Width,(int)page.Height,$"tutorial-preview-{band}.png");
        }
        editor.CheckFrame("hunter","guided",5,0);Shot(editor,1450,1000,"tutorial-editor.png");
        Console.WriteLine($"20 class/mode timelines; {framesChecked} previews, exact required action order, four viewport screenshots and editor screenshot.");
        app.Shutdown();
    }
}




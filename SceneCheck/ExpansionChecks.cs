using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using IRLMMO.Authoring;

internal partial class SceneCheck
{
    private static void CheckStoneOpenings()
    {
        var exit=new DungeonDefinition();
        var gate=new DungeonObject{Cell=new(1,1),Kind=DungeonObjectKind.Gate};
        for(int j=0;j<3;j++){
            var at=new DungeonCell(1,1+j);
            exit.Paint(at,DungeonLayer.Walls,new(){Cell=at,Layer=DungeonLayer.Walls,AssetId="stone",Index=200+16*j});
        }
        Check(exit.StoneFit(gate)==(2,1) && gate.Cell==new DungeonCell(1,1),"Fit exit art while retaining the inner threshold");
        gate.VerticalOffsetTiles=1;
        Check(exit.StoneFit(gate)==(-1,0),"Preserve explicit offsets");
        Check(DungeonGateArt.Fit(0,(x,y,i)=>i==200+16*y?(y==2?"other":"stone"):null)==(-1,0),"No fit across different atlases");
        using var stream=typeof(DungeonGateArt).Assembly.GetManifestResourceStream("dungeon_details.png")!;
        var art=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(23,21,32)),null,new Rect(0,0,1360,928));
            for(int row=0;row<3;row++)
            for(int col=0;col<3;col++){
                int first=row==1?215:151;
                var map=new DungeonDefinition();
                var door=new DungeonObject{Cell=new(1,row==1?0:1),Kind=DungeonObjectKind.Gate};
                Check(map.StoneOpening(door)<0,"Freestanding gate");
                int x=16+col*448,y=16+row*304;
                for(int j=0;j<2;j++)
                for(int i=0;i<3;i++){
                    int tile=first+j*16+i;
                    var at=new DungeonCell(i,j);
                    map.Paint(at,DungeonLayer.Walls,new(){Cell=at,Layer=DungeonLayer.Walls,AssetId="dungeon",Index=tile});
                    dc.DrawImage(new CroppedBitmap(art,new Int32Rect(tile%16*64,tile/16*64,64,64)),new Rect(x+i*144,y+j*144,144,144));
                }
                int fit=map.StoneOpening(door);
                Check(fit==(row==1?2:0),"Stone frame direction");
                door.Passage=new(){Style="Trapdoor"};
                Check(map.StoneOpening(door)<0,"Trapdoor stays flat");
                door.AssetId="custom";door.Passage.Style="Wooden";
                Check(map.StoneOpening(door)<0,"Keep custom art");
                DungeonGateArt.Paint(dc,new Rect(x+144,y+144*door.Cell.Y,144,144),col,0,col==1?1:3,row==2?(col==2?1:.5):0,fit);
            }
        }
        drawing.Freeze();
        Shot(new Image{Source=new DrawingImage(drawing)},1360,928,"IRLMMO-Stone-Doors.png");
    }

    private static void Expansion()
    {
        CheckVeilkeeper();
        CheckStoneOpenings();
        var records=MainWindow.DefaultAwards();
        Check(Award.Validate(records).Count==15,"Seed catalogue");
        Check(records.All(a=>Award.Categories.Contains(a.Category)),"Fixed category catalogue");
        var file=Path.Combine(AppContext.BaseDirectory,"starter-content.json");
        var world=ContentFiles.OpenSnapshot(file);
        VerifyDungeonUpload();
        var dungeon=new DungeonDefinition{Id="expansion",PartyPolicy=PartyPolicy.Casual()};
        records[0].Gold=25;
        var draft=Path.GetFullPath("expansion-roundtrip.draft.json");
        ContentFiles.SaveDraft(draft,world,world,dungeons:new(){Dungeons=[dungeon]},achievements:records);
        var restored=ContentFiles.OpenDraft(draft);
        Check(restored.Achievements?[0].Gold==25 && restored.Dungeons?.Dungeons.Single().PartyPolicy?.HealerOrSupport==1,"Draft round trip");
        var window=new MainWindow();
        CheckFieldDelivery(window);
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var androidArt=Environment.GetEnvironmentVariable("IRLMMO_TEST_ANDROID");
        if(!string.IsNullOrEmpty(androidArt))
            Check((bool)typeof(MainWindow).GetMethod("SetAndroidDirectory",flags)!.Invoke(window,[androidArt])!,"Android avatar assets");
        foreach(var (method,name) in new[]{("AwardPage","achievements"),("DeploymentPage","exports")})
        {
            var host=(ContentControl)window.FindName("EditorHost");
            typeof(MainWindow).GetMethod("NavigateTo",flags)!.Invoke(window,[method=="AwardPage"?14:15,null,null]);
            var page=(Grid)host.Content;
            Shot(page,1060,800,name+".png");
            var detail=(ScrollViewer)page.Children[1];
            detail.ScrollToEnd();
            Shot(page,1060,800,name+"-end.png");
            if(method=="DeploymentPage")CheckReleases(window,page);
        }
        var nested=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var workspace=Activator.CreateInstance(nested,flags,null,[window],null)!;
        nested.GetMethod("New",flags)!.Invoke(workspace,[true]);
        var example=(DungeonDefinition)nested.GetField("map",flags)!.GetValue(workspace)!;
        var party=(StackPanel)nested.GetMethod("PartySettings",flags)!.Invoke(workspace,[example])!;
        var controls=party.Children.OfType<WrapPanel>().First().Children.OfType<Button>();
        controls.Single(b=>b.Content.ToString()=="Casual").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(example.PartyPolicy?.HealerOrSupport==1,"Party preset");
        var inspector=(StackPanel)nested.GetMethod("PartySettings",flags)!.Invoke(workspace,[example])!;
        ((ContentControl)window.FindName("EditorHost")).Content=inspector;
        inspector.Background=System.Windows.Media.Brushes.White;
        Shot(inspector,420,930,"party.png");
        var project=(DungeonProject)typeof(MainWindow).GetField("dungeonProject",flags)!.GetValue(window)!;
        var images=(DungeonImages)nested.GetField("images",flags)!.GetValue(workspace)!;
        var sample=new DungeonDefinition();
        var stoneId=project.Assets.First(a=>a.Name=="Dungeon@64x64").Id;
        for(int dy=0;dy<2;dy++)
        for(int dx=0;dx<3;dx++){
            var at=new DungeonCell(dx,dy);
            sample.Paint(at,DungeonLayer.Walls,new(){Cell=at,Layer=DungeonLayer.Walls,AssetId=stoneId,Index=151+16*dy+dx});
        }
        var panel=new StackPanel{Background=Brushes.White};
        var wood=new DungeonObject{Kind=DungeonObjectKind.Gate,Cell=new(1,1),Passage=new(){Style="Wooden"},BlocksMovement=true};
        nested.GetMethod("DoorPreview",flags)!.Invoke(workspace,[panel,sample,wood]);
        Check(panel.Children.OfType<TextBlock>().Any(label=>label.Text.Contains("North stone doorway")),"Inspector detects the painted opening");
        Shot(panel,248,230,"stone-inspector.png");
        var zip=Path.GetFullPath("expansion.dungeon.zip");
        // Use a supported pressure plate for the package compatibility fixture.
        example.Rules.Single().Trigger=DungeonTrigger.WalkOn;
        example.Objects.Single(o=>o.Kind==DungeonObjectKind.Switch).Name="Pressure plate";
        DungeonFiles.Export(zip,example,project,world,world,images);
        using(var archive=System.IO.Compression.ZipFile.OpenRead(zip))
        using(var stream=archive.GetEntry("dungeon.json")!.Open())
        using(var document=System.Text.Json.JsonDocument.Parse(stream))
            Check(document.RootElement.GetProperty("dungeon").GetProperty("partyPolicy").GetProperty("minimum").GetInt32()==3,"ZIP missing policy");
        var divide = new DungeonDefinition { Width=12, Height=9, FogRadius=5 };
        for(int y=0;y<divide.Height;y++)for(int x=0;x<divide.Width;x++){
            var c=new DungeonCell(x,y);
            divide.Tiles.Add(new(){Cell=c,Layer=DungeonLayer.Floor});
            if(x==5 && y!=3)divide.Tiles.Add(new(){Cell=c,Layer=DungeonLayer.Walls});
        }
        divide.Objects.Add(new(){Kind=DungeonObjectKind.Gate,Id="door",Cell=new(5,3),BlocksMovement=true,Interactable=true,
            InteractionVisual=new(){Transition=DungeonTransition.SlideUp,DurationMilliseconds=1000,PassableAtPercent=75}});
        divide.Tiles.Add(new(){Cell=new(3,1),Layer=DungeonLayer.Walls});
        divide.Tiles.Add(new(){Cell=new(3,0),Layer=DungeonLayer.Walls});
        divide.Tiles.Add(new(){Cell=new(3,5),Layer=DungeonLayer.Walls});
        var line=new DungeonPlaytest(divide,new(3,3));
        Check(line.Visible(new DungeonCell(3,6)) && line.WallVisible(new(3,0)),"Pillar casts no shadow and wall cap is drawn");
        Check(line.Visible(new DungeonCell(5,3)) && line.Visible(new DungeonCell(5,4)),"Door and near wall visible");
        Check(!line.Visible(new DungeonCell(6,3)) && !line.Visible(new DungeonCell(6,4)),"Door and wall block sight");
        Check(line.Interact("door"),"Open within two tiles");
        line.AdvanceTime(749);
        Check(!line.Visible(new DungeonCell(6,3)),"Sight waits for door");
        line.AdvanceTime(750);
        Check(line.Visible(new DungeonCell(6,3)) && line.Visible(new DungeonCell(6,4)),"Radius fills the area beside the open jamb");
        divide.Rooms.Add(new("hall","Hall",new(new(0,0),new(10,8))){NoFog=true});
        var connected=new DungeonPlaytest(divide,new(3,3));
        Check(connected.Visible(new DungeonCell(1,8)) && !connected.Visible(new DungeonCell(10,8)),"Room respects divider");
        Check(connected.Interact("door"),"Open room divider");
        connected.AdvanceTime(750);
        Check(connected.Visible(new DungeonCell(10,8)) && !connected.Visible(new DungeonCell(11,8)),"Revealed room bounded by selection");
        var explore=Exploration.Duplicate(example,"expedition");
        explore.Rules.Single().Trigger=DungeonTrigger.Interact;
        explore.FogRadius=4;explore.Width=600;
        explore.Rooms.Add(new("crypt","Lower vault",new(new(10,3),new(17,8))){Music="BONE_RISING",NoFog=true});
        var gate=explore.Objects.Single(o=>o.Kind==DungeonObjectKind.Gate);
        gate.Passage=new(){Style="Portcullis",CloseSeconds=2,DiscoverTiles=2};
        gate.InteractionVisual=new(){Transition=DungeonTransition.SlideUp,DurationMilliseconds=1000,PassableAtPercent=75,HideWhenOpen=true};
        explore.Objects.Add(new(){Kind=DungeonObjectKind.Teleport,Id="arch",Name="Ancient arch",Cell=new(5,6),Interactable=true,Passage=new(){Automatic=true,ReturnTrip=true,Landing="crypt_entry"}});
        explore.Objects.Add(new(){Kind=DungeonObjectKind.Landing,Id="crypt_entry",Name="Courtyard",Cell=new(12,6)});
        explore.Objects.Add(new(){Kind=DungeonObjectKind.Checkpoint,Id="camp",Name="Camp",Cell=new(13,6)});
        var previewRun=new DungeonPlaytest(explore,explore.Entrance!.Value);
        Check(!previewRun.Visible(new DungeonCell(17,8)),"Room hidden before entry");
        Check(!previewRun.Visible(gate),"Secret is not visible on arrival");
        Check(previewRun.Interact(explore.Rules.Single().SourceId),"Use lever");previewRun.Move(new(1,0));previewRun.AdvanceTime(749);
        Check(!previewRun.CanWalk(gate.Cell),"Door opens after threshold");
        previewRun.AdvanceTime(750);Check(previewRun.CanWalk(gate.Cell),"Door threshold");
        previewRun.Move(new(1,0));Check(previewRun.Player==new DungeonCell(12,6),"Portal");
        Check(previewRun.Visible(new DungeonCell(17,8)) && !previewRun.Visible(new DungeonCell(18,8)),"Reveal full named room only");
        previewRun.Move(new(1,0));Check(previewRun.CheckpointName=="Camp","Camp");
        Check(previewRun.Interact("crypt_entry")&&previewRun.Player==new DungeonCell(5,6),"Return");
        previewRun.RestartCheckpoint();Check(previewRun.Player==new DungeonCell(13,6),"Restart");
        previewRun.AdvanceTime(4000);Check(!previewRun.CanWalk(gate.Cell),"Timed close");
        nested.GetMethod("NewExpedition",flags)!.Invoke(workspace,null);
        var workshop=(DungeonDefinition)nested.GetField("map",flags)!.GetValue(workspace)!;
        Check(workshop.Rooms.Count==3 && workshop.Enabled(),"Workshop");
        foreach(var placement in workshop.Objects.Where(o=>o.Kind is DungeonObjectKind.Gate or DungeonObjectKind.Teleport)){
            nested.GetField("selectedObject",flags)!.SetValue(workspace,placement);
            nested.GetField("selected",flags)!.SetValue(workspace,placement.Cell);
            var details=(StackPanel)nested.GetMethod("SelectionSettings",flags)!.Invoke(workspace,[workshop])!;
            ((ContentControl)window.FindName("EditorHost")).Content=details;details.Background=System.Windows.Media.Brushes.White;
            Check(details.Children.OfType<StackPanel>().Any(x=>x.DataContext==placement),"Selected placement settings");
            Shot(details,248,2220,placement.Name=="Hidden shelf"?"Secret.png":placement.Kind+".png");
            var properties=details.Children.OfType<StackPanel>().Single(x=>x.DataContext==placement);
            var tileSection=properties.Children.OfType<Expander>().Single(x=>x.Content is ComboBox);
            Check(!tileSection.IsExpanded,"Underlying tile should start collapsed");
            var passage=properties.Children.OfType<StackPanel>().Single(x=>ReferenceEquals(x.DataContext,placement.Passage));
            Check(!passage.Children.OfType<StackPanel>().Any(g=>g.Children.OfType<TextBlock>().Any(t=>t.Text=="Require active switch")),"No switch picker in Selection");
            if(placement.Kind==DungeonObjectKind.Gate){
                var preview=properties.Children.OfType<Button>().Single(b=>Equals(b.Content,"Preview open / close"));
                preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var drawing=(DungeonCanvas)nested.GetField("canvas",flags)!.GetValue(workspace)!;
                Check(drawing.InteractivePreview?.Open==true && !placement.StartsOpen,"Preview does not change saved state");
                preview.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(drawing.InteractivePreview?.Open==false,"Close preview");
                var layer=(DungeonLayer)nested.GetProperty("Layer",flags)!.GetValue(workspace)!;
                var ground=workshop.GetTile(placement.Cell,layer)!;
                var collision=(ComboBox)tileSection.Content;
                Check(ground.CollisionOverride==null && collision.SelectedIndex==0,"Start with tile default");
                tileSection.IsExpanded=true;
                collision.SelectedIndex=2;
                Check(ground.CollisionOverride==true && placement.BlocksMovement,"Block tile independently");
                collision.SelectedIndex=1;
                Check(ground.CollisionOverride==false && placement.BlocksMovement,"Walkable floor under closed gate");
                collision.SelectedIndex=0;
                Check(ground.CollisionOverride==null && placement.BlocksMovement,"Restore tile default independently");
            }
            else {
                string required=placement.Passage!.Switch;
                var rule=workshop.Rules.Single();
                Check(required==rule.SourceId,"Existing portal requirement");
                passage.Children.OfType<Button>().Single(b=>Equals(b.Content,"Edit lock in Rules")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                TabControl CurrentRules(){
                    var inspector=(ContentControl)nested.GetField("inspector",flags)!.GetValue(workspace)!;
                    var outer=(TabControl)inspector.Content;
                    Check(outer.SelectedIndex==2,"Opened Rules");
                    return (TabControl)((TabItem)outer.SelectedItem).Content;
                }
                ComboBox LockPicker(){
                    var tabs=CurrentRules();
                    Check(tabs.SelectedIndex==1,"Opened Switch locks");
                    var controls=(StackPanel)((ScrollViewer)((TabItem)tabs.SelectedItem).Content).Content;
                    var slot=controls.Children.OfType<ContentControl>().Single();
                    return ((StackPanel)slot.Content).Children.OfType<ComboBox>().Single();
                }
                var locks=LockPicker();
                Check(Equals(locks.SelectedValue,required),"Existing lock displayed");
                Shot(CurrentRules(),288,500,"Locks.png");
                locks.SelectedValue="";
                Check(placement.Passage.Switch=="" && rule.SourceId==required && rule.RequiredSwitchId==null,"Clear portal lock without changing lever rule");
                LockPicker().SelectedValue=required;
                Check(placement.Passage.Switch==required && rule.SourceId==required,"Restore portal lock");
            }
        }
        DungeonFiles.Export(Path.GetFullPath("archive.dungeon.zip"),workshop,project,world,world,images);
        var rewardMap=Exploration.Duplicate(workshop,"treasure");
        var testItem=world.Items.First();
        var chest=new DungeonObject{Id="cache",Kind=DungeonObjectKind.Chest,Cell=new(4,5),Name="Archive cache",Interactable=true,Passage=new(),Objective=true,
            Prize=new(){Gold=50,Minimum=3,Maximum=5,Duplicates=true,Lines=[new(){Item=testItem.Id}]}};
        rewardMap.Objects.Add(chest);
        rewardMap.Objects.Add(new(){Id="herb",Name="Fern",Kind=DungeonObjectKind.Harvest,Cell=new(4,7),Interactable=true,Passage=new(),Prize=new(){Profession="herbalism",Personal=true,Charges=2,Respawn=10,Lines=[new(){Item=testItem.Id}]}});
        rewardMap.Objects.Add(new(){Id="rescue",Name="Archivist",Kind=DungeonObjectKind.Rescue,Cell=new(5,6),Interactable=true,Passage=new(),Objective=true});
        var harvestPrize=rewardMap.Objects.Single(o=>o.Id=="herb").Prize!;
        Check((harvestPrize with{Lines=[]}).Error(true)==null && (harvestPrize with{Profession="alchemy"}).Error(true)!=null,"Harvest requires a minigame profession and no loot table");
        Check(!DungeonTreasure.Errors(rewardMap,world).Any(),"Prize settings");
        chest.Prize.Duplicates=false;
        Check(DungeonTreasure.Errors(rewardMap,world).Any(),"Insufficient unique drops");
        chest.Prize.Duplicates=true;
        DungeonFiles.Export(Path.GetFullPath("treasure.dungeon.zip"),rewardMap,project,world,world,images);
        using(var exported=System.IO.Compression.ZipFile.OpenRead("treasure.dungeon.zip"))
        using(var dataStream=exported.GetEntry("dungeon.json")!.Open())
        using(var doc=System.Text.Json.JsonDocument.Parse(dataStream)){
            var objs=doc.RootElement.GetProperty("dungeon").GetProperty("objects").EnumerateArray();
            int Lines(string id)=>objs.Single(o=>o.GetProperty("id").GetString()==id).GetProperty("prize").GetProperty("lines").GetArrayLength();
            Check(Lines("herb")==0 && Lines("cache")==1 && harvestPrize.Lines.Count==1,"Only strip old node rewards from export");
        }
        foreach(var obj in rewardMap.Objects.Where(x=>x.Prize!=null)){
            var lootControls=new StackPanel{DataContext=obj,Background=System.Windows.Media.Brushes.White};
            nested.GetMethod("RewardSettings",flags)!.Invoke(workspace,[lootControls,rewardMap,obj]);
            ((ContentControl)window.FindName("EditorHost")).Content=lootControls;
            Shot(lootControls,248,1450,obj.Kind+"Settings.png");
            if (obj.Kind == DungeonObjectKind.Harvest)
            {
                var picker = Pickers(lootControls).Single(p => Equals(p.SelectedValue,"herbalism"));
                var row = (DockPanel)lootControls.Children.OfType<StackPanel>().First(p => ReferenceEquals(p.DataContext,obj.Prize))
                    .Children[0];
                var image = row.Children.OfType<Image>().Single();
                var herb = image.Source;
                Check(herb != null && herb == DungeonHarvestArt.Icon(obj),"Automatic herb preview");
                picker.SelectedValue = "mining";
                Check(image.Source != herb && image.Source == DungeonHarvestArt.Icon(obj),"Live mining preview");
                picker.SelectedValue = "herbalism";
                Check(image.Source == herb, "Restore herbalism");
            }
        }
        var markerMap = Exploration.Duplicate(rewardMap,"harvest_check");
        var fern = markerMap.Objects.Single(o => o.Id=="herb");
        var ore = fern.CopyEnemy("ore",new(5,7));
        ore.Prize!.Profession = "mining";
        markerMap.Objects.Add(ore);
        var manual = ore.CopyEnemy("manual", new(6,7));
        manual.AssetId = stoneId;
        manual.SpriteIndex = 11;
        markerMap.Objects.Add(manual);
        Check(DungeonHarvestArt.Icon(manual)==null,"Explicit harvest art takes priority");
        var harvestZip = Path.GetFullPath("harvest.dungeon.zip");
        DungeonFiles.Export(harvestZip,markerMap,project,world,world,images);
        Check(fern.AssetId==null && ore.AssetId==null, "Export keeps draft icons automatic");
        using (var archive=System.IO.Compression.ZipFile.OpenRead(harvestZip))
        using (var stream=archive.GetEntry("dungeon.json")!.Open())
        using (var doc=System.Text.Json.JsonDocument.Parse(stream))
        {
            var rows=doc.RootElement.GetProperty("dungeon").GetProperty("objects").EnumerateArray()
                .ToDictionary(row=>row.GetProperty("id").GetString()!);
            string? Art(string id)=>rows[id].GetProperty("assetId").GetString();
            int Frame(string id)=>rows[id].GetProperty("spriteIndex").GetInt32();
            Check(Art("manual")==stoneId && Frame("manual")==11,"Custom frame exported");
            Check(Art("herb")==Art("ore") && Frame("herb")==1 && Frame("ore")==0,"Shared node atlas");
            var atlas=doc.RootElement.GetProperty("assets").EnumerateArray().Single(a=>a.GetProperty("id").GetString()==Art("herb"));
            using var png=archive.GetEntry("assets/"+atlas.GetProperty("file").GetString())!.Open();
            // The map renderer decodes a seekable stream of the server-supplied bytes.
            using var bytes=new MemoryStream();
            png.CopyTo(bytes);
            bytes.Position=0;
            var bitmap=BitmapFrame.Create(bytes,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            Check(bitmap.PixelWidth==2*atlas.GetProperty("tileWidth").GetInt32() &&
                bitmap.PixelHeight==atlas.GetProperty("tileHeight").GetInt32() && atlas.GetProperty("columns").GetInt32()==2,"Client crop geometry");
        }
        manual.AssetId=null;
        Check(DungeonHarvestArt.Icon(manual)==DungeonHarvestArt.Icon(ore),"Clear artwork restores icon");
        markerMap.Objects.Remove(manual);
        var mapCanvas=new DungeonCanvas{Dungeon=markerMap, Artwork=(id,index)=>images.Tile(project.Assets.First(a=>a.Id==id),index)};
        mapCanvas.Measure(new Size(480,260));
        mapCanvas.Arrange(new Rect(0,0,480,260));
        mapCanvas.FocusArea(new(new(3,6),new(6,8)));
        mapCanvas.Zoom(2);
        Shot(mapCanvas,480,260,"harvest-map.png");
        var rewardRun=new DungeonPlaytest(rewardMap,new(4,6));
        Check(rewardRun.Interact("cache")&&!rewardRun.Interact("cache"),"Single opening");
        Check(rewardRun.Interact("herb")&&!rewardRun.Interact("herb"),"Harvest delay");
        rewardRun.AdvanceTime(10001);Check(rewardRun.Interact("herb"),"Replenish");
        var treasurePage=(StackPanel)nested.GetMethod("ObjectiveSettings",flags)!.Invoke(workspace,[rewardMap])!;
        ((ContentControl)window.FindName("EditorHost")).Content=treasurePage;
        treasurePage.Background=System.Windows.Media.Brushes.White;Shot(treasurePage,248,900,"treasure.png");
        nested.GetMethod("CreateExpedition",flags)!.Invoke(workspace,[true]);
        var tutorial=(DungeonDefinition)nested.GetField("map",flags)!.GetValue(workspace)!;
        Check(tutorial.Objects.Count(o=>o.Objective)==2&&string.IsNullOrEmpty(tutorial.UnlockQuestId),"Private workshop");
        DungeonFiles.Export(Path.GetFullPath("workshop.dungeon.zip"),tutorial,project,world,world,images);
        // A real format 9 package, with one local quest and a persistent quest from a world NPC.
        var taskMap=Exploration.Duplicate(tutorial,"quest_fixture");
        project.Dungeons.Add(taskMap);
        var giver=new Npc{Id="archivist_giver",Name="Curator",Quests=[new(){TargetId="archive_recovery"}]};
        var outside=world.Npcs.First();
        var task=new Quest{Id="archive_recovery",Name="Recover the journals",OfferNpcId=giver.Id,TurnInNpcId=giver.Id};
        var persistent=new Quest{Id="archive_outside",Name="Back from the archive",OfferNpcId=outside.Id,TurnInNpcId=outside.Id,Experience=10};
        world.Npcs.Add(giver);world.Quests.Add(task);world.Quests.Add(persistent);
        taskMap.Objects.Add(new(){Id="guide",Kind=DungeonObjectKind.Npc,Name=giver.Name,Cell=new(3,4),ContentId=giver.Id,Interactable=true});
        var pickup=new DungeonObject{Id="book",Kind=DungeonObjectKind.Rescue,Name="Journal",Cell=new(3,5),Interactable=true,
            Passage=new(){Style="Pickup",RespawnSeconds=2},InteractionVisual=new(){HideWhenOpen=true}};
        taskMap.Objects.Add(pickup);
        if(!string.IsNullOrEmpty(androidArt)){
            pickup.Display=new("item",testItem.Id);
            pickup.InteractionVisual!.Transition=DungeonTransition.Fade;
            pickup.InteractionVisual.DurationMilliseconds=500;
            var rescueTarget=taskMap.Objects.Single(o=>o.Kind==DungeonObjectKind.Rescue && o!=pickup);
            rescueTarget.Display=RescueDisplay.RandomNpc();
            rescueTarget.InteractionVisual=new(){Transition=DungeonTransition.Fade,DurationMilliseconds=500,HideWhenOpen=true,OpenClearsCollision=false};
            Check(images.RescueSprite(new("npc",giver.Id),world)!=null,"Real NPC appearance");
            Check(images.RescueSprite(new("npc","missing"),world)==null,"Missing NPC");
            Check(images.RescueSprite(pickup.Display,world)!=null,"Real item icon");
            Check(images.RescueSprite(rescueTarget.Display,world)!=null,"Generated NPC");
            var copy=Exploration.Duplicate(taskMap,"rescue-art");
            var clone=copy.Objects.Single(o=>o.Id==rescueTarget.Id);
            Check(System.Text.Json.JsonSerializer.Serialize(clone.Display)==System.Text.Json.JsonSerializer.Serialize(rescueTarget.Display),"Duplicate preserves random appearance");
            var artDraft=Path.GetFullPath("rescue.draft.json");
            ContentFiles.SaveDraft(artDraft,world,world,dungeons:new(){Dungeons=[taskMap]});
            var reopened=ContentFiles.OpenDraft(artDraft).Dungeons!.Dungeons.Single().Objects.Single(o=>o.Id==rescueTarget.Id);
            Check(System.Text.Json.JsonSerializer.Serialize(reopened.Display)==System.Text.Json.JsonSerializer.Serialize(rescueTarget.Display)
                && reopened.InteractionVisual?.Transition==DungeonTransition.Fade && images.RescueSprite(reopened.Display!,world)!=null,
                "Reopening a draft preserves the generated appearance and collection fade");
            var artMap=new DungeonDefinition{Width=6,Height=2};
            Check(reopened.InteractionVisual!.DurationMilliseconds==3000,"Upgrade the original rescue fade");
            var face=reopened.CopyEnemy("face",new(0,0));
            face.Display=new("npc",giver.Id);
            artMap.Objects.Add(face);
            for(int n=1;n<5;n++){
                var extra=rescueTarget.CopyEnemy("r"+n,new(n,0));extra.Display=RescueDisplay.RandomNpc();
                artMap.Objects.Add(extra);
            }
            artMap.Objects.Add(pickup.CopyEnemy("parcel",new(5,0)));
            var preview=new DungeonCanvas{Dungeon=artMap,ActorImage=o=>images.RescueSprite(o.Display!,world)};
            preview.Measure(new Size(760,160));preview.Arrange(new Rect(0,0,760,160));
            preview.Fit();preview.Zoom(2.4);preview.CenterOn(new DungeonCell(2,0));
            Shot(preview,760,160,"rescue-cast.png");
            var state=new DungeonPlaytest.ObjectState(face);
            state.SetOpen(true,0);
            preview.InteractivePreview=state;preview.AnimationMilliseconds=1500;preview.InvalidateVisual();
            Check(state.Openness(1500)==.5,"Halfway through fade");
            Shot(preview,760,160,"rescue-half.png");
            preview.AnimationMilliseconds=3000;preview.InvalidateVisual();
            Check(state.Openness(3000)==1,"Full three second collection fade");
            Shot(preview,760,160,"rescue-done.png");
        }
        foreach(var kind in DungeonGoal.Labels.Keys){
            var destination=kind=="completeDungeon"?taskMap.Id:DungeonQuestRules.Markers(taskMap).First(m=>m.Kind==kind).Id;
            foreach(var q in new[]{task,persistent})q.Objectives.Add(new(){Kind=kind,DungeonId=taskMap.Id,Target=destination,Amount=kind=="collectDungeonItem"?2:1});
        }
        var ruleField=typeof(MainWindow).GetMethod("QuestRuleFields",flags)!;
        var goal=task.Objectives[1];
        var goalPanel=(StackPanel)ruleField.Invoke(window,[task,goal,QuestStepKind.Objective,null])!;
        ((ContentControl)window.FindName("EditorHost")).Content=goalPanel;
        goalPanel.Background=Brushes.White;
        Shot(goalPanel,290,505,"quest-picker.png");
        IEnumerable<ComboBox> Pickers(DependencyObject obj){
            if(obj is ComboBox picker){yield return picker;yield break;}
            for(var i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
                foreach(var option in Pickers(VisualTreeHelper.GetChild(obj,i)))yield return option;
        }
        var type=Pickers(goalPanel).First();
        type.SelectedValue="completeDungeon";
        goalPanel.UpdateLayout();
        Check(goal.Target==taskMap.Id&&goal.Amount==1,"Quest type resets placement");
        type.SelectedValue="collectDungeonItem";
        goalPanel.UpdateLayout();
        var mapPicker=Pickers(goalPanel).Skip(1).First();
        mapPicker.SelectedValue=tutorial.Id;goalPanel.UpdateLayout();
        Check(goal.DungeonId==tutorial.Id&&goal.Target=="","Switching dungeons clears the old placement");
        mapPicker.SelectedValue=taskMap.Id;goalPanel.UpdateLayout();
        Pickers(goalPanel).Last().SelectedValue=pickup.Id;goal.Amount=2;
        Check(goal.Target==pickup.Id&&goal.DungeonId==taskMap.Id,"Bound quest placement");
        Check(!DungeonQuestRules.Errors(world,project).Any(),string.Join(", ",DungeonQuestRules.Errors(world,project)));
        goal.Target="gone";Check(DungeonQuestRules.Errors(world,project).Any(),"Deleted marker refused");goal.Target=pickup.Id;
        pickup.Passage.RespawnSeconds=0;Check(DungeonQuestRules.Errors(world,project).Any(),"Impossible count refused");
        pickup.Passage.RespawnSeconds=2;
        var previewPickup=new DungeonPlaytest(taskMap,new(3,6));
        Check(previewPickup.Interact(pickup.Id)&&!previewPickup.Interact(pickup.Id),"Pickup is once until timer");
        previewPickup.AdvanceTime(1999);Check(!previewPickup.Interact(pickup.Id),"Cooldown");
        previewPickup.AdvanceTime(2000);Check(previewPickup.Interact(pickup.Id),"Respawn boundary");
        DungeonFiles.Export(Path.GetFullPath("quest.dungeon.zip"),taskMap,project,world,world,images);
        if(!string.IsNullOrEmpty(androidArt)){
            using var archive=System.IO.Compression.ZipFile.OpenRead(Path.GetFullPath("quest.dungeon.zip"));
            using var stream=archive.GetEntry("dungeon.json")!.Open();
            using var doc=System.Text.Json.JsonDocument.Parse(stream);
            var exported=doc.RootElement.GetProperty("dungeon").GetProperty("objects").EnumerateArray()
                .Where(row=>row.GetProperty("kind").GetInt32()==11).ToList();
            Check(exported.Count==2,"Exactly one rescue and one collectible");
            foreach(var row in exported){
                Check(!row.TryGetProperty("display",out _) && row.GetProperty("contentId").ValueKind==System.Text.Json.JsonValueKind.Null,"Display-only linkage");
                Check(row.GetProperty("interactionVisual").GetProperty("transition").GetInt32()==6,"Export fade");
                Check(archive.GetEntry("assets/"+row.GetProperty("assetId").GetString()+".png")!=null,"Display artwork present");
            }
        }
        taskMap.Objects.Remove(pickup);project.Dungeons.Remove(taskMap);
        world.Quests.Remove(task);world.Quests.Remove(persistent);world.Npcs.Remove(giver);
        // Exercise the actual left sidebar, including the disabled state before selection.
        var editor=(FrameworkElement)nested.GetProperty("View",flags)!.GetValue(workspace)!;
        ((ContentControl)window.FindName("EditorHost")).Content=editor;
        var sidebar=(TabControl)nested.GetField("sidebarTabs",flags)!.GetValue(workspace)!;
        Check(Equals(((TabItem)sidebar.SelectedItem).Header,"Tools"),"Tools is the first left-hand tab");
        var toolPage=(ScrollViewer)((TabItem)sidebar.SelectedItem).Content;
        var toolButtons=(List<Button>)nested.GetField("editButtons",flags)!.GetValue(workspace)!;
        Button ToolButton(string name)=>toolButtons.Single(button=>Equals(button.Content,name));
        void ClickTool(string name){
            var button=ToolButton(name);
            Check(button.IsEnabled,"Enabled tool "+name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Shot(editor,1250,850,"tools-workspace.png");
        Check(!ToolButton("Move object").IsEnabled && !ToolButton("Paste area").IsEnabled,"No stale selection tools");
        foreach(var (label,kind) in new[]{("Teleport",DungeonObjectKind.Teleport),("Landing",DungeonObjectKind.Landing),("Checkpoint",DungeonObjectKind.Checkpoint),
            ("Rescue",DungeonObjectKind.Rescue),("Chest",DungeonObjectKind.Chest),("Harvest node",DungeonObjectKind.Harvest)}){
            ClickTool(label);
            var before=tutorial.Objects.Count;
            nested.GetMethod("OnCell",flags)!.Invoke(workspace,[new DungeonCell(6,5),true]);
            Check(tutorial.Objects.Count==before+1 && tutorial.Objects.Last().Kind==kind,"Tools placement "+label);
            Check((int)nested.GetField("inspectorTab",flags)!.GetValue(workspace)! == 1 && ToolButton("Move object").IsEnabled,"Selection after "+label);
            Check(sidebar.SelectedIndex==0,"Keep tools open");
            if(kind==DungeonObjectKind.Harvest)
                Check(DungeonHarvestArt.Icon(tutorial.Objects.Last())==DungeonHarvestArt.Icon(ore),"Fresh placement shows mining marker");
        }
        ClickTool("Quest item");
        nested.GetMethod("OnCell",flags)!.Invoke(workspace,[new DungeonCell(7,5),true]);
        var placedItem=tutorial.Objects.Last();
        Check(placedItem.Passage?.Style=="Pickup"&&placedItem.Prize==null,"Quest item button");
        var settings=(StackPanel)nested.GetMethod("SelectionSettings",flags)!.Invoke(workspace,[tutorial])!;
        settings.Background=Brushes.White;
        Shot(settings,260,1280,"pickup.png");
        Check(placedItem.InteractionVisual?.Transition==DungeonTransition.Fade,"Default collection fade");
        if(!string.IsNullOrEmpty(androidArt)){
            void PressDisplay(StackPanel panel,string title){
                var queue=new Queue<DependencyObject>();queue.Enqueue(panel);
                while(queue.TryDequeue(out var current)){
                    if(current is Button button && Equals(button.Content,title)){
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;
                    }
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(current);i++)queue.Enqueue(VisualTreeHelper.GetChild(current,i));
                }
                throw new Exception("Missing "+title);
            }
            var worldBefore=world.Npcs.Count;
            PressDisplay(settings,"Random NPC");
            var first=placedItem.Display;
            Check(first?.Look!=null&&placedItem.ContentId==null&&placedItem.Passage!.Style=="Pickup","Random appearance independent of interaction");
            StackPanel InspectRandom(){
                var panel=(StackPanel)nested.GetMethod("SelectionSettings",flags)!.Invoke(workspace,[tutorial])!;
                panel.Background=Brushes.White;
                Shot(panel,262,1170,"random-inspector.png");
                return panel;
            }
            PressDisplay(InspectRandom(),"Reroll NPC");
            Check(placedItem.Display?.Look!=null && first!=placedItem.Display && world.Npcs.Count==worldBefore,"Reroll without NPC record");
            PressDisplay(InspectRandom(),"Preview collection");
            var drawing=(DungeonCanvas)nested.GetField("canvas",flags)!.GetValue(workspace)!;
            Check(drawing.InteractivePreview?.Open==true,"Playback begins");
            PressDisplay(InspectRandom(),"Clear");
            Check(placedItem.Display==null && placedItem.Passage!.Style=="Pickup","Clear display only");
        }
        ClickTool("Select area");
        nested.GetMethod("OnCell",flags)!.Invoke(workspace,[new DungeonCell(2,4),true]);
        nested.GetMethod("OnCell",flags)!.Invoke(workspace,[new DungeonCell(3,4),false]);
        nested.GetMethod("FinishAreaSelection",flags)!.Invoke(workspace,[true]);
        ClickTool("Copy area");ClickTool("Paste area");
        Check(nested.GetField("tool",flags)!.GetValue(workspace)!.ToString()=="PasteArea","Area clipboard available from Tools");
        ClickTool("Select");
        var section=((StackPanel)toolPage.Content).Children.OfType<Expander>().Single(x=>Equals(x.Header,"Rooms and areas"));
        section.IsExpanded=true;toolPage.ScrollToEnd();
        Shot(editor,1080,730,"tools-rooms.png");
        var tools=(StackPanel)nested.GetMethod("ExploreSettings",flags)!.Invoke(workspace,[workshop])!;
        ((ContentControl)window.FindName("EditorHost")).Content=tools;
        tools.Background=System.Windows.Media.Brushes.White;Shot(tools,390,840,"explore.png");
        DungeonFiles.Export(Path.GetFullPath("explore.dungeon.zip"),explore,project,world,world,images);
        explore.Entrance=new(2,3);Check(Exploration.Errors(explore,world).Any(),"Blocked spawn");
        Check(example.Width==20&&example.Rooms.Count==0,"Dungeon duplicate isolation");
        foreach(var (doc,scene) in new[]{("Finder","Wanted Board"),("Finder","Dungeon queue"),("Finder","Dungeon release"),("Progress","Character progress")})
        {
            var layout=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,doc+".editor.json"));
            var preview=new CombatCanvas{Clean=true,Roots=layout.Nodes,Art=layout.Decode(),Preview=new(State:scene,Width:412,Height:892)};
            preview.Compose();
            Check(preview.VisibleParts.Any(v=>v.Part.When==scene),scene);
            Shot(preview,412,892,scene.Replace(' ','-')+".png");
        }
        Console.WriteLine("PASS editor draft round trip, 15 achievements, export centre and shared Finder and Progress previews");
    }
}

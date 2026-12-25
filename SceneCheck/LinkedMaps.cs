using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void LinkedMaps()
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../"));
        var images=new DungeonImages(Path.GetFullPath("art-cache"));
        var sheet=new DungeonArtLibrary(AppContext.BaseDirectory).Sheets.Single(s=>s.Pack=="Frostlight"&&s.Width==64);
        images.RegisterLibrarySheet(sheet.Asset,DungeonArtLibrary.Locate(sheet,[Path.Combine(root,"art")])!);
        // The original single-map demo predates the required village daily.
        var draft=ContentFiles.OpenDraft(Path.Combine(root,"Docs/Frostlight/Frostlight-737.draft.json"));
        var project=draft.Dungeons!;
        var village=project.Dungeons.Single(m=>m.Id=="frostlight_bellrunner");
        var market=project.Dungeons.Single(m=>m.Id=="frostlight_market_preview");
        project.Dungeons.Clear();project.Dungeons.AddRange([village,market]);
        foreach(var m in project.Dungeons)m.Objects.RemoveAll(o=>o.Passage?.ToMap!=null);
        village.Zone=new();market.Zone=new(20,35,false);
        market.Entrance=(from y in Enumerable.Range(1,market.Height-2)
            from x in Enumerable.Range(1,market.Width-2)
            let c=new DungeonCell(x,y)
            where TerrainBrush.Directions.Take(4).Select(delta=>c.Offset(delta)).Append(c)
                .All(p=>market.IsWalkable(p)&&p!=market.Exit&&!market.Objects.Any(o=>o.BlocksMovement&&o.Covers(o.Cell,p)))
            orderby Math.Abs(14-x)+Math.Abs(16-y) select c).First();
        market.Description="Follow the lanterns through the market and return to Frostlight Village.";
        static DungeonCell Near(DungeonDefinition d,int cx,int cy)=>
            (from y in Enumerable.Range(1,d.Height-2)
             from x in Enumerable.Range(1,d.Width-2)
             let tile=new DungeonCell(x,y)
             orderby Math.Abs(cx-x)+Math.Abs(cy-y) select tile).First(c=>MapTravel.Free(d,c));
        var a=Near(village,10,12);var b=Near(market,14,12);
        Console.WriteLine($"Village {a} to Market {b}");
        Check(!MapTravel.Free(village,new(12,12)),"Blocked party space");
        MapTravel.Pair(village,a,market,b);
        var world=draft.Working;
        const string file="Frostlight-Linked.draft.json";
        ContentFiles.SaveDraft(file,world,world,dungeons:project);
        var saved=ContentFiles.OpenDraft(file).Dungeons!;
        village=saved.Dungeons[0];market=saved.Dungeons[1];
        foreach(var d in saved.Dungeons){
            var errors=DungeonFiles.Check(d,saved,world,images);
            Check(errors.Count==0,string.Join("\n",errors));
            DungeonFiles.Export(d.Id+".zip",d,saved,world,world,images);
        }
        var first=village.Objects.Single(o=>o.Passage?.ToMap!=null);
        var second=market.Objects.Single(o=>o.Passage?.ToMap!=null);
        var one=new DungeonPlaytest(village,village.Entrance!.Value,"Village");
        var two=new DungeonPlaytest(market,b,"Market");
        one.CrossMap=o=>o.Passage?.Landing==second.Id&&two.Arrive(b);
        two.CrossMap=o=>o.Passage?.Landing==first.Id&&one.Arrive(a);
        Check(!one.Interact(first.Id),"Remote travel");
        Check(one.Arrive(a)&&one.Interact(first.Id)&&two.Player==b&&two.Interact(second.Id)&&one.Player==a,"Return route");
        int outward=0,inward=0;
        one.CrossMap=o=>{outward++;return o==first&&two.Arrive(b);};
        two.CrossMap=o=>{inward++;return o==second&&one.Arrive(a);};
        DungeonCell east=new(1,0),west=new(-1,0);
        Check(one.Arrive(a.Offset(west)),"Approach link");
        one.Move(east);
        Check(outward==1&&inward==0&&two.Player==b,"Walk into market without a return loop");
        two.Move(west);
        Check(inward==0,"Step off without crossing");
        two.Move(east);
        Check(inward==1&&outward==1&&one.Player==a,"Walk back into village");
        one.Move(west);
        Check(one.Interact(first.Id)&&outward==2&&inward==1,"Click sign from the next tile");
        Console.WriteLine("PASS walk-on in both directions, no landing bounce, click fallback");
        var owner=new MainWindow();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var type=typeof(MainWindow).GetNestedType("DungeonWorkspace",BindingFlags.NonPublic)!;
        var ws=Activator.CreateInstance(type,flags,null,[owner],null)!;
        object? Call(string name,params object[] args)=>type.GetMethod(name,flags)!.Invoke(ws,args);
        typeof(MainWindow).GetField("dungeonProject",flags)!.SetValue(owner,saved);
        Call("OpenMapRecord",village);
        foreach (var subject in new object[]{new DungeonObject(),new DungeonEncounter{Name="Scouts"}})
        {
            var settings=(StackPanel)Call("RespawnSettings",subject)!;
            settings.Measure(new Size(340,220));settings.Arrange(new Rect(0,0,340,220));
            var field=((StackPanel)settings.Children[0]).Children.OfType<TextBox>().Single();
            field.Dispatcher.Invoke(() => {},System.Windows.Threading.DispatcherPriority.DataBind);
            Check(field.Text=="300",$"Inspector default timer {field.DataContext?.GetType()} received '{field.Text}' ({field.GetBindingExpression(TextBox.TextProperty)?.Status})");
            field.SetCurrentValue(TextBox.TextProperty,"0");
            field.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            Check(subject is DungeonObject{RespawnSeconds:0} or DungeonEncounter{RespawnSeconds:0},"Inspector zero timer");
        }
        Console.WriteLine("PASS solo and grouped respawn inspector bindings");
        var resources=new StackPanel();
        var resource=new DungeonObject{Kind=DungeonObjectKind.Harvest,Prize=new(){Profession="mining",Charges=3}};
        Call("RewardSettings",resources,new DungeonDefinition{Zone=new()},resource);
        resources.Measure(new Size(340,900));resources.Arrange(new Rect(0,0,340,900));
        resources.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.DataBind);
        var fields=resources.Children.OfType<StackPanel>().Single(p=>ReferenceEquals(p.DataContext,resource.Prize)).Children
            .OfType<StackPanel>().SelectMany(p=>p.Children.OfType<TextBox>()).ToDictionary(t=>t.GetBindingExpression(TextBox.TextProperty)!.ParentBinding.Path.Path);
        Check(fields["ZoneHarvestLimit"].Text=="0"&&fields["ZoneDelay"].Text=="120"&&!fields.ContainsKey("Charges"),"zone harvest inspector defaults");
        fields["ZoneDelay"].SetCurrentValue(TextBox.TextProperty,"90");
        fields["ZoneDelay"].GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Check(resource.Prize!.Respawn==90&&resource.Prize.Charges==3,"zone timer binding");
        Console.WriteLine("PASS harvest inspector unlimited and timer");
        var cache=new DungeonObject{Kind=DungeonObjectKind.Chest,Prize=new(){Gold=10,Minimum=0,Maximum=0}};
        foreach(bool zoneMode in new[]{true,false}){
            var box=new StackPanel();
            Call("RewardSettings",box,new DungeonDefinition{Zone=zoneMode?new AdventureZone():null},cache);
            box.Measure(new Size(340,900));box.Arrange(new Rect(0,0,340,900));
            box.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.DataBind);
            var timer=box.Children.OfType<StackPanel>().Single(p=>ReferenceEquals(p.DataContext,cache.Prize)).Children
                .OfType<StackPanel>().SelectMany(p=>p.Children.OfType<TextBox>()).SingleOrDefault(t=>t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path=="TimedChestSeconds");
            Check(zoneMode ? timer?.Text=="1800" : timer==null,"chest inspector scope");
            if(timer==null)continue;
            timer.SetCurrentValue(TextBox.TextProperty,"0");timer.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
            Check(cache.Prize!.ChestDelay==0&&cache.Prize.Error(false)!=null,"invalid zero in timed mode");
        }
        Console.WriteLine("PASS personal chest inspector and dungeon controls");
        var canvas=(DungeonCanvas)type.GetField("canvas",flags)!.GetValue(ws)!;
        canvas.Artwork=(id,index)=>images.Tile(sheet.Asset,index);
        var ui=(DockPanel)Call("BuildTravel",village,new Action(()=>{}))!;
        var boards=((Panel)ui.Children[2]).Children.OfType<DungeonCanvas>().ToArray();
        ui.Measure(new Size(940,600));ui.Arrange(new Rect(0,0,940,600));
        foreach(var board in boards)board.Fit();
        boards[0].PressCell!(a,true);boards[1].PressCell!(b,true);
        Shot(ui,940,600,"Linked-maps.png");
        Check(boards[0].Selection==a&&boards[1].Selection==b,"Endpoint picking");
        Call("BeginTravelTest",village,one);
        canvas.Playtest=one;
        Call("OnCell",a,true);
        Check(canvas.Dungeon==market&&canvas.Playtest?.Player==b,"Market transfer");
        Call("OnCell",b,true);
        Check(canvas.Dungeon==village&&canvas.Playtest==one,"Lost the original village");
        Call("StopPreview");
        market.Zone=new(55,50);
        Check(MapTravel.Errors(market,saved).Any(),"Cap validation");
        market.Zone=new(20,35,false);
        market.Objects.Remove(second);
        Check(MapTravel.Errors(village,saved).Any(),"Missing return marker");
        var orphan=MapTravel.Routes(market,saved).Single();
        Check(orphan.Local==null&&orphan.Remote==first,"Incoming orphan visible from either side");
        var oldId=first.Id;
        MapTravel.Connect(orphan,b,a);
        Check(first.Id==oldId&&!MapTravel.Errors(market,saved).Any()&&!MapTravel.Errors(village,saved).Any(),"Recreate one end");
        var paired=MapTravel.Routes(village,saved).Single();
        var back=paired.Remote!;
        var oldName=back.Name;var oldBackId=back.Id;
        var exit=market.Exit;
        market.Exit=b;
        Check(paired.Issue()!.Contains("Map exit")&&paired.Issue()!.Contains(market.Name),"Explain the other map's obstruction");
        var next=MapTravel.Nearest(market,b,back);
        Check(next!=null&&MapTravel.Free(market,next.Value)&&back.Cell==b,"Non-mutating repair suggestion");
        bool refused=false;
        try{MapTravel.Connect(paired,a,b);}catch(InvalidOperationException){refused=true;}
        Check(refused&&first.Cell==a&&back.Cell==b,"No partial update");
        MapTravel.Connect(paired,a,next!.Value);
        Check(back.Id==oldBackId&&back.Name==oldName&&first.Passage!.Landing==back.Id&&paired.Issue()==null,"Moving retains reference and name");
        market.Exit=exit;
        var fileArg=Environment.GetCommandLineArgs().Skip(2).FirstOrDefault();
        if(fileArg!=null){
            var live=ContentFiles.OpenDraft(fileArg);
            var maps=live.Dungeons!;
            var start=maps.Dungeons.First(m=>MapTravel.Routes(m,maps).Any(x=>x.Issue()!=null));
            typeof(MainWindow).GetField("dungeonProject",flags)!.SetValue(owner,maps);
            Call("OpenMapRecord",start);
            bool applied=false;
            var dialog=(DockPanel)Call("BuildTravel",start,new Action(()=>applied=true))!;
            static IEnumerable<FrameworkElement> All(FrameworkElement x){
                yield return x;
                if(x is Panel panel)foreach(FrameworkElement child in panel.Children)foreach(var item in All(child))yield return item;
            }
            Button Find(string part)=>All(dialog).OfType<Button>().Single(x=>x.Content.ToString()!.Contains(part));
            void Click(string label)=>Find(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var controls=All(dialog).OfType<ComboBox>().ToArray();
            var pick=controls.First();
            Check(!Find("Repair link").IsEnabled,"Unsafe repair disabled");
            Shot(dialog,1070,725,"Needs-repair.png");
            Click("Suggest safe");
            Check(Find("Repair link").IsEnabled&&!applied,"Suggestion ready for review");
            Shot(dialog,1070,725,"Suggested.png");
            Click("+ New");
            Check(!Find("Create two-way").IsEnabled&&controls.Last().IsEnabled,"New link starts with empty selection");
            Check(controls.Last().Items.OfType<ComboBoxItem>().All(o=>((DungeonDefinition)o.Tag).Arena==null),"Arena excluded");
            Shot(dialog,870,600,"New-link.png");
            pick.SelectedIndex=0;
            Click("Suggest safe");Click("Repair link");
            Check(applied,"Repair action");
            var help=All(dialog).OfType<Expander>().Single(t=>t.Header.ToString()=="How to link maps");
            help.IsExpanded=true;Shot(dialog,900,600,"Link-guide.png");help.IsExpanded=false;
            foreach(var map in maps.Dungeons.Where(d=>d.Zone!=null)){
                var issues=DungeonFiles.Check(map,maps,live.Working,images);
                Check(issues.Count==0,string.Join(" / ",issues));
                DungeonFiles.Export("preview-"+map.Id+".zip",map,maps,live.Baseline,live.Working,images);
                foreach(var route in MapTravel.Routes(map,maps))Console.WriteLine($"{map.Name} ({route.Local!.Cell}) to {route.Name} ({route.Remote!.Cell})");
            }
            var add=(DockPanel)Call("BuildTravel",start,new Action(()=>{}))!;
            var pairBoards=((Panel)add.Children[2]).Children.OfType<DungeonCanvas>().ToArray();
            var create=All(add).OfType<Button>().Single(btn=>btn.Content.ToString()=="+ New link");
            create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var secondMap=pairBoards[1].Dungeon!;
            var count=start.Objects.Count;var otherCount=secondMap.Objects.Count;
            pairBoards[0].PressCell!(Near(start,8,10),true);
            pairBoards[1].PressCell!(Near(secondMap,12,12),true);
            var commit=All(add).OfType<Button>().Single(o=>o.Content.ToString()!.Contains("Create two-way"));
            Check(commit.IsEnabled,"Clear placement enables creation");
            commit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(start.Objects.Count==count+1&&secondMap.Objects.Count==otherCount+1,"Both travel markers created");
            void CheckHistory(bool redo){
                Call("RestoreHistory",redo);
                Check(maps.Dungeons.Single(m=>m.Id==start.Id).Objects.Count==count+(redo?1:0)&&
                    maps.Dungeons.Single(m=>m.Id==secondMap.Id).Objects.Count==otherCount+(redo?1:0),"Both marker histories");
                Check(!maps.Dungeons.Any(m=>MapTravel.Errors(m,maps).Any()),"History preserves reciprocal references");
            }
            CheckHistory(false);CheckHistory(true);
        }
        Console.WriteLine("PASS linked village and market, round trip, range, caps, missing destination and separate exports.");
    }
}

using IRLMMO.GameEditor;
using IRLMMO.Visuals;
using IRLMMO.Publishing;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Controls;

internal partial class SceneCheck
{
    static void MultipartCheck(string copy,string android,AvatarLayer template)
    {
        var window=new GearImportWindow(copy,template);
        try{
            var draft=window.Draft;
            var body=(StackPanel)((ScrollViewer)window.Content).Content;
            var label=body.Children.OfType<TextBox>().Single();
            var sliders=body.Children.OfType<DockPanel>().SelectMany(row=>row.Children.OfType<Slider>()).ToArray();
            var restore=body.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().SelectMany(row=>row.Children.OfType<Button>())
                .Single(b=>b.Content as string=="Restore this part");
            int count=AvatarLayer.Catalogue(AvatarLayer.Load(copy)).Count();
            Check(draft.Parts.Length==3,"three-part template");
            label.Text="Multipart test";
            foreach(int i in new[]{2,0,1}){
                window.PartPicker.SelectedIndex=i;
                var (width,height)=draft.Size(i);
                var pixels=Enumerable.Repeat(unchecked((int)0xff000000)|(255<<(8*i)),width*height).ToArray();
                var bmp=BitmapSource.Create(width,height,96,96,System.Windows.Media.PixelFormats.Bgra32,null,pixels,width*4);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                var path=Path.Combine(copy,"test"+i+".png");
                using(var stream=File.Create(path))encoder.Save(stream);
                window.ImportPart(path);
                sliders[0].Value=i+1;sliders[1].Value=-i;sliders[2].Value=90+i;sliders[3].Value=3*i;
            }
            bool Contains(BitmapSource image,int i){
                var rgba=new FormatConvertedBitmap(image,System.Windows.Media.PixelFormats.Bgra32,null,0);
                var data=new int[rgba.PixelWidth*rgba.PixelHeight];
                rgba.CopyPixels(data,rgba.PixelWidth*4,0);
                return data.Contains(unchecked((int)0xff000000)|(255<<(8*i)));
            }
            void Verify(AvatarPreview loaded){
                Check(loaded.Label(draft.Skin)==label.Text && AvatarLayer.Catalogue(loaded).Count()==count+1,"one new style");
                for(int i=0;i<3;i++)Check(Contains(loaded.Part(draft.Skin,draft.Parts[i]),i),"saved artwork "+i);
            }
            foreach(int i in new[]{0,1,2}){
                window.PartPicker.SelectedIndex=i;
                Check(sliders.Select(s=>s.Value).SequenceEqual(new double[]{i+1,-i,90+i,3*i}),"restored controls "+i);
            }
            Check(label.Text=="Multipart test","retain edited label");
            Shot((FrameworkElement)window.Content,750,807,"multipart.png");
            window.Prepare();
            Verify(AvatarPreview.Load(draft.Stage));
            restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.Prepare();
            var partial=AvatarPreview.Load(draft.Stage);
            for(int i=0;i<3;i++)Check(Contains(partial.Part(draft.Skin,draft.Parts[i]),i)==(i!=2),"restore selected part only "+i);
            window.ImportPart(Path.Combine(copy,"test2.png"));
            window.PartPicker.SelectedIndex=0;
            window.Prepare();
            draft.Animate();
            var staged=AvatarPreview.Load(draft.Stage);
            Verify(staged);
            var layer=AvatarLayer.Catalogue(staged).Single(l=>l.Skin==draft.Skin);
            using(var rig=new GearMotion(android,layer,draft.Pack))rig.Frame("Walk",true,null,350).GetAwaiter().GetResult();
            draft.Save();
            Verify(AvatarLayer.Load(copy));
            var icon=GearDraft.Read(draft.IconFile);
            Check(icon.PixelWidth==128 && Enumerable.Range(0,3).All(i=>Contains(icon,i)),"complete garment icon");
            Console.WriteLine("PASS multipart switch, restore, preview, walk, save, reopen and composite icon");
        }finally{window.Close();}
    }

    static void EarlierStylesCheck(AvatarLayer template){
        var earlier=template with{EarlierVersion=true};
        var old=new AuditRow("LayerLab","a","Old",template.Label,earlier);
        var assigned=new AuditRow("LayerLab","b","Assigned",template.Label,earlier);
        assigned.UsedBy.Add(new AuditLink(null,"Test item"));
        var current=new AuditRow("LayerLab","c","Current",template.Label,template);
        var view=new LibraryView("Browse art",[old,assigned,current],_=>{},grid:true);
        AuditRow[] Visible()=>view.Tiles.ItemsSource.Cast<AuditRow[]>().SelectMany(chunk=>chunk).ToArray();
        Check(Visible().SequenceEqual(new[]{assigned,current}),"only unassigned earlier styles folded");
        var toggle=view.Tools.Children.OfType<Button>().Single(b=>b.Content as string=="Show earlier styles");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Visible().Length==3,"show earlier styles");
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Visible().Length==2,"hide earlier styles");
        Console.WriteLine("PASS earlier style visibility and recovery");
    }

    static void GearCheck(string android)
    {
        var studioDoc=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,"Windows.editor.json"));
        var scene=new CombatCanvas{Roots=studioDoc.Nodes,Art=studioDoc.Decode(),Clean=true};
        foreach(var (vw,vh) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
            scene.Preview=new(State:"Appearance studio",Width:vw,Height:vh);
            scene.Compose();
            var controls=scene.VisibleParts.Where(p=>p.Part.Id.StartsWith("styleRoom_")).ToArray();
            Check(controls.Length==14 && controls.All(c=>c.Box.Left>=0 && c.Box.Top>=0 && c.Box.Right<=vw+1 && c.Box.Bottom<=vh+1),"studio controls "+vw+" "+controls.Length);
            Check(!controls.Any(c=>controls.Any(other=>other!=c && Rect.Intersect(c.Box,other.Box) is {Width:>1,Height:>1})),"studio overlap "+vw);
            Shot(scene,vw,vh,"styleRoom-"+vw+".png");
        }
        var art=AvatarLayer.Load(android);
        var all=AvatarLayer.Catalogue(art).Where(l=>l.Equipment).ToArray();
        foreach(var hand in new[]{"gearLeftStyle","gearRightStyle"}){
            var custom=all.Single(l=>l.Key==hand && l.Style==1000);
            Check(custom.Name==(hand=="gearLeftStyle"?"Christmas Wreath":"Giant Candy Cane"),"custom style label");
            using var rig=new GearMotion(android,custom);
            var shot=rig.Frame("Idle",false,null).GetAwaiter().GetResult();
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(shot));
            using var pngStream=File.Create(hand+".png");enc.Save(pngStream);
        }
        var temp=Directory.CreateTempSubdirectory("irl-test-");
        try{
            var copy=Path.Combine(temp.FullName,"Android");
            string rel=Path.Combine("app","src","main","assets","avatar","layerlab");
            foreach(var name in new[]{"config","tools",rel})Directory.CreateDirectory(Path.Combine(copy,name));
            foreach(var f in new[]{"config/avatar.sha256","tools/ActorPacks.java"})File.Copy(Path.Combine(android,f),Path.Combine(copy,f));
            foreach(var srcPath in Directory.EnumerateFiles(Path.Combine(android,rel)))File.Copy(srcPath,Path.Combine(copy,rel,Path.GetFileName(srcPath)));
            var axeTemplate=all.Single(l=>l.Key=="gearRightStyle" && l.Style==17);
            using var staged=new GearDraft(copy,axeTemplate);
            using var stale=new GearDraft(copy,axeTemplate);
            var bitmap=art.Part(axeTemplate.Skin,staged.Parts[0]);
            var (w,h)=staged.Size(0);
            var fitted=GearDraft.Fit(bitmap,w,h,4,-2,83,22);
            staged.Prepare("Workshop test",0,fitted);
            stale.Prepare("Conflict",0,fitted);
            staged.Animate();
            var result=AvatarLayer.Catalogue(AvatarPreview.Load(staged.Stage)).Single(l=>l.Skin==staged.Skin);
            Check(!all.Any(l=>l.Skin==result.Skin) && result.Style>=1000 && result.Name=="Workshop test","new style");
            using(var rig=new GearMotion(android,result,staged.Pack))rig.Frame("Attack1",false,null).GetAwaiter().GetResult();
            var dir=staged.Save();
            Check(GearDraft.Read(staged.IconFile).PixelWidth==128,"inventory icon export");
            var meshLayer=all.Single(l=>l.Key=="bottomStyle" && l.Style==0);
            using(var mesh=new GearDraft(copy,meshLayer){FirstPage=1}){
                int p=Enumerable.Range(0,mesh.Parts.Length).First(mesh.Mesh);
                var (mw,mh)=mesh.Size(p);
                mesh.Prepare("Mesh test",p,GearDraft.Fit(art.Part(meshLayer.Skin,mesh.Parts[p]),mw,mh,0,0,100,0));
                mesh.Animate();
                var bottom=AvatarLayer.Catalogue(AvatarPreview.Load(mesh.Stage)).Single(l=>l.Skin==mesh.Skin);
                using var walk=new GearMotion(android,bottom,mesh.Pack);
                var rendered=walk.Frame("Walk",true,null,350).GetAwaiter().GetResult();
                Check(rendered.PixelHeight==340 && GearDraft.Read(Path.Combine(mesh.Stage,"custom_equipment2.png")).PixelWidth==1024,"linked mesh on page two");
            }
            Check(File.Exists(Path.Combine(dir,"custom_equipment.png")) && AvatarLayer.Load(copy).Label(result.Skin)==result.Name,"save, backup and reopen");
            try{stale.Save();throw new Exception("Stale save allowed");}catch(IOException){}
            Console.WriteLine("PASS custom equipment preview, save, backup and stale draft rejection");
            EarlierStylesCheck(meshLayer);
            MultipartCheck(copy,android,all.Single(l=>l.Key=="bottomStyle" && l.Style==47));
        }finally{AvatarPreview.Invalidate();temp.Delete(true);}
        Check(SeasonalLibrary.All.Count==16,"all holidays");
        foreach(var preset in SeasonalLibrary.All)Check(EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(preset.Value)) && ActorEffect.Read(JsonSerializer.SerializeToNode(preset.Value))==preset.Value,preset.Key);
        var cycle=EquipmentProfile.Plain with{TintTo="#AA9933",Effect=SeasonalLibrary.All["Easter / Butterflies"]};
        Check(EquipmentArt.ValidProfile(JsonSerializer.SerializeToElement(cycle.For(all.First())),all.First().Key,all.First().Style),"cycling tint with multiple effects");
        var local=new ContentSnapshot{AdditionalFields=new()};
        var butterfly=JsonSerializer.SerializeToElement(cycle.Effect);
        Check(WorldReview.AlignmentIssue(default,butterfly,local)?.Contains("worldEffectWorkshopV1")==true,"workshop publish gate");
        local.AdditionalFields["worldEffectWorkshopV1"]=JsonSerializer.SerializeToElement(true);
        local.AdditionalFields["worldAdvancedEffectsV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.AlignmentIssue(default,butterfly,local)==null,"workshop publish enabled");
        var scratch=Path.Combine(Environment.CurrentDirectory,"variant-test.json");
        File.WriteAllText(scratch,"""{"entries":[{"visualAssetKey":"pet.bat","displayName":"Bat"}]}""");
        var rules=new[]{new MaterialSwap("#908070","#D1283F",52)};
        new CreatureEffectEdit(scratch,"pet.bat",Environment.CurrentDirectory).Duplicate("rose","Rose",rules,120,SeasonalLibrary.All.Values.First());
        var expanded=MaterialSwap.Expand(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(scratch))!.AsObject());
        Check(expanded["entries"]!.AsArray().Count==2 && expanded["entries"]![1]!["variantOf"]!.ToString()=="pet.bat" && expanded["entries"]![0]!["materials"]==null,"variant on original animation");
        var creatureWindow=new VariationWindow(android,"pet.bat");
        Shot((FrameworkElement)creatureWindow.Content,950,730,"creature-variation.png");creatureWindow.Close();
        var book=new ActorBook(android);
        var idle=book.Open("pet.bat","idle").At(0);
        var paletteWindow=new MaterialsWindow(idle,rules);
        Shot((FrameworkElement)paletteWindow.Content,840,600,"materials.png");paletteWindow.Close();
        var testRoom=new LookSandbox(android,art);
        Shot((FrameworkElement)testRoom.Content,1160,755,"sandbox.png");
        var screen=(FrameworkElement)testRoom.Content;
        var previousContext=System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try{testRoom.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));}
        finally{System.Threading.SynchronizationContext.SetSynchronizationContext(previousContext);}
        var until=DateTime.UtcNow.AddSeconds(12);
        while(testRoom.Hero.Source==null && testRoom.Error==null && DateTime.UtcNow<until){
            var frame=new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>frame.Continue=false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);System.Threading.Thread.Sleep(10);
        }
        Check(testRoom.Hero.Source!=null && testRoom.Actors.Count(a=>a.Frames!=null)==2,"equipped sandbox "+testRoom.Error+" frame="+testRoom.LastFrame?.Status+" "+testRoom.LastFrame?.Exception+" actors="+testRoom.Actors.Count(a=>a.Frames!=null));
        Shot(screen,1160,755,"sandbox.png");testRoom.Close();
        var look=EquipmentProfile.Examples["Ember"];
        var source=new ContentSnapshot{Source="IRLMMO GameServer",AdditionalFields=new(){
            ["worldFieldVersion"]=JsonSerializer.SerializeToElement(WorldFields.CatalogueVersion),
            ["worldCreation"]=JsonSerializer.SerializeToElement(true),
            ["worldEquipmentVisuals"]=JsonSerializer.SerializeToElement(true)
        }};
        var item=new Item{Id="fixture.plate",Name="Emberguard cuirass"};
        MainWindow.StartWorldRecord(item,source);
        item.ItemType="armor";item.EquipmentSlot="chest";
        var layer=all.Single(l=>l.Key=="topStyle" && l.Style==22);
        JsonElement ItemData()=>JsonSerializer.SerializeToElement(item,WorldReview.Json);
        item.AssignLayer(layer);
        var plain=ItemData();
        item.AssignLayer(layer,look);
        var dyed=ItemData();
        Check(EquipmentProfile.Read(JsonSerializer.Deserialize<Item>(dyed.GetRawText(),WorldReview.Json)!)==look,"draft round trip");
        Check(WorldReview.VisualIssue(plain,dyed,source)?.Contains("worldEquipmentProfilesV1")==true,"R5 protection");
        source.AdditionalFields["worldEquipmentProfilesV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.VisualIssue(plain,dyed,source)==null,"R6 update");
        var before=ContentFiles.Copy(source);
        before.Items.Add(JsonSerializer.Deserialize<Item>(plain.GetRawText(),WorldReview.Json)!);
        var draft=ContentFiles.Copy(before);
        draft.Items[0].AssignLayer(layer,look);
        var edits=WorldReview.Combine(WorldReview.Build(before,draft,[],MainWindow.DefaultAwards()));
        Check(edits.Length==1 && edits[0].Field==EquipmentArt.Path && edits[0].After.TryGetProperty("equipmentVisuals",out _),"atomic profile publication");
        Check(WorldReview.CheckPackInputs(edits,android,null).SetEquals(["avatar.irlpak"]),"avatar dependency");
        item.AssignLayer(layer);
        Check(JsonElement.DeepEquals(plain,ItemData()),"restore base artwork");
        item.AssignLayer(null);
        Check(!AvatarLayer.Overrides(item).Any() && EquipmentProfile.Read(item)==null,"reset equipment");
        foreach(var slot in new[]{"head","face","back","hands","chest","legs","feet","main_hand","off_hand"})
        foreach(var key in EquipmentArt.Keys(slot)){
            var other=all.First(l=>l.Key==key);
            var type=slot=="main_hand"?"weapon":"armor";
            var data=look.For(other);
            Check(EquipmentArt.ValidProfile(JsonSerializer.SerializeToElement(data),key,other.Style),"compatible profile "+slot);
            var style=new System.Text.Json.Nodes.JsonObject{[key]=other.Style,["equipmentVisuals"]=data};
            Check(EquipmentArt.Error(type,slot,JsonSerializer.SerializeToElement(style))==null,"profile accepted "+slot);
            data[key]!["periodMs"]=0;
            Check(EquipmentArt.Error(type,slot,JsonSerializer.SerializeToElement(style))!=null,"invalid period "+slot);
        }
        var file=Path.GetFullPath("test-"+Guid.NewGuid().ToString("N")+".json");
        var store=new GearPresets(file);
        store.Change("Local",look);
        Check(store.Load()["Local"]==look,"load saved preset");
        store.Change("Local",null);
        Check(store.Load().Count==0,"delete preset");
        var window=new EquipmentStudio(android,art,layer,item.Name,look,file);
        window.Hex.Text="#gg";
        Check(!window.Confirm.IsEnabled,"invalid hex");
        window.Hex.Text="#3388FF";
        Check(window.Confirm.IsEnabled && window.Red.Value==51,"hex to channel");
        window.Library.SelectedItem="Glacier";
        Check(window.Depth.Value==30 && window.Strength.Value==95,"preset selection");
        window.Library.SelectedItem="Ember";
        window.PresetName.Text="My warm colour";
        window.Save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(store.Load()["My warm colour"]==look && window.Delete.IsEnabled,"save copy from editor");
        window.Library.SelectedItem="Glacier";
        window.Library.SelectedItem="My warm colour";
        Check(window.Hex.Text==look.Color,"select copied preset");
        window.Zoom.Value=130;
        using(var motion=new GearMotion(android,layer)){
            var original=motion.Frame("Idle",false,null).GetAwaiter().GetResult();
            var custom=motion.Frame("Idle",false,look.For(layer)).GetAwaiter().GetResult();
            static byte[] Pixels(BitmapSource b){var data=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(data,b.PixelWidth*4,0);return data;}
            var a=Pixels(original);var b=Pixels(custom);
            Check(!a.SequenceEqual(b) && a.Where((_,i)=>i%4==3).SequenceEqual(b.Where((_,i)=>i%4==3)),"matched geometry, distinct RGB");
            window.Before.Source=original;window.After.Source=custom;
            window.Playback.Text="Animated preview   ·   Windows avatar pack";
            Shot((FrameworkElement)window.Content,1024,720,"equipment-studio.png");
            Check(!Pixels(motion.Frame("Walk",true,look.For(layer)).GetAwaiter().GetResult()).SequenceEqual(b),"turn and walk");
        }
        var effect=new ActorEffect("fire","#FF591C",0,0,130,100,95,12,false);
        var flames=EquipmentProfile.Plain with{Effect=effect};
        item.AssignLayer(layer,flames);
        Check(EquipmentProfile.Read(item)==flames,"effect-only definition survives round trip");
        Check(WorldReview.VisualIssue(plain,ItemData(),source)?.Contains("V2")==true,"block on v1");
        source.AdditionalFields["worldEquipmentProfilesV2"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.VisualIssue(plain,ItemData(),source)==null,"v2 enabled");
        store.Change("Flame",flames);
        Check(store.Load()["Flame"]==flames,"effect preset");
        window.Tabs.SelectedIndex=1;
        window.Effects.Kind.SelectedItem="Fire";
        window.Effects.Move(14,-8);
        Check(window.Effects.Value is {Kind:"fire",X:14,Y:-8},"graphical offsets");
        window.Effects.Hex.Text="bad";
        Check(!window.Confirm.IsEnabled,"bad effect colour");
        window.Effects.Hex.Text="#FF591C";
        Check(window.Confirm.IsEnabled,"valid effect colour");
        window.TintPicker.Choose(180,1,1);
        Check(window.Hex.Text=="#00FFFF" && window.Green.Value==255 && window.Red.Value==0,"HSV tint to RGB");
        window.Hex.Text="#3456BC";
        Check(window.TintPicker.Hex=="#3456BC","hex updates tint picker");
        window.Effects.Picker.Choose(300,1,1);
        Check(window.Effects.Hex.Text=="#FF00FF" && window.Effects.Value?.Color=="#FF00FF","HSV effect");
        window.Effects.Rotation.Value=-90;
        Check(window.Effects.Value?.Rotation==-90,"angle slider");
        window.Close();
        var weapon=all.Single(l=>l.Key=="gearRightStyle" && l.Style==EquipmentStudio.SampleSwordStyle);
        var potion=new EquipmentStudio(android,art,weapon,"Alchemist’s fire",flames,file);
        potion.ConfigureCoating(null);
        Check(potion.Coating is {Element:"none",BonusDamage:0},"visual alone cannot deal damage");
        potion.ElementChoice!.SelectedItem="fire";potion.Damage!.Value=5;
        var coating=potion.Coating!;
        Check(coating is {Element:"fire",BonusDamage:5,DurationMinutes:30},"bonus settings");
        var consumable=new Item{Id="fixture.oil",Name="Test oil"};
        MainWindow.StartWorldRecord(consumable,source);consumable.ItemType="consumable";
        source.Items.Add(consumable);
        var edited=ContentFiles.Copy(source);edited.Items.Single().SetCoating(coating);
        List<WorldGroup> Groups()=>WorldReview.Build(source,edited,[],MainWindow.DefaultAwards());
        Check(Groups().Single().Reason?.Contains("worldWeaponCoatingsV1")==true,"block unsupported coating");
        source.AdditionalFields["worldWeaponCoatingsV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.Combine(Groups()).Single().Field=="server/weaponCoating","coating publication is atomic");
        foreach(var bad in new[]{coating with{BonusDamage=0},coating with{Element="none"},coating with{DurationMinutes=0},
            coating with{BonusDamage=1001},coating with{DurationMinutes=241},coating with{Element="unlisted"}})
            Check(WeaponCoating.Read(JsonSerializer.SerializeToElement(bad,WorldReview.Json))==null,"invalid coating rejected");
        var empty=ContentFiles.Copy(source);
        empty.Items.Clear();
        List<WorldGroup> Changes(ContentSnapshot old,ContentSnapshot next)=>WorldReview.Build(old,next,[],MainWindow.DefaultAwards());
        Check(Changes(empty,source).Single().Reason?.Contains("needs a weapon coating")==true,"prevent incomplete consumable creation");
        var created=WorldReview.Combine(Changes(empty,edited)).Single();
        Check(created.Field=="create" && WeaponCoating.Read(created.After.GetProperty("server").GetProperty("weaponCoating"))==coating,
            "new consumable keeps the complete definition");
        edited.AdditionalFields!["worldWeaponCoatingsV1"]=JsonSerializer.SerializeToElement(true);
        var removed=WorldReview.Combine(Changes(edited,source)).Single();
        Check(removed.Field=="server/weaponCoating" && removed.After.ValueKind==JsonValueKind.Null,"clear existing coating");
        edited.AdditionalFields.Remove("worldWeaponCoatingsV1");
        Check(Changes(edited,source).Single().Reason?.Contains("worldWeaponCoatingsV1")==true,"unsupported removal blocked");
        using(var weaponMotion=new GearMotion(android,weapon)){
            var original=weaponMotion.Frame("Idle",false,null).GetAwaiter().GetResult();
            var custom=weaponMotion.Frame("Idle",false,flames.For(weapon)).GetAwaiter().GetResult();
            var pixels=new byte[custom.PixelWidth*custom.PixelHeight*4];
            custom.CopyPixels(pixels,custom.PixelWidth*4,0);
            var flameColumns=Enumerable.Range(0,pixels.Length/4)
                .Where(i=>i%custom.PixelWidth<custom.PixelWidth*.39 && pixels[i*4+2]>170 && pixels[i*4+1]<140 && pixels[i*4]<70)
                .Select(i=>i%custom.PixelWidth).Distinct().Count();
            Check(flameColumns>72,"fire covers the real sword blade, observed columns "+flameColumns);
            potion.Before.Source=original;potion.After.Source=custom;
            potion.Playback.Text="Animated weapon preview";
            Shot((FrameworkElement)potion.Content,1040,792,"fire.png");
            potion.Tabs.SelectedIndex=2;
            Shot((FrameworkElement)potion.Content,1040,792,"potion.png");
        }
        potion.Effects.Kind.SelectedIndex=0;
        Check(!potion.Confirm.IsEnabled && potion.Coating==null,"reject empty effect");
        potion.Library.SelectedItem="Flame";
        Check(potion.Confirm.IsEnabled && potion.Coating==coating,"visual preset preserves bonus");
        potion.ElementChoice.SelectedItem="none";
        Check(potion.Coating is {BonusDamage:0} && !potion.Damage.IsEnabled,"cosmetic reset");
        potion.Effects.Rotation.Value=25;
        potion.Effects.FireLength.Value=65;
        Check(potion.Coating?.Effect is {Rotation:25,FireLength:65},"coating keeps alignment");
        potion.Close();
        var axe=all.Single(l=>l.Key=="gearRightStyle" && l.Style==17);
        var aligned=flames with{Effect=effect with{X=-20,Y=-21,Rotation=12,FireLength=95,Size=85}};
        Check(JsonSerializer.SerializeToElement(effect).EnumerateObject().Count()==9,"legacy effect shape");
        Check(!EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(effect with{Rotation=181})),"rotation limit");
        Check(!EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(effect with{FireLength=9}),true),"fire length limit");
        store.Change("Test alignment",aligned);
        Check(store.Load()["Test alignment"]==aligned,"preset angle and length");
        item.ItemType="weapon";item.EquipmentSlot="main_hand";item.AssignLayer(axe,aligned);
        Check(EquipmentProfile.Read(item)==aligned,"aligned gear survives round trip");
        Check(WorldReview.VisualIssue(null,ItemData(),source)?.Contains("worldEffectAlignmentV1")==true,"alignment gate");
        source.AdditionalFields["worldEffectAlignmentV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.VisualIssue(null,ItemData(),source)==null,"alignment supported");
        var advanced=aligned with{Effect=aligned.Effect! with{Curve=32,CoreColor="#FFCC11",
            Second=effect with{Kind="snow",AttackOnly=true,Behind=true}}};
        var newHand=all.Single(l=>l.Key=="gearRightStyle" && l.Style==1000);
        item.AssignLayer(newHand,advanced);
        Check(WorldReview.VisualIssue(null,ItemData(),source)?.Contains("worldCustomEquipmentV1")==true,"custom capability");
        source.AdditionalFields["worldCustomEquipmentV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.VisualIssue(null,ItemData(),source)?.Contains("worldAdvancedEffectsV1")==true,"advanced capability");
        source.AdditionalFields["worldAdvancedEffectsV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.VisualIssue(null,ItemData(),source)==null && EquipmentProfile.Read(item)==advanced,"custom two-layer round trip");
        var effects=new EffectControls{Weapon=true};
        effects.Set(advanced.Effect);
        Check(effects.Value==advanced.Effect,"advanced controls round trip");
        Check(!EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(advanced.Effect! with{Second=advanced.Effect}),true),"nested layers rejected");
        foreach(var seasonal in new[]{"hearts","snow","leaves","bats","bubbles"}){
            var fx=effect with{Kind=seasonal};
            Check(ActorEffect.Read(JsonSerializer.SerializeToNode(fx))==fx && EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(fx)),"seasonal effect "+seasonal);
        }
        item.AssignLayer(axe,aligned);
        store.Change("Test alignment",null);
        var axes=new EquipmentStudio(android,art,axe,"Ember axe",null,file);
        axes.Library.SelectedItem="Axe edge";
        Check(axes.Effects.Value==aligned.Effect && axes.Tabs.SelectedIndex==1 && !axes.Delete.IsEnabled,"axe sample applied");
        axes.Effects.Hex.Text="#207ABA";
        Check(axes.Effects.Picker.Hex=="#207ABA","effect hex updates HSV");
        axes.Library.SelectedItem="Axe edge";
        Check(axes.Effects.Value==aligned.Effect,"sample restored");
        axes.Zoom.Value=115;
        using(var motion=new GearMotion(android,axe)){
            axes.Before.Source=motion.Frame("Idle",false,null).GetAwaiter().GetResult();
            var frozen=motion.Frame("Idle",false,aligned.For(axe),700).GetAwaiter().GetResult();
            Check(Math.Abs(motion.Anchor[2])+Math.Abs(motion.Anchor[3])>10,"measured axe handles");
            var replay=motion.Frame("Idle",false,aligned.For(axe),700).GetAwaiter().GetResult();
            var bytes=new byte[frozen.PixelWidth*frozen.PixelHeight*4];var again=new byte[bytes.Length];
            frozen.CopyPixels(bytes,frozen.PixelWidth*4,0);replay.CopyPixels(again,replay.PixelWidth*4,0);
            Check(bytes.SequenceEqual(again),"deterministic timeline");
            // A first frame or changing facing alone won't catch a stuck Spine transition.
            // Reuse one renderer and compare the moving body without animated effects.
            byte[] SampleClip(string clip,long ms){
                var image=motion.Frame(clip,false,null,ms).GetAwaiter().GetResult();
                var data=new byte[image.PixelWidth*image.PixelHeight*4];
                image.CopyPixels(data,image.PixelWidth*4,0);
                return data;
            }
            var idlePose=SampleClip("Idle",100);
            foreach(string clip in axes.Motion.Items){
                var start=SampleClip(clip,0);
                var nextPose=SampleClip(clip,100);
                Check(!start.SequenceEqual(nextPose),"animation frozen after switching to "+clip);
                if(clip!="Idle")Check(!idlePose.SequenceEqual(nextPose),"still showing Idle for "+clip);
            }
            Check(SampleClip("Idle",100).SequenceEqual(idlePose),"return to Idle after switching animations");
            Console.WriteLine($"PASS {axes.Motion.Items.Count} animation clips and return to Idle");
            axes.After.Source=frozen;
            axes.Playback.Text="Animated weapon preview";
            Shot((FrameworkElement)axes.Content,1090,880,"axe.png");
            axes.Tabs.SelectedIndex=0;
            Shot((FrameworkElement)axes.Content,1090,880,"tint.png");
        }
        axes.Tabs.SelectedIndex=1;
        axes.TimeBar.Value=700;
        axes.Guide.IsChecked=true;
        axes.Guide.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        try{
            axes.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            until=DateTime.UtcNow.AddSeconds(10);
            while(axes.Guides.Children.Count!=4 && DateTime.UtcNow<until){
                var next=new System.Windows.Threading.DispatcherFrame();
                axes.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>next.Continue=false));
                System.Windows.Threading.Dispatcher.PushFrame(next);System.Threading.Thread.Sleep(10);
            }
            Check(axes.Guides.Children.Count==4,"two endpoints and curve control "+axes.Playback.Text);
            Shot((FrameworkElement)axes.Content,1090,880,"handles.png");
            foreach(var clip in new[]{"Walk","Run","Attack1","Idle"}){
                var old=axes.After.Source;
                axes.Motion.SelectedItem=clip;
                Check(axes.TimeBar.Value==0 && axes.Play.Content.ToString()=="Pause","switch resumes playback "+clip);
                until=DateTime.UtcNow.AddSeconds(5);
                while((axes.After.Source==old || axes.TimeBar.Value<120) && DateTime.UtcNow<until){
                    var next=new System.Windows.Threading.DispatcherFrame();
                    axes.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>next.Continue=false));
                    System.Windows.Threading.Dispatcher.PushFrame(next);System.Threading.Thread.Sleep(10);
                }
                Check(axes.After.Source!=old && axes.TimeBar.Value>=120 && axes.Playback.Text.StartsWith("Playing"),"preview advances "+clip);
            }
        }finally{axes.Close();System.Threading.SynchronizationContext.SetSynchronizationContext(previousContext);}
        var npc=new Npc{Id="fixture.npc",Name="The enchanter"};
        MainWindow.StartWorldRecord(npc,source);source.Npcs.Add(npc);
        edited=ContentFiles.Copy(source);
        edited.Npcs.Single().Appearance.AdditionalFields=new(){["actorEffect"]=JsonSerializer.SerializeToElement(effect)};
        Check(Groups().Single().Reason?.Contains("worldActorEffectsV1")==true,"NPC publish gate");
        source.AdditionalFields["worldActorEffectsV1"]=JsonSerializer.SerializeToElement(true);
        Check(WorldReview.Combine(Groups()).Single().Field=="appearance/actorEffect","NPC effect added");
        var actor=new ActorStudio(npc.Name,art.Render(new Appearance{HairStyle=4,TopStyle=22}),effect,false,file);
        actor.Controls.Kind.SelectedItem="Orbit";
        Check(actor.Selection?.Kind=="orbit","actor effect selection");
        Shot((FrameworkElement)actor.Content,850,670,"actor.png");
        actor.Close();
        var catalogue=Path.GetFullPath("catalogue-"+Guid.NewGuid().ToString("N")+".json");
        File.WriteAllText(catalogue,"""{"entries":[{"visualAssetKey":"pet.test"},{"visualAssetKey":"enemy.other"}]}""");
        var change=new CreatureEffectEdit(catalogue,"pet.test",Environment.CurrentDirectory);
        change.Save(effect);
        Check(new CreatureEffectEdit(catalogue,"pet.test").Current==effect && new CreatureEffectEdit(catalogue,"enemy.other").Current==null,"isolated asset edit");
        try{change.Save(null);throw new Exception("stale catalogue accepted");}catch(IOException){}
        new CreatureEffectEdit(catalogue,"pet.test",Environment.CurrentDirectory).Save(null);
        Check(new CreatureEffectEdit(catalogue,"pet.test").Current==null,"shared asset reset");
        var workshop=new EquipmentStudio(android,art,all.First(l=>l.Key=="bootsStyle"),"Workshop",null,file,true);
        Check(workshop.Confirm.Visibility==Visibility.Collapsed && workshop.Secondary.Visibility==Visibility.Collapsed,"library and single colour mode");
        workshop.Close();
        Console.WriteLine("PASS gear, presets, controls, animation, sword pixels, coating creation/update/removal, NPCs, actor catalogue and capability gates");
    }
}

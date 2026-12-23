using System.Reflection;
using System.Text.Json;
using System.IO;
using IRLMMO.Publishing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void CheckCatalogueRoutes()
    {
        var draft=ContentFiles.OpenDraft(Environment.GetEnvironmentVariable("IRLMMO_TEST_DRAFT")!);
        var recovered=ContentFiles.Copy(draft.Baseline);
        recovered.AdditionalFields!["worldAwards"]=JsonSerializer.SerializeToElement(Array.Empty<object>());
        var recoveredRows=MainWindow.ResolveAwards(recovered,[]);
        Check(recoveredRows.Count==15,"An empty server override and saved catalogue must load the original achievements");
        WorldEdit[] AwardEdits()=>WorldReview.Combine(WorldReview.Build(recovered,recovered,[],recoveredRows))
            .Where(edit=>edit.Kind=="achievement").ToArray();
        Check(AwardEdits().Length==0,"Fallback definitions must not appear as edits");
        recoveredRows[0].Title="Edited first victory";
        var firstPublish=AwardEdits().Single();
        Check(firstPublish.Before.GetArrayLength()==0 && firstPublish.After.GetArrayLength()==15,"Initial publish must retain the server's actual before value");
        recovered.AdditionalFields["worldAwards"]=firstPublish.After;
        Check(MainWindow.ResolveAwards(recovered,[])[0].Title=="Edited first victory" && AwardEdits().Length==0,"Prefer live custom achievements");
        recoveredRows[0].Title="Local changes";
        Check(MainWindow.ResolveAwards(recovered,recoveredRows)[0].Title=="Local changes","Prefer nonempty draft awards");
        Console.WriteLine("PASS empty catalogue recovery, first publish, custom baseline and local draft");
        var metadata=draft.Baseline.AdditionalFields!;
        metadata.Remove("worldFieldVersion");
        var alien=draft.Baseline.Enemies.First(x=>x.Id=="alien_wizard");
        RecordDelivery Delivery(ContentRecord row)=>new(draft.Baseline,row,_=>false);
        Check(Delivery(alien).For(alien,"FactionKey").Kind==DeliveryKind.Manual,"Old server must not be offered an expanded change");
        metadata["worldFieldVersion"]=JsonSerializer.SerializeToElement(WorldFields.CatalogueVersion);
        if(Environment.GetEnvironmentVariable("IRLMMO_CREATION_ART") is {} android)CheckCreation(draft.Baseline,android);
        var proposed=ContentFiles.Copy(draft.Baseline);
        var mentor=proposed.Npcs.First(n=>n.Id=="bard_mentor_seren_chordwell");
        mentor.InteractionRadiusMeters=16;
        mentor.CanInspect=false;
        var brand=proposed.Items.First(i=>i.Id=="abyssal_brand");
        brand.Category="material";brand.Rarity="rare";brand.VendorPurchaseValue=3100;
        var wizard=proposed.Enemies.First(e=>e.Id=="alien_wizard");
        wizard.Rank="elite";wizard.FactionKey="beast";wizard.DefaultDisposition="neutral";
        var quest=proposed.Quests.First(q=>q.Id=="a_light_beyond_the_veil");
        quest.MinimumActiveClassLevel=10;quest.MailOverflowRewards=false;
        quest.Conditions.First(r=>r.Kind=="hasItem").Amount+=2;
        var tavern=proposed.Quests.First(q=>q.Id=="a_seat_at_the_tavern");
        tavern.RotationGroup="tavern";tavern.Cadence="Weekly";
        tavern.OfferNpcId=mentor.Id;tavern.TurnInNpcId=mentor.Id;
        tavern.Rewards[0].Amount=2;
        var groups=WorldReview.Build(draft.Baseline,proposed,[],MainWindow.DefaultAwards());
        foreach(var blocked in groups.Where(g=>g.Reason!=null)) Console.WriteLine(blocked.Caption+" "+blocked.Reason);
        Check(groups.All(g=>g.Reason==null),"Unexpected manual group in expanded catalogue");
        var edits=WorldReview.Combine(groups).Where(e=>e.Kind!="achievement").ToArray();
        Check(edits.Length==16,"Expected sixteen field edits, got "+edits.Length);
        File.WriteAllText("catalogue-edits.json",JsonSerializer.Serialize(edits,WorldReview.Json));
        Console.WriteLine("PASS publishing preview from draft copy, "+edits.Length+" edits");
        var award=Delivery(quest);
        Check(award.For(quest.Objectives.First(),"Amount").Kind==DeliveryKind.Manual &&
            award.For(quest.Conditions.First(r=>r.Kind=="hasItem"),"Amount").Kind==DeliveryKind.Server,"Derived quest count");
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var editor=new MainWindow();
        object? Field(string name)=>typeof(MainWindow).GetField(name,flags)!.GetValue(editor);
        object? Call(string name,params object?[] args)=>typeof(MainWindow).GetMethod(name,flags)!.Invoke(editor,args);
        ((DispatcherTimer)Field("draftTimer")!).Stop();
        var root=(FrameworkElement)editor.Content;
        editor.Content=null;
        var host=new Window {Width=1380,Height=850,WindowStyle=WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,
            Left=-30000,Top=-30000,Content=root};
        host.Resources.MergedDictionaries.Add(editor.Resources);
        static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
        {
            yield return parent;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                foreach(var child in Visuals(VisualTreeHelper.GetChild(parent,i)))yield return child;
        }
        static void Pump()
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(480) };
            timer.Tick+=(_,_)=>frame.Continue=false;
            timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
        }
        try
        {
            Call("InstallDocument",draft.Baseline,draft.Working,null,draft.GraphLayouts,draft.Storyboard,draft.Dungeons,draft.Achievements);
            if(Environment.GetEnvironmentVariable("IRLMMO_CREATION_ART") is {} project)
                typeof(MainWindow).GetField("androidDirectory",flags)!.SetValue(editor,project);
            host.Show();
            Call("NavigateTo",14,null,null);
            Pump();
            var expected=MainWindow.ResolveAwards(draft.Baseline,draft.Achievements);
            var items=Visuals(root).OfType<ListBox>().Single(box=>box.Items.Count>0 && box.Items[0] is ListBoxItem {Tag:IRLMMO.Authoring.Award});
            Check(items.Items.Count==expected.Count && items.SelectedItem!=null,"Achievements list and initial selection");
            Console.WriteLine("PASS Achievements page shows "+items.Items.Count+" entries");
            Shot(root,1380,850,"achievement-recovery.png");
            foreach(var (section,id) in new[]{(0,"bard_mentor_seren_chordwell"),(2,"a_light_beyond_the_veil"),(5,"alien_wizard"),(1,"abyssal_brand")})
            {
                Call("NavigateTo",section,id,null);
                Pump();
                var edit=(ContentRecord)Field("recordEdit")!;
                Console.WriteLine(edit.Id+" pending "+Call("HasPendingRecord"));
                var stripes=Visuals(root).OfType<FieldMarkers.Stripe>().ToArray();
                foreach(var s in stripes.Take(16))
                {
                    var input=(FrameworkElement)s.AdornedElement;
                    Console.WriteLine(System.Windows.Automation.AutomationProperties.GetName(input)+" "+s.Route?.Kind+" "+(s.Route?.Kind==DeliveryKind.Manual?s.Route.Steps.Substring(0,Math.Min(s.Route.Steps.Length,133)):""));
                }
                Shot(root,1380,850,"route-"+section+".png");
                Check(!(bool)Call("HasPendingRecord")!,"Inspecting a record must not edit it");
                Check(stripes.Any(s=>s.Route?.Kind==DeliveryKind.Server),"Expected direct fields");
                Check(stripes.All(s=>s.Route?.Blocked!=true),"Unexpected whole-record block");
            }
            if(Environment.GetEnvironmentVariable("IRLMMO_CREATION_ART") is {} client)
            {
                Call("NavigateTo",1,"bard_initiate_boots",null);
                Pump();
                Check(!(bool)Call("HasPendingRecord")!,"Inspecting an equipped item changed it");
                var labels=Visuals(root).OfType<TextBlock>().Select(b=>b.Text).ToList();
                Check(labels.Contains("Equipped"),"Missing LayerLab equipped preview");
                Shot(root,1380,850,"layer-item.png");
                var audit=(ContentAudit)Call("Audit")!;
                CheckWornPicker(audit,(Item)Field("recordEdit")!,client);
                var layers=audit.Rows.Values.Where(r=>r.Value is AvatarLayer).ToArray();
                var unused=layers.Where(r=>r.Matches("No item use")).ToArray();
                var gear=layers.Where(r=>r.Value is AvatarLayer{Equipment:true}).ToArray();
                var mapped=draft.Working.Items.Where(i=>AvatarLayer.Overrides(i).Any()).ToArray();
                Console.WriteLine($"LayerLab {layers.Length} layers, {gear.Length} equipment, {unused.Length} unused by items, {unused.Count(r=>r.Matches("No references"))} no references, {mapped.Length} items");
                Check(unused.Count(r=>r.Matches("Unused by items and NPCs"))==unused.Count(r=>r.UsedBy.Count==0),"Exclude NPC gear");
                var candidate=unused.First();
                candidate.Reserved=true;
                Check(!candidate.Matches("No item use")&&!candidate.Matches("Unused by items and NPCs"),"Exclude reserved art");
                candidate.Reserved=false;
                var missing=layers.Where(r=>r.Picture is not DrawingImage { Width:>0,Height:>0 }).ToArray();
                Console.WriteLine("Empty layers "+missing.Length+" "+string.Join(", ",missing.Take(10).Select(r=>r.Key)));
                Check(layers.Length>500 && unused.Length>0 && unused.All(r=>!r.UsedBy.Any(l=>l.Source?.Value is Item)),"Unused gear filter");
                foreach(var item in mapped)
                foreach(var (key,style) in AvatarLayer.Overrides(item))
                    Check(style<0||layers.Any(r=>r.Value is AvatarLayer layer && layer.Key==key && layer.Style==style &&
                        r.UsedBy.Any(l=>l.Source?.Value is Item source && source.Id==item.Id)),"Missing worn item link "+item.Id+" "+key);
                Call("NavigateTo",11,null,null);Pump();
                Visuals(root).OfType<Button>().First(b=>Equals(b.Content,"Unused gear")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();Shot(root,1380,850,"layer-library.png");
                Check(missing.Length==0,"Some layers have no visible art");
                var testItem=new Item{Id="wear_slot_fixture",Name="Fitting"};
                MainWindow.StartWorldRecord(testItem,draft.Baseline);
                var previewPage=(TabControl)Call("ItemEditor",testItem)!;
                host.Content=previewPage;
                Pump();
                ComboBox SelectorFor(string property)=>Visuals(previewPage).OfType<ComboBox>().First(input=>
                    BindingOperations.GetBinding(input,ComboBox.SelectedValueProperty)?.Path.Path==property);
                bool HasButton(string caption)=>Visuals(previewPage).OfType<Button>().Any(b=>Equals(b.Content,caption));
                Check(!HasButton("Choose worn art…"),"Visual on a material");
                SelectorFor(nameof(Item.ItemType)).SelectedValue="armor";Pump();
                Check(testItem.EquipmentSlot=="head" && HasButton("Choose worn art…"),"Offer art for a new armor item");
                SelectorFor(nameof(Item.EquipmentSlot)).SelectedValue="waist";Pump();
                Check(!HasButton("Choose worn art…"),"Waist has no LayerLab style");
                SelectorFor(nameof(Item.ItemType)).SelectedValue="weapon";Pump();
                Check(testItem.EquipmentSlot=="main_hand" && HasButton("Choose worn art…"),"Offer both weapon hands");
                Console.WriteLine("PASS dynamic appearance controls for material, armour, waist and weapon");
                host.Content=root;
            }
        }
        finally {host.Close();}
    }
}

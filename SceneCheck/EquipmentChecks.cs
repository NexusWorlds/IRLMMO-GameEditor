using IRLMMO.GameEditor;
using IRLMMO.Publishing;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal partial class SceneCheck
{
    static void CheckEquipment(ContentSnapshot source,string android,IconCatalogue icons,string icon)
    {
        var baseline=ContentFiles.Copy(source);
        baseline.AdditionalFields!.Remove("worldEquipmentVisuals");
        var draft=ContentFiles.Copy(baseline);
        var art=AvatarLayer.Load(android);
        var layers=AvatarLayer.Catalogue(art).Where(l=>l.Equipment).ToArray();
        var item=draft.Items.Single(i=>i.Id=="bard_initiate_boots");
        var originalIcon=item.IconKey;
        var used=AvatarLayer.Overrides(item).Single();
        var target=layers.First(l=>l.Key=="bootsStyle" && l.Style!=used.Style);
        foreach(var i in draft.Items)
        {
            var value=WorldReview.ItemVisual(JsonSerializer.SerializeToElement(i,WorldReview.Json));
            Check(EquipmentArt.Error(i.ItemType,i.EquipmentSlot,value)==null,"Existing style rejected "+i.Id);
        }
        item.AssignLayer(target);
        List<WorldGroup> Review()=>WorldReview.Build(baseline,draft,[],MainWindow.DefaultAwards());
        Check(Review().Single().Reason?.Contains("R5")==true,"R4 must block new visual changes");
        baseline.AdditionalFields["worldEquipmentVisuals"]=JsonSerializer.SerializeToElement(true);
        var assignments=WorldReview.Combine(Review());
        Check(assignments.Length==1 && assignments[0].Field==EquipmentArt.Path && item.IconKey==originalIcon,"Style-only update");
        var packs=WorldReview.CheckPackInputs(assignments,android,null);
        Check(packs.SetEquals(["avatar.irlpak"]),"Only avatar art should be checked");
        File.WriteAllText("wear-edit.json",JsonSerializer.Serialize(assignments,WorldReview.Json));
        var projected=ContentFiles.Copy(draft);
        var merged=ContentFiles.Reconcile(baseline,draft,projected,assignments);
        Check(merged.Conflicts.Count==0 && AvatarLayer.Overrides(merged.Working.Items.Single(i=>i.Id==item.Id)).Single().Style==target.Style,"Published style retained on refresh");
        item.EquipmentSlot="head";
        Check(Review().Single().Reason?.Contains("slot")==true,"Detect stale style");
        item.AssignLayer(layers.First(l=>l.Key=="helmetStyle"));
        Check(WorldReview.Combine(Review()).Length==2,"Publish slot and style together");
        item.EquipmentSlot="feet";
        item.AssignLayer(null);
        Check(WorldReview.Combine(Review()).Single().After.EnumerateObject().Count()==0,"Clearing returns to base");
        item.AssignLayer(layers.Single(l=>l.Key==used.Key && l.Style==used.Style));
        Check(Review().Count==0,"Restoring original art clears pending edit");
        var fresh=new Item{Id="new_worn_item",Name="Test book",IconKey=icon};
        MainWindow.StartWorldRecord(fresh,baseline);
        fresh.ItemType="weapon";fresh.EquipmentSlot="main_hand";fresh.RequiredLevel=1;fresh.MaximumStack=1;
        fresh.AssignLayer(layers.Single(l=>l.Key=="gearLeftStyle" && l.Style==44));
        draft.Items.Add(fresh);
        var create=WorldReview.Combine(Review());
        Check(create.Single().Field=="create" && WorldReview.CheckPackInputs(create,android,icons).SetEquals(["inventory.irlpak","avatar.irlpak"]),"Include both pack dependencies");
        File.WriteAllText("wear-create.json",JsonSerializer.Serialize(create,WorldReview.Json));
        baseline.AdditionalFields.Remove("worldEquipmentVisuals");
        Check(Review().Single().Reason?.Contains("R5")==true,"R4 must not silently discard a new style");
        Console.WriteLine("PASS existing mappings, R4 safeguards, R5 create, change, clear, slot change, pack selection and refresh");
    }

    static void CheckWornPicker(ContentAudit audit,Item item,string android)
    {
        var selection=AvatarLayer.Overrides(item).Single();
        var rows=MainWindow.WornChoices(audit,item);
        Check(rows.Length==30 && rows.All(r=>r.Value is AvatarLayer{Key:"bootsStyle"}),"Compatible catalogue");
        var active=rows.Single(r=>r.Value is AvatarLayer l && l.Style==selection.Style);
        AuditRow? chosen=null;
        var view=new LibraryView("Worn art · "+item.Name,rows,r=>chosen=r,null,true,"All",null,active);
        MainWindow.ConfigureWornPicker(view,AvatarLayer.Load(android),item);
        Check(view.Current==active && view.Preview.Source is DrawingImage {Width:>0},"Selected equipment must stay selected");
        view.Measure(new Size(1090,710));view.Arrange(new Rect(0,0,1090,710));
        Shot(view,1090,710,"worn-picker.png");
        view.Usage.SelectedItem="Unused by items and NPCs";
        Check(view.Current==null || view.Current.UsedBy.Count==0,"No references");
        view.Usage.SelectedItem="All";
        view.Query.Text=active.Id;
        Check(view.Current==active && chosen==null,"Filter without changing item");
        view.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(chosen==active,"Accept style");
        Console.WriteLine("PASS WPF style picker, slot filtering, initial selection, usage and confirm");
    }
}

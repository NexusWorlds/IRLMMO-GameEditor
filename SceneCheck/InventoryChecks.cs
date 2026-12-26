using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using IRLMMO.GameEditor;
partial class SceneCheck
{
    static void InventoryChecks()
    {
        var path=Path.Combine(AppContext.BaseDirectory,"Inventory.layout.json");
        var doc=CombatLayout.Open(path);
        var c=new CombatCanvas{Roots=doc.Nodes,Art=doc.Decode(),Clean=true};
        CombatCanvas.Instance Get(string key,int i=0)=>c.VisibleParts.First(v=>v.Part.Id==key && v.Index==i);
        int checks=0;
        foreach(var (w,h) in new[]{(320,640),(412,892),(800,1280),(892,412),(640,320)})
        foreach(int bag in Enumerable.Range(0,4))
        foreach(int item in new[]{0,2,3,7,15}){
            c.Preview=new(Width:w,Height:h,State:"Inventory",BagSample:bag,ItemIndex:item);
            c.ResetScroll();c.Compose();
            var first=Get("itemCell");
            var close=Get("bagClose").Box;
            Check(close.Right==w-24 && c.ActionAt(close.TopLeft+new Vector(10,10))=="inventory.close","Close inventory");
            Check(!c.VisibleParts.Any(v=>v.Part.Id is "back" or "refresh"),"Single header action");
            Check(c.VisibleParts.Count(v=>v.Part.Id=="itemCell")==c.Bag!.Capacity && c.VisibleParts.Count(v=>v.Part.Id=="itemArt")==c.Bag.Used,"Bag contents");
            Check(Get("itemCell",3).Box.Right<=Get("itemGrid").Box.Right-12 && first.Box.Width==first.Box.Height,"Four square columns");
            Check(c.Warning=="","Inventory bounds "+c.Warning);
            if(w==412 && item==0 && bag==0)Shot(c,w,h,"inventory.png");
            c.Scroll(Get("bagViewport"),10000);
            Check(Get("bagClose").Box==close,"Pinned inventory close");
            Check(Get("bagViewport").Box.Contains(Get("sheet").Box),"Can reach character sheet");
            if(w==412 && item==0 && bag==3)Shot(c,w,h,"inventory-grid.png");
            c.Preview=c.Preview with{State="Item details"};c.ResetScroll();c.Compose();
            Check(c.VisibleParts.Any(v=>v.Part.Id=="use")==(item==0),"Use only consumables");
            Check(c.VisibleParts.Any(v=>v.Part.Id=="discard")==(item!=7),"Reserved item");
            Check(c.Picture(Get("detailIcon"))==InventorySample.Items[item].Art,"Item art");
            if(w==412 && item==0 && bag==0)Shot(c,w,h,"item-details.png");
            c.Scroll(Get("itemScroll"),10000);
            Check(Get("itemScroll").Box.IntersectsWith(Get("help").Box),"Last detail reachable");
            Check(c.ActionAt(Get("close").Box.TopLeft+new Vector(10,10))=="item.close","Close is reachable");
            c.Preview=c.Preview with{State="Character"};c.ResetScroll();c.Compose();
            var sheetClose=Get("sheetClose").Box;
            Check(!c.VisibleParts.Any(v=>v.Part.Id=="bagFrame") && sheetClose.Right==w-20 &&
                Get("sheetHeader").Box.Contains(sheetClose),"Compact character header");
            Check(c.ActionAt(sheetClose.TopLeft+new Vector(10,10))=="sheet.close","Close character");
            if(w<h){
                var gear=Enumerable.Range(0,14).Select(i=>Get("equipment"+i).Box).ToArray();
                Check(gear.All(r=>Get("sheetViewport").Box.Contains(r)),"All slots fit above the fold");
                Check(gear.Select((r,i)=>!gear.Take(i).Any(r.IntersectsWith)).All(ok=>ok),"No slot collisions");
            }
            if(w==412 && item==0 && bag==0)Shot(c,w,h,"character.png");
            if(w==320 && item==0 && bag==0)Shot(c,w,h,"character-small.png");
            c.Scroll(Get("sheetViewport"),10000);
            Check(Get("sheetViewport").Box.Contains(Get("equipment13").Box) && Get("sheetClose").Box==sheetClose,"Character scroll and fixed header");
            checks++;
        }
        var owner=new MainWindow();
        ((ListBox)owner.FindName("Navigation")).SelectedIndex=10;
        var host=(ContentControl)owner.FindName("EditorHost");
        var original=(DockPanel)host.Content;
        ComboBox Picker(DockPanel view)=>(ComboBox)((DockPanel)((Grid)view.Children[3]).Children[0]).Children[0];
        Picker(original).SelectedIndex=1;
        var current=(DockPanel)host.Content;
        Check(current!=original,"Open inventory workspace");
        Shot(current,1370,860,"inventory-editor.png");
        var workspace=(Grid)current.Children[3];
        var canvas=(CombatCanvas)((Border)((ScrollViewer)workspace.Children[1]).Content).Child;
        canvas.Clean=true;canvas.Compose();
        canvas.Activate!("slots:0");canvas.Activate!("slots:18");
        Check(canvas.Bag!.ItemAt(0)==-1 && canvas.Bag.ItemAt(18)==0,"Move then inspect");
        canvas.Activate!("slots:18");canvas.Activate!("slots:18");
        Check(canvas.Preview.State=="Item details","Inspect");canvas.Activate!("item.close");
        Check(canvas.Preview.State=="Inventory","Close");
        canvas.Activate!("inventory.sheet");
        var sheet=(DockPanel)host.Content;
        var character=(CombatCanvas)((Border)((ScrollViewer)((Grid)sheet.Children[3]).Children[1]).Content).Child;
        Check(sheet!=current && character.Preview.State=="Avatar & Gear","Character from bag");
        character.Clean=true;character.Compose();
        character.Activate!("sheet.close");Check(host.Content==current && canvas.Preview.State=="Inventory","Return to preview");
        WindowChecks(owner,canvas,character,current,sheet);
        Picker(current).SelectedIndex=0;Check(host.Content==original,"Retain combat workspace");
        Picker(original).SelectedIndex=1;Check(host.Content==current,"Retain inventory workspace");
        owner.Close();
        doc.Save("Inventory-round-trip.json");
        Check(CombatLayout.Open("Inventory-round-trip.json").Screen=="InventoryModal","Inventory saved");
        Console.WriteLine($"{checks} inventory and detail combinations, switch, slot moves, scrolling, conditional actions and round trip passed.");
    }
}

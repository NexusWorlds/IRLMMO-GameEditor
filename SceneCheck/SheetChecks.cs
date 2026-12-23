using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using System.Windows.Input;
using IRLMMO.GameEditor;
partial class SceneCheck
{
    static void WindowChecks(MainWindow owner,CombatCanvas bag,CombatCanvas sheet,DockPanel bagHost,DockPanel sheetHost)
    {
        var counts=0;
        foreach(var screen in new[]{"Inventory","Character"}){
            var doc=CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,screen+".editor.json"));
            var art=doc.Decode();
            var view=new CombatCanvas{Roots=doc.Nodes,Art=art,Clean=true};
            var states=screen=="Character"?WindowViews.Character:WindowViews.Inventory;
            foreach(var state in states)
            foreach(var (w,h) in new[]{(320,640),(412,892),(640,320),(800,1280)}){
                view.Preview=new(State:state,Width:w,Height:h,GearSlot:state=="Empty slot"?1:0);
                view.ResetScroll();view.Compose();
                var parts=view.VisibleParts;
                Check(view.Warning=="",state+" "+view.Warning);
                Check(parts.Any(v=>v.Part.When==state || state=="Inventory" && v.Part.Id=="bagFrame"),state+" missing");
                Check(parts.Where(v=>v.Part.Kind=="Image").All(v=>art.ContainsKey(view.Picture(v))),state+" missing image");
                if(view.Preview.Dialog){
                    var panel=parts.Single(v=>v.Container==null && v.Part.When==state && !v.Part.Locked);
                    Check(panel.Box.Bottom<=h && panel.Box.Right<=w,state+" frame");
                    var close=parts.Last(v=>v.Part.Binding is "ui.back" or "item.close");
                    Check(view.ActionAt(close.Box.TopLeft+new Vector(5,5))==close.Part.Binding,state+" action");
                    Check(view.At(new Point(14,36))==null,state+" background click");
                    Check(!view.InArea(new Rect(0,0,w,h)).Any(p=>p.Id is "sheetFrame" or "bagFrame"),"No background in box selection");
                }
                if(w==412 || w==640 && state=="Permanent discard")Shot(view,w,h,"view-"+Array.IndexOf(states,state)+"-"+screen+w+".png");
                var area=parts.LastOrDefault(v=>v.Extent>v.Box.Height);
                if(area!=null){
                    view.Scroll(area,10000);
                    var tail=parts.LastOrDefault(v=>v.Container?.Part==area.Part);
                    if(tail!=null)Check(tail.Box.Bottom<=area.Box.Bottom+1,state+" last row reachable");
                }
                counts++;
            }
            doc.Save(screen+"-separate.json");
            Check(CombatLayout.Open(screen+"-separate.json").Screen==screen+"Editor","Separate "+screen);
        }
        bag.Activate!("slots:18");bag.Activate!("slots:18");
        bag.Activate!("item.discard");Check(bag.Preview.State=="Discard","Standard discard");
        bag.Activate!("ui.back");Check(bag.Preview.State=="Item details","Cancel discard");
        bag.Activate!("item.close");bag.Activate!("slots:3");bag.Activate!("slots:3");
        bag.Activate!("item.discard");Check(bag.Preview.State=="Important item warning","Strong discard");
        bag.Activate!("ui.continue");Check(bag.Preview.State=="Permanent discard","Permanent discard");
        bag.Activate!("ui.done");Check(bag.Bag!.ItemAt(3)==3,"No real mutation");
        bag.Activate!("ui.back");bag.Activate!("item.close");
        foreach(string tab in new[]{"Primary Stats","Combat Stats","Progression","Avatar & Gear"}){
            sheet.Activate!("sheet.next");Check(sheet.Preview.State==tab,"Page "+tab);
        }
        sheet.Activate!("sheet.slot.0");Check(sheet.Preview.State=="Equipped item","Equipped item");
        sheet.Activate!("ui.back");sheet.Activate!("sheet.slot.1");Check(sheet.Preview.State=="Empty slot","Empty slot");
        sheet.Activate!("ui.back");sheet.Activate!("sheet.prev");sheet.Activate!("sheet.classes");
        sheet.Activate!("sheet.switch.2");Check(sheet.Preview.State=="Switch class" && sheet.Preview.SwitchClass==2,"Class selection");
        sheet.Activate!("ui.back");Check(sheet.Preview.State=="Class progression","Class switch cancel");
        Check(!bag.Roots.Any(p=>p.Id=="sheetFrame") && !sheet.Roots.Any(p=>p.Id=="bagFrame"),"Isolated screens");
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=bag.Pick!.Target!.GetType();
        var gearMode=(ComboBox)type.GetField("gearMode",flags)!.GetValue(sheet.Pick!.Target)!;
        ComboBox Views(CombatCanvas c)=>(ComboBox)type.GetField("scenes",flags)!.GetValue(c.Pick!.Target)!;
        void Press(CombatCanvas c,Key key,ModifierKeys mods=ModifierKeys.None)=>
            Check((bool)type.GetMethod("HandleKey",flags)!.Invoke(c.Pick!.Target,[key,mods,false,c])!,"Shortcut "+key);
        gearMode.SelectedIndex=1;Views(sheet).SelectedItem="Equipped item";
        Check(!sheet.Preview.EmptyGear && gearMode.SelectedIndex==0,"Equipped sample from empty sheet");
        Views(bag).SelectedItem="Choose ring slot";
        bag.Activate!("ui.ring.1");bag.Activate!("ui.discardGear");
        Check(bag.Preview.State=="Important item warning" && bag.Bag!.Value("item.name",0)=="Steel Ring","Compare and discard ring");
        foreach(var (screen,states) in new[]{(bag,WindowViews.Inventory),(sheet,WindowViews.Character)}){
            screen.Clean=false;
            foreach(var state in states){
                Views(screen).SelectedItem=state;
                var label=screen.VisibleParts.Last(v=>v.Part.Kind=="Text" && !v.Part.Locked).Part;
                screen.Pick!(label);
                Check(screen.Selected==label && screen.Preview.State==state,"Edit "+state);
            }
            Views(screen).SelectedItem=states[2];
            string id=screen==bag?"discardPromptTitle":"combatPageTitle";
            LayoutPart Target()=>CombatLayout.Walk(screen.Roots).Single(p=>p.Id==id);
            var before=Target().X;screen.Pick!(Target());Press(screen,Key.Right);
            Check(Target().X==before+1,"Nudge "+id);
            Views(screen).SelectedIndex=0;
            Press(screen,Key.Z,ModifierKeys.Control);
            Check(screen.Preview.State==states[2] && Target().X==before,"Restore page and edit "+id);
            Views(screen).SelectedIndex=0;
        }
        CombatLayout Read(string file)=>CombatLayout.Open(Path.Combine(AppContext.BaseDirectory,file+".json"));
        LayoutPart Find(CombatLayout doc,string id)=>CombatLayout.Walk(doc.Nodes).Single(p=>p.Id==id);
        var items=Read("Inventory.editor");var hero=Read("Character.editor");
        Find(items,"bagTitle").Ink="#123456";Find(hero,"sheetTitle").Ink="#ABCDEF";
        var paired=(CombatLayout)type.GetMethod("ClientCopy",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[items,hero])!;
        paired.Save("Android618-round-trip.json");
        var legacy=CombatLayout.Open("Android618-round-trip.json");
        Check(legacy.Screen=="InventoryModal" && Find(legacy,"bagTitle").Ink=="#123456" && Find(legacy,"sheetTitle").Ink=="#ABCDEF","Combine both screens");
        Check(CombatLayout.Walk(legacy.Nodes).Select(p=>p.Id).SequenceEqual(CombatLayout.Walk(Read("Inventory.layout").Nodes).Select(p=>p.Id)),"Preserve Android layer IDs");
        foreach(var isSheet in new[]{true,false}){
            var sample=Read(isSheet?"Character.editor":"Inventory.editor");
            var imported=(CombatLayout)type.GetMethod("Separate",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[CombatLayout.Open("Android618-round-trip.json"),sample,isSheet])!;
            imported.Save(isSheet?"hero-import.json":"bag-import.json");
            Check(Find(imported,isSheet?"sheetTitle":"bagTitle").Ink==(isSheet?"#ABCDEF":"#123456"),"Import edited style");
            Check(Find(imported,isSheet?"progressPage":"discardPrompt")!=null,"Extra dialog after legacy import");
        }
        Console.WriteLine($"{counts} page and dialog previews, discard paths, tab navigation and equipment checks passed.");
    }
}

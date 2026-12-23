using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private ComboBox itemPicker=null!,gearPicker=null!,gearMode=null!;
        private bool choosingItem,following;
        private readonly Stack<string> previousWindows=new();
        private string[] WindowNames=>character?WindowViews.Character:WindowViews.Inventory;
        private WrapPanel InventoryTools()
        {
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=WindowNames;
            scenes.ToolTip="Open any page or popup directly. Enable Preview to follow its buttons.";
            scenes.Width=204;
            scenes.MaxDropDownHeight=540;
            scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(scenes.SelectedItem is not string state)return;
                canvas.CancelGesture();
                if(!following)previousWindows.Clear();
                canvas.Preview=canvas.Preview with{State=state};
                if(character){
                    if(state=="Equipped item" && canvas.Preview.EmptyGear){
                        choosingItem=true;gearMode.SelectedIndex=0;choosingItem=false;
                        canvas.Preview=canvas.Preview with{EmptyGear=false};
                    }
                    if(state=="Equipped item" && !WindowViews.Filled(canvas.Preview,canvas.Preview.GearSlot))
                        PickGear(0);
                    if(state=="Empty slot" && WindowViews.Filled(canvas.Preview,canvas.Preview.GearSlot))PickGear(1);
                } else if(!following){
                    int i=canvas.Preview.ItemIndex;
                    var selected=InventorySample.Items[i];
                    if(state=="Cannot discard")PickItem(7);
                    if(state is "Important item warning" or "Permanent discard" && !Important(selected))PickItem(18);
                    if(state=="Discard" && (Important(selected)||selected.Locked))PickItem(0);
                    if(state is "Cannot use item" or "Consumable used" && !selected.Usable)PickItem(0);
                }
                canvas.Selected=null;canvas.Others.Clear();
                if(!following)canvas.ResetScroll();
                Refresh(true);
                if(canvas.Preview.Dialog && canvas.VisibleParts.LastOrDefault(v=>v.Part.ScrollHeight>0 && v.Container?.Part.When==state) is {} scroll)
                    canvas.Scroll(scroll,-10000);
                Status(canvas.Preview.Dialog?"Edit the dialog here. Preview uses sample data only.":character?"Choose any tab or popup from View. In Preview, click the arrows or an equipment slot.":"Preview a slot twice to inspect it. Use View to edit any popup.");
            };
            var scale=Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale.",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]}));
            if(character){
                gearPicker=Options(WindowViews.Slots,0,"Select a sample slot to inspect.",i=>{
                    if(choosingItem)return;
                    canvas.Preview=canvas.Preview with{GearSlot=i};
                    scenes.SelectedItem=WindowViews.Filled(canvas.Preview,i)?"Equipped item":"Empty slot";
                    Refresh(true);
                });
                gearMode=Options(["Sample gear","Empty gear"],0,"Preview worn or empty equipment.",i=>{
                    if(choosingItem)return;
                    canvas.Preview=canvas.Preview with{EmptyGear=i==1};scenes.SelectedIndex=0;Refresh(true);
                });
                return Row(Label("View"),scenes,gearMode,Label("Slot"),gearPicker,scale);
            }
            itemPicker=Options(InventorySample.Items.Select(i=>i.Name).ToArray(),0,"Select a sample item.",i=>{
                if(choosingItem)return;
                canvas.Preview=canvas.Preview with{ItemIndex=i,MoveSlot=-1};
                if(canvas.Preview.State is "Discard" or "Important item warning" or "Permanent discard" or "Cannot discard")
                    scenes.SelectedItem=DiscardView();
                else scenes.SelectedItem=ItemView(i);
                Refresh(true);
                if(canvas.VisibleParts.FirstOrDefault(v=>v.Part.Id=="itemScroll") is {} v)canvas.Scroll(v,-10000);
            });
            itemPicker.MaxWidth=180;
            var samples=Options(InventorySample.Samples,0,"Change the offline inventory.",i=>{
                canvas.BagMoves.Clear();canvas.ResetScroll();
                canvas.Preview=canvas.Preview with{BagSample=i,MoveSlot=-1};
                scenes.SelectedIndex=0;Refresh(true);
            });
            return Row(Label("View"),scenes,samples,Label("Item"),itemPicker,scale);
        }

        private void PickItem(int i){
            choosingItem=true;itemPicker.SelectedIndex=i;choosingItem=false;
            canvas.Preview=canvas.Preview with{ItemIndex=i};
        }
        private void PickGear(int i){
            choosingItem=true;gearPicker.SelectedIndex=i;choosingItem=false;
            canvas.Preview=canvas.Preview with{GearSlot=i};
        }
        private static bool Important(InventorySample.Item sample)=>sample.High || sample.Category is "Quest" or "Companion";
        private static string ItemView(int index)=>InventorySample.Items[index].Key switch{
            "bowNew"=>"Compare equipment","petAlt" or "fallback_companion"=>"Compare companion",
            "steelRing"=>"Choose ring slot",_=>"Item details"
        };
        private string DiscardView(){
            var sample=InventorySample.Items[canvas.Preview.ItemIndex];
            return sample.Locked?"Cannot discard":Important(sample)?"Important item warning":"Discard";
        }
        private void Navigate(string view,bool remember=true){
            if(remember)previousWindows.Push(canvas.Preview.State);
            following=true;
            try{scenes.SelectedItem=view;}finally{following=false;}
        }
        private void InventoryAction(string key)
        {
            if(canvas.Bag is not {} bag)return;
            var state=canvas.Preview.State;
            if(key is "ui.back" or "item.close"){
                var prior=previousWindows.TryPop(out var prev)?prev:
                    WindowViews.ClassDialog(state)?"Progression":!character && state is "Discard" or "Important item warning" or "Permanent discard" or "Cannot discard"?"Item details":WindowNames[0];
                Navigate(prior,false);return;
            }
            if(key=="ui.home"){scenes.SelectedIndex=0;return;}
            if(key=="ui.done"){Status("Preview only. No item or character data was changed.");return;}
            if(key=="ui.continue"){Navigate("Permanent discard",false);return;}
            if(key=="item.use"){Navigate("Consumable used");return;}
            if(key=="ui.ring.0"){Navigate("Compare Ring 1");return;}
            if(key=="ui.ring.1"){Navigate("Compare Ring 2");return;}
            if(key=="ui.discardGear"){
                var art=state switch{"Compare companion"=>"petAlt","Compare Ring 1" or "Compare Ring 2"=>"steelRing",_=>"bowNew"};
                PickItem(Array.FindIndex(InventorySample.Items,item=>item.Key==art));
                Navigate("Important item warning");return;
            }
            if(key=="item.discard"){Navigate(DiscardView());return;}
            if(key=="inventory.sheet"){owner.SwitchUi(2);return;}
            if(key=="sheet.close"){owner.SwitchUi(1);return;}
            if(key is "sheet.prev" or "sheet.next"){
                scenes.SelectedIndex=(WindowViews.Tab(state)+(key=="sheet.prev"?3:1))%4;return;
            }
            if(key=="sheet.classes"){Navigate("Class progression");return;}
            if(key.StartsWith("sheet.switch.") && int.TryParse(key[13..],out int target) && target is >=1 and <=3){
                canvas.Preview=canvas.Preview with{SwitchClass=target};Navigate("Switch class");return;
            }
            if(key.StartsWith("sheet.slot.") && int.TryParse(key[11..],out int gear) && gear is >=0 and <14){
                PickGear(gear);Navigate(WindowViews.Filled(canvas.Preview,gear)?"Equipped item":"Empty slot");return;
            }
            if(character || key=="inventory.close"){Status("Preview only. Close returns to the game world.");return;}
            if(key=="inventory.refresh"){canvas.BagMoves.Clear();canvas.ResetScroll();Sim(canvas.Preview with{MoveSlot=-1});return;}
            if(key.StartsWith("slots:") && int.TryParse(key[6..],out int slot) && slot>=0 && slot<bag.Capacity){
                int item=bag.ItemAt(slot),from=canvas.Preview.MoveSlot;
                if(item==-1){
                    if(from<0){Status("Select an item first.");return;}
                    canvas.BagMoves[slot]=bag.ItemAt(from);canvas.BagMoves[from]=-1;
                    Sim(canvas.Preview with{MoveSlot=-1});Status("Moved in this preview. Change the bag sample to reset it.");return;
                }
                PickItem(item);
                bool inspect=slot==from || InventorySample.Items[item].Locked;
                canvas.Preview=canvas.Preview with{MoveSlot=InventorySample.Items[item].Locked?-1:slot};
                if(inspect)Navigate(ItemView(item));
                Refresh(false);return;
            }
            Status("Preview only. The game handles this action.");
        }
    }
}

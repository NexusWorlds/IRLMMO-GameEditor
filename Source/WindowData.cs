namespace IRLMMO.GameEditor;

internal static partial class WindowViews
{
    internal static bool Known(string state)=>SheetCatalog.Known(state) || AccountPreview.Views.Contains(state) || WorldHudPreview.Views.Contains(state) || GuildPreview.Views.Contains(state) || SocialPreview.Views.Contains(state) || NpcPreview.Views.Contains(state) || RecipePreview.Views.Contains(state) || Quests.Contains(state) || Skills.Contains(state) || Inventory.Contains(state) || Character.Contains(state);
    internal static bool Service(string state)=>state.Contains(" · ");
    internal static bool ClassDialog(string state)=>Array.IndexOf(Character,state)>=6 && !Service(state);
    internal static bool Popup(string state)=>state is "Recipe details" or "Quest details" || Array.IndexOf(Skills,state)>=3 || !Service(state) && (Array.IndexOf(Inventory,state)>0 || Array.IndexOf(Character,state)>3);
    internal static int Tab(string state)=>ClassDialog(state)?3:Array.IndexOf(Character,state) switch{1=>1,2=>2,3=>3,_=>0};
    internal static readonly string[] Slots=["Head","Face","Chest","Hands","Legs","Feet","Main Hand","Neck","Back","Waist","Off Hand","Ring 1","Ring 2","Pet"];
    internal static readonly string[] Classes=["Hunter","Mage","Priest","Warrior"];
    internal static readonly string[] Gear=["Hide Helm","","Hide Tunic","Hide Gloves","Hide Leggings","Hide Boots","Hardened Bow","","","","","Iron Ring","Copper Ring","Ember"];
    internal static bool Filled(CombatPreview state,int i)=>!state.EmptyGear && Gear[i]!="";
    internal static string Icon(int i)=>i switch {6=>"bowNew",11=>"ringOne",12=>"ringTwo",13=>"petAlt",_=>"gear"+i};

    internal static IEnumerable<CombatBindings.Choice> Choices(string kind,bool character){
        if(!character){
            foreach(var choice in InventorySample.Choices(kind))
                if(!choice.Key.StartsWith("sheet."))yield return choice;
            if(kind=="Text"){
                yield return new("item.amount","Discard · quantity","{value}");
                yield return new("item.reason","Discard · reason","{value}");
                yield return new("ui.continue","Continue to permanent discard","Continue");
                yield return new("ui.discardGear","Discard compared item","Discard…");
                yield return new("ui.ring.0","Compare first ring","Replace Ring 1");
                yield return new("ui.ring.1","Compare second ring","Replace Ring 2");
            }
        } else {
            yield return new("","None · static");
            if(kind=="Text"){
                foreach(var (key,entry) in Fields)yield return new(key,entry.Label,"{value}");
                foreach(var (key,name) in new[]{("sheet.name","Character name"),("sheet.hint","Equipped count"),("sheet.page","Current tab"),
                    ("sheet.item.name","Item name"),("sheet.item.slot","Equipment slot"),("sheet.item.type","Rarity and type"),
                    ("sheet.item.key","Icon key"),("sheet.item.description","Item description"),("sheet.target","Target class")})
                    yield return new(key,name,"{value}");
                yield return new("sheet.prev","Previous page","‹");
                yield return new("sheet.next","Next page","›");
                yield return new("sheet.close","Close character","✕");
            }
            if(kind=="Meter"){
                yield return new("sheet.xp","Class experience");
                for(int i=0;i<3;i++)yield return new("sheet.profession."+i,new[]{"Mining","Herbalism","Alchemy"}[i]+" XP");
            }
            if(kind=="Image")yield return new("sheet.item.icon","Equipped item icon");
            if(kind is "Panel" or "Text"){
                yield return new("sheet.classes","Show class progression","Class Progression");
                for(int i=1;i<Classes.Length;i++)yield return new("sheet.switch."+i,"Switch to "+Classes[i],Classes[i]);
            }
            for(int i=0;i<Slots.Length;i++){
                if(kind=="Panel")yield return new("sheet.slot."+i,"Open slot · "+Slots[i]);
                if(kind=="Text")yield return new("sheet.slotName."+i,"Item · "+Slots[i],"{value}");
                if(kind=="Image")yield return new("sheet.slotIcon."+i,"Icon · "+Slots[i]);
            }
        }
        if(kind=="Text")yield return new("ui.back","Close this dialog","Close");
    }
}


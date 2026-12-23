using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed class InventorySample(CombatPreview state,Dictionary<int,int> moves)
{
    internal record Item(string Key,string Name,int Quantity,string Category="Material",string Description="A crafting material used by village artisans.",bool High=false,bool Locked=false)
    {
        internal string Art=>Key is "bowNew" or "petAlt" or "steelRing"?Key:"inv_"+Key;
        internal string Color=>Category switch{"Consumable"=>"#D6A43A","Quest"=>"#4A90E2","Companion"=>"#2FB7A8",_=>High?"#4FBF6B":"#D8D8D8"};
        internal bool Usable=>Category=="Consumable" && !Locked;
    }
    internal static readonly Item[] Items=[
        new("major_healing_tonic","Major Healing Tonic",6,"Consumable","A restorative tonic that replenishes health."),
        new("minor_mana_potion","Minor Mana Potion",3,"Consumable","Restores mana to the active class."),
        new("copper_ore","Copper Ore",18),new("moonleaf","Moonleaf",7,High:true),
        new("basic_pickaxe","Basic Pickaxe",1,"Tool","A basic mining tool."),
        new("linen_cloth","Linen Cloth",14),new("brightroot","Brightroot",5),
        new("copper_ingot","Copper Ingot",11,Locked:true),new("starbloom","Starbloom",9),
        new("leather","Leather",4,High:true),new("empty_potion_bottle","Empty Bottle",12),
        new("basic_sickle","Basic Sickle",1,"Tool","A basic harvesting tool."),
        new("wild_fiber","Wild Fiber",17),new("major_fortitude_elixir","Fortitude Elixir",2,"Consumable","Temporarily improves stamina."),
        new("linen_thread","Linen Thread",8),new("expansion_bag_basic","Basic Bag",1,"Bag","Drag this bag to an empty expansion slot."),
        new("expansion_bag_reinforced","Reinforced Bag",1,"Bag","Adds extra inventory space."),
        new("basic_alchemy_kit","Alchemy Kit",1,"Tool","Used to mix potions."),new("fallback_quest","Sealed Letter",1,"Quest","A sealed letter from a villager."),
        new("fallback_companion","Companion",1,"Companion","A friendly travelling companion."),new("major_mana_potion","Major Mana Potion",3,"Consumable","Restores mana."),
        new("hardened_leather","Hardened Leather",12),new("copper_rivets","Copper Rivets",8),new("herbal_extract","Herbal Extract",3),
        new("bowNew","Hardened Hide Bow",1,"Equipment","A bow for a level 25 Hunter.",High:true),
        new("petAlt","Ember",1,"Companion","A loyal travelling companion."),
        new("steelRing","Steel Ring",1,"Equipment","A defensive ring.",High:true)
    ];
    internal static readonly string[] Samples=["Typical bag","Empty bag","Full bag","Expanded bag"];
    internal int Capacity=>state.BagSample==3?36:24;
    internal int Used=>state.BagSample switch {1=>0,2=>24,3=>28,_=>16};
    internal int ItemAt(int slot)=>moves.GetValueOrDefault(slot,slot<Used?slot%24:-1);
    private int Quantity=>Enumerable.Range(0,Used).Sum(i=>Items[i%24].Quantity);
    private Item Selected=>state.Guild?.Bank.Selected?.Item ?? Items[state.ItemIndex%Items.Length];
    private bool Installed(int i)=>state.BagSample==3 && i<2;
    private Item Current(int i)=>Items[Math.Max(0,ItemAt(i))];
    private string Flag(int i)=>Current(i).Locked?"Lock":Current(i).High?"[HQ]":"";
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind)
    {
        yield return new("","None · static");
        if(kind=="Text"){
            yield return new("inventory.close","Action · Close inventory","✕");
            yield return new("sheet.close","Action · Close character","✕");
        }
        if(kind=="Meter")yield return new("sheet.xp","Class experience");
        if(kind=="Text"){
            foreach(var pair in new[]{
                ("inventory.character","Character name"),("inventory.owner","Owner name"),("inventory.classLevel","Class and level"),
                ("inventory.used","Occupied / capacity"),("inventory.quantity","Total quantity"),("inventory.rows","Grid rows"),
                ("inventory.capacity","Expansion capacity"),("inventory.gridTitle","Grid dimensions"),("inventory.instructions","Move instructions"),
                ("inventory.revision","Revision note"),("inventory.cell.name","Slot · item name"),("inventory.cell.position","Slot · position"),
                ("inventory.cell.quantity","Slot · stack size"),("inventory.cell.flag","Slot · quality or lock"),("inventory.cell.empty","Slot · empty number"),
                ("inventory.bag.name","Expansion · name"),("inventory.bag.bonus","Expansion · capacity"),("inventory.bag.empty","Expansion · empty label"),
                ("item.name","Selected · name"),("item.type","Selected · rarity and type"),("item.description","Selected · description"),
                ("item.owned","Selected · stack size"),("item.category","Selected · category"),("item.binding","Selected · binding"),
                ("item.position","Selected · position"),("item.quality","Selected · quality"),("item.move","Selected · move status"),
                ("item.reserved","Selected · reserved quantity"),("item.version","Selected · revision"),("item.definition","Selected · ID"),
                ("item.iconKey","Selected · icon key"),("item.effect","Selected · effect"),("item.warning","Discard warning"),("item.help","Movement help")})
                yield return new(pair.Item1,pair.Item2,"{value}");
        }
        if(kind=="Panel" || kind=="Text"){
            foreach(var (key,label) in new[]{("inventory.back","‹ Back"),("inventory.refresh","Refresh"),("inventory.return","Return to Game World"),("inventory.sheet","Character Sheet"),("item.close","Close"),("item.use","Use"),("item.discard","Discard…")})
                yield return new(key,"Action · "+label,label);
        }
        if(kind=="Image"){
            yield return new("item.icon","Selected item · icon");yield return new("inventory.cell.icon","Slot · icon");yield return new("inventory.bag.icon","Expansion · icon");
        }
        if(kind=="Meter")yield return new("inventory.fill","Bag · occupied percentage");
        if(kind=="Panel"){yield return new("inventory.cell","Slot · item");yield return new("inventory.bag","Expansion · bag");}
    }

    internal bool Show(LayoutPart p,int i,string side)
    {
        if(state.World is {} hud && !hud.Show(p.Binding))return false;
        if(state.Guild is {} guild && !guild.Show(p.Binding))return false;
        if(state.Guild?.Bank is {Inspecting:true,Source.Vault:true} && p.Id=="effect")return false;
        if(state.Guild?.Bank.Inspecting==true && p.Id is "use" or "useTitle" or "discard" or "discardTitle" or "warning")return false;
        if(state.Social is {} social && !social.Show(p.Binding))return false;
        if(state.Npc is {} npc && !npc.Show(p.Binding))return false;
        if(state.Book is {} book && !book.Show(p.Binding))return false;
        if(state.Journal is {} log && !log.Show(p.Binding))return false;
        if(state.Skills is {} skills && !skills.Show(p.Binding))return false;
        if(WindowViews.Service(state.State) && p.Id is "bagFrame" or "sheetFrame")return false;
        if(p.Id.StartsWith("gearArt") && int.TryParse(p.Id[7..],out int gear) && gear is >=0 and <14)return WindowViews.Filled(state,gear);
        if(p.Id.StartsWith("eqIcon") && int.TryParse(p.Id[6..],out int empty) && empty is >=0 and <14)return !WindowViews.Filled(state,empty);
        if(state.State=="Character" && p.Id=="bagFrame")return false;
        if(side=="slots"){
            if(ItemAt(i)<0)return p.Id=="cellEmpty" || !p.Id.StartsWith("cell") && p.Id!="itemArt";
            if(p.Id=="cellEmpty" || p.Id=="cellQty" && Current(i).Quantity==1 || p.Id=="cellFlag" && Flag(i)=="")return false;
        }
        if(side=="bags" && p.Id is "bagEmpty" or "bagBonus" or "bagArt" or "bagLabel")return Installed(i)!=(p.Id=="bagEmpty");
        return p.Id switch{
            "qualityRow"=>Selected.High,"reservedRow"=>Selected.Locked,"use" or "useTitle" or "effect"=>Selected.Usable,
            "discard"=>!Selected.Locked,_=>true
        };
    }
    internal string? Art(string key,int i)=>key switch{
        _ when key.StartsWith("hud.")=>state.World?.Value(key),
        _ when key.StartsWith("guild.")=>state.Guild?.Value(key),
        _ when key.StartsWith("social.")=>state.Social?.Value(key),
        _ when key.StartsWith("npc.")=>state.Npc?.Value(key),
        _ when key.StartsWith("craft.")=>state.Book?.Value(key),
        _ when key.StartsWith("skill.")=>state.Skills?.Value(key),
        "sheet.item.icon"=>WindowViews.Icon(state.GearSlot),
        _ when key.StartsWith("sheet.slotIcon.") && int.TryParse(key[15..],out var g) && g is >=0 and <14=>WindowViews.Icon(g),
        "inventory.cell.icon"=>Current(i).Art,"item.icon"=>state.Guild?.Bank.Selected?.Icon ?? Selected.Art,"inventory.bag.icon"=>Items[15+i%2].Art,_=>null};
    internal string? Value(string key,int i)=>key switch{
        _ when key.StartsWith("account.")=>AccountPreview.Value(key,state.State),
        _ when key.StartsWith("quest.")=>state.Journal?.Value(key),
        _ when key.StartsWith("hud.")=>state.World?.Value(key),
        _ when key.StartsWith("guild.")=>state.Guild?.Value(key),
        _ when key.StartsWith("social.")=>state.Social?.Value(key),
        _ when key.StartsWith("npc.")=>state.Npc?.Value(key),
        _ when key.StartsWith("craft.")=>state.Book?.Value(key),
        _ when key.StartsWith("skill.")=>state.Skills?.Value(key),
        _ when WindowViews.Fields.TryGetValue(key,out var field)=>field.Value,
        "sheet.name"=>"Rowan","sheet.hint"=>$"{(state.EmptyGear?0:WindowViews.Gear.Count(n=>n!=""))} of 14 slots equipped • Tap a slot for details",
        "sheet.page"=>WindowViews.Character[WindowViews.Tab(state.State)]+" • "+(WindowViews.Tab(state.State)+1)+"/4",
        "sheet.item.slot"=>WindowViews.Slots[state.GearSlot],"sheet.item.name"=>WindowViews.Gear[state.GearSlot],
        "sheet.item.type"=>(state.GearSlot switch{6=>"Rare bow",11 or 12=>"Rare accessory",13=>"Rare companion",_=>"Rare armor"})+" • "+WindowViews.Slots[state.GearSlot],
        "sheet.item.key"=>WindowViews.Icon(state.GearSlot),"sheet.target"=>WindowViews.Classes[state.SwitchClass],
        "sheet.item.description"=>state.GearSlot==13?"A loyal travelling companion.":"Equipped by your active class.",
        _ when key.StartsWith("sheet.slotName.") && int.TryParse(key[15..],out var g) && g is >=0 and <14=>WindowViews.Filled(state,g)?WindowViews.Gear[g]:"Empty",
        "item.amount"=>Selected.Quantity>1?"the full stack of "+Selected.Quantity:"this item",
        "item.reason"=>Selected.Category switch{"Companion"=>"Discarding this item permanently removes your companion.","Quest"=>"This is a quest item. You may have to acquire it again to finish an objective.",_=>"This item is rare, bound or high quality. It may be difficult to replace."},
        "inventory.character" or "inventory.owner"=>"Rowan","inventory.classLevel"=>"Hunter • Level 48",
        "inventory.used"=>$"{Used}/{Capacity}","inventory.quantity"=>Quantity.ToString(),"inventory.rows"=>(Capacity/4).ToString(),
        "inventory.capacity"=>$"Capacity {Capacity} slots · 24 base"+(Capacity>24?" + 12 from bags":""),
        "inventory.gridTitle"=>$"Inventory Grid • 4 × {Capacity/4}",
        "inventory.bag.bonus"=>i==0?"+4":"+8","inventory.bag.name"=>Items[15+i%2].Name,"inventory.bag.empty"=>$"Bag {i+1}\nEmpty",
        "inventory.instructions"=>state.MoveSlot>=0?$"{Current(state.MoveSlot).Name} selected. Tap an empty slot, or hold and drag it to an empty slot. Tap it again for details.":
            "Drag an expansion bag onto a Bag slot. Drag an installed bag back to an empty inventory slot to remove it. Hold and drag other items to sort the inventory.",
        "inventory.revision"=>$"Server-authoritative 4×{Capacity/4} inventory • layout revision 8 • content revision 22 • selected character 72ba39d1… • server Phase Alpha",
        "inventory.cell.name"=>Current(i).Name,"inventory.cell.quantity"=>Current(i).Quantity.ToString(),"inventory.cell.flag"=>Flag(i),
        "inventory.cell.position"=>$"Slot {i+1}","inventory.cell.empty"=>(i+1).ToString(),
        "item.name"=>Selected.Name,"item.type"=>"Common "+Selected.Category,"item.description"=>Selected.Description,
        "item.owned"=>$"{Selected.Quantity} / {(Selected.Quantity==1?1:99)}","item.category"=>Selected.Category,"item.binding"=>Selected.Category=="Quest"?"Bound":"Unbound",
        "item.quality"=>"High Quality (HQ)","item.position"=>state.Guild?.Bank.Position ?? ItemPosition(),
        "item.move" when state.Guild is {BankRole:1,Bank.Source.Vault:true}=>"Withdrawal restricted",
        "item.move"=>Selected.Locked?"Locked by an active reservation":"Available","item.reserved"=>"2","item.version"=>"7",
        "item.definition"=>Selected.Key,"item.iconKey"=>"inventory."+Selected.Key.Replace('_','.'),
        "item.effect"=>Selected.Description+" Consumes one item from this stack.",
        "item.use"=>"Use "+Selected.Name,"item.discard"=>"Discard "+Selected.Name+"…",
        "item.warning"=>Selected.Locked?"This item is reserved by an active transaction and cannot be discarded right now.":"Discard permanently deletes the full stack from your Bag. Important, bound, quest, companion, furnishing, and high-quality items require an additional warning.",
        "item.help" when state.Guild is {} g=>g.Bank.Source.Vault?
            (g.BankRole==1?"Your guild rank cannot withdraw items.":"Hold and drag this item to your backpack to withdraw it."):
            "Hold and drag this item to the Guild Bank to deposit it.",
        "item.help"=>"Hold and drag this item to an empty slot, or tap it and then tap an empty slot. Equipment items open an authoritative side-by-side comparison. Equip and Replace automatically returns the item already in that slot to the bag before moving the selected item into the slot. Unequipping returns it to its preferred slot when available.",
        _=>null
    };

    internal LayerStyle? Style(LayoutPart p,int i,LayerStyle? style)
    {
        var s=style??LayerStyle.From(p);
        if(state.Guild is {} guild && p.Binding.StartsWith("guild."))return guild.Style(p,s);
        if(state.Social is {} social && p.Binding.StartsWith("social."))return social.Style(p,s);
        if(state.Npc is {} npc && p.Binding.StartsWith("npc."))return npc.Style(p,s);
        if(state.Book is {} book && p.Binding.StartsWith("craft."))return book.Style(p,s);
        if(state.Journal is {} log && p.Binding.StartsWith("quest."))return log.Style(p,s);
        if(state.Skills is {} skills && p.Binding.StartsWith("skill."))return skills.Style(p,s);
        return p.Id switch{
            "itemCell" when state.MoveSlot==i=>s with{Stroke="#E8C47A",Line=3},
            "itemCell" when ItemAt(i)<0=>s with{Fill="#211D18",Stroke="#9F7B42"},
            "itemCell" when s.Stroke=="#D8D8D8"=>s with{Stroke=Current(i).Color},
            "itemArt" when Current(i).Locked=>s with{Opacity=.55},
            "detailIcon" when s.Stroke=="#D6A43A"=>s with{Stroke=Selected.Color},
            "bagCell" when Installed(i)=>s with{Stroke="#D8D8D8"},
            "instructions" when state.MoveSlot>=0=>s with{Ink="#E8C47A"},_=>style
        };
    }

    private string ItemPosition(){
        int index=state.MoveSlot>=0 && ItemAt(state.MoveSlot)==state.ItemIndex?state.MoveSlot:
            Enumerable.Range(0,Capacity).FirstOrDefault(n=>ItemAt(n)==state.ItemIndex,-1);
        return index<0?"Sample only":$"Slot {index+1}";
    }

    internal Rect Cell(Rect frame,bool bag,int i){
        double edge=Math.Max(1,(frame.Width-26-15)/4);
        return new(frame.X+13+(i%4)*(edge+5),frame.Y+(bag?65:42)+i/4*(edge+5),edge,edge);
    }
    internal Rect StackBox(LayoutPart p,Rect parent,string band)
    {
        var box=p.Frame(band).Bounds(parent);
        double cell=Cell(box,false,0).Width;
        if(p.Id=="itemGrid")box.Height=Math.Max(1,box.Height-586+55+Capacity/4*(cell+5));
        if(p.Id=="expansion")box.Height=Math.Max(1,box.Height-207+65+cell+65);
        return box;
    }
    internal double Extent(LayoutPart p,Rect b,string band)=>p.Flow=="stack"?
        Math.Max(b.Height,p.Children.Where(x=>!x.Hidden && !x.Frame(band).Hide && state.ShowsPart(x,0) && Show(x,0,""))
        .Sum(child=>StackBox(child,b,band).Bottom-b.Top)+(p.Id=="bagViewport"?34:8)):p.ScrollHeight;
}

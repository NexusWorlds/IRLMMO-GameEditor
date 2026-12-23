using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

public sealed partial class Item
{
    internal void SetEquipmentStack()
    {
        MaximumStack=1;
        NotifyPropertyChanged(nameof(MaximumStack));
    }

    [JsonIgnore] public int WeaponDamageMin {get=>Setting("weaponDamageMin",1);set=>ChangeSetting("weaponDamageMin",value);}
    [JsonIgnore] public int WeaponDamageMax {get=>Setting("weaponDamageMax",3);set=>ChangeSetting("weaponDamageMax",value);}
    [JsonIgnore] public string WeaponDamageType {get=>Setting("weaponDamageType","physical");set=>ChangeSetting("weaponDamageType",value);}
    [JsonIgnore] public string WeaponHandedness {get=>Setting("weaponHandedness","one_hand");set=>ChangeSetting("weaponHandedness",value);}
}

public partial class MainWindow
{
    internal static void StartWorldRecord(ContentRecord row,ContentSnapshot snapshot)
    {
        if(!WorldReview.CanCreate(snapshot))return;
        void Settings(object data)=>(row.AdditionalFields??=new())["server"]=JsonSerializer.SerializeToElement(data);
        switch(row)
        {
            case Npc npc:
                npc.Role="Villager";
                Settings(new {canTalk=true,canInspect=true,interactionRadiusMeters=12,
                    markerAssetKey=snapshot.Npcs.Select(n=>n.MarkerAssetKey).OrderByDescending(k=>k.Contains("general_goods")).FirstOrDefault(k=>k.Length>0)??""});
                break;
            case Quest quest:
                quest.Type="quest";
                quest.MailOverflowRewards=true;
                break;
            case Item item:
                item.Category="material";
                Settings(new {itemType="material",rarity="common",isTradeable=true,isEnabled=true,
                    vendorPurchaseValue=0,vendorResaleBasisPoints=2500,weaponDamageMin=1,weaponDamageMax=3,
                    weaponDamageType="physical",weaponHandedness="one_hand"});
                break;
            case Enemy enemy:
                enemy.VariantKey=enemy.Id;
                enemy.SpeciesKey="animal";
                enemy.FactionKey="wildlife";
                enemy.Stats.MaxHealth=30;
                var m=enemy.Movement;
                m.DetectionRadiusMeters=350;m.InteractionRadiusMeters=12;m.EncounterTriggerRadiusMeters=8;
                m.LeashRadiusMeters=55;m.PursuitSpeedMetersPerSecond=2.2m;m.ReturnSpeedMetersPerSecond=2.3m;
                m.RespawnSeconds=90;
                break;
        }
    }

    private void NewItemSettings(StackPanel panel,Item item)
    {
        panel.Children.Add(Hint("Publish world creates a shared item. Pick any inventory pack icon, even unused art. Add a shop offer, drop or quest reward to put it in players’ hands."));
        var type=ChoiceList(["material","crafting_material","quest_item","armor","weapon","accessory","consumable"],nameof(Item.ItemType));
        type.ToolTip="Choose the gameplay type first. Equipment stacks to one and is available to all classes. Category controls grouping.";
        panel.Children.Add(Labeled("Item type",type));
        var extra=new StackPanel();
        panel.Children.Add(extra);
        void Draw()
        {
            extra.Children.Clear();
            string[] slots=item.ItemType switch
            {
                "armor"=>["head","face","back","chest","hands","waist","legs","feet","off_hand"],
                "accessory"=>["neck","ring_1","ring_2"],
                "weapon"=>["main_hand"], _=>[]
            };
            if(!slots.Contains(item.EquipmentSlot))item.EquipmentSlot=slots.FirstOrDefault()??"";
            if(slots.Length==0)return;
            item.SetEquipmentStack();
            extra.Children.Add(Labeled("Equipment slot",ChoiceList(slots,nameof(Item.EquipmentSlot))));
            if(item.ItemType!="weapon")return;
            extra.Children.Add(Field("Minimum damage",nameof(Item.WeaponDamageMin)));
            extra.Children.Add(Field("Maximum damage",nameof(Item.WeaponDamageMax)));
            extra.Children.Add(Labeled("Damage type",ChoiceList(["physical","magical"],nameof(Item.WeaponDamageType))));
            extra.Children.Add(Labeled("Hands",ChoiceList(["one_hand","two_hand"],nameof(Item.WeaponHandedness))));
        }
        type.AddHandler(Binding.SourceUpdatedEvent,new EventHandler<DataTransferEventArgs>((_,_)=>Draw()));
        Draw();
    }
}

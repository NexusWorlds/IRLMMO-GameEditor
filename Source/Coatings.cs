using IRLMMO.Visuals;
using IRLMMO.Publishing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

// Authoring values only. Gameplay consumes a verified item on the server.
internal sealed record WeaponCoating(int Version,int DurationMinutes,string Element,int BonusDamage,ActorEffect Effect)
{
    internal static readonly string[] Elements=["none","fire","frost","lightning"];
    internal static WeaponCoating? Read(JsonElement row)
    {
        if(row.ValueKind!=JsonValueKind.Object || row.EnumerateObject().Count()!=5 ||
           !row.TryGetProperty("version",out _) || !row.TryGetProperty("durationMinutes",out _) ||
           !row.TryGetProperty("element",out _) || !row.TryGetProperty("bonusDamage",out _) ||
           !row.TryGetProperty("effect",out var effect) || !EquipmentArt.ValidEffect(effect,true))return null;
        try{
            var p=row.Deserialize<WeaponCoating>(WorldReview.Json);
            return p is {Version:1,DurationMinutes:>=1 and <=240,BonusDamage:>=0 and <=1000} &&
                Elements.Contains(p.Element) && (p.Element=="none")== (p.BonusDamage==0) ? p:null;
        }catch(JsonException){return null;}
    }
}

internal static partial class WorldReview
{
    internal static string? EffectIssue(string kind,JsonElement? before,JsonElement after,ContentSnapshot snapshot)
    {
        if(kind is not ("item" or "npc"))return null;
        bool npc=kind=="npc";
        if(npc && !(snapshot.AdditionalFields?.TryGetValue("worldCustomEquipmentV1",out var equipment)==true && equipment.ValueKind==JsonValueKind.True))
        {
            static int? Style(JsonElement row,string key) =>
                row.ValueKind==JsonValueKind.Object && row.TryGetProperty("appearance",out var look) && look.ValueKind==JsonValueKind.Object &&
                look.TryGetProperty(key,out var value) && value.ValueKind==JsonValueKind.Number && value.TryGetInt32(out var style)?style:null;
            foreach(var slot in Appearance.StyleFields.Where(f=>AvatarLayer.IsEquipment(f.Category)))
            {
                var key=JsonNamingPolicy.CamelCase.ConvertName(slot.Property);
                var oldStyle=Style(before??default,key);
                var newStyle=Style(after,key);
                if(oldStyle!=newStyle && (slot.IsCustom(oldStyle??-1) || slot.IsCustom(newStyle??-1)))
                    return "Publish the matching avatar pack and enable worldCustomEquipmentV1 for custom NPC gear. Keep this draft.";
            }
        }
        string parent=npc?"appearance":"server",field=npc?"actorEffect":"weaponCoating";
        JsonElement Value(JsonElement r)=>r.ValueKind==JsonValueKind.Object && r.TryGetProperty(parent,out var obj) &&
            obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(field,out var value)?value:JsonSerializer.SerializeToElement<object?>(null);
        var previous=Value(before??default);
        var now=Value(after);
        bool consumable=!npc && after.TryGetProperty("server",out var s) && s.ValueKind==JsonValueKind.Object &&
            s.TryGetProperty("itemType",out var t) && t.ToString()=="consumable";
        if(before==null && consumable && now.ValueKind==JsonValueKind.Null)
            return "A new consumable needs a weapon coating definition.";
        if(!npc && now.ValueKind!=JsonValueKind.Null && !consumable)return "Remove the coating or select the consumable type.";
        if(JsonElement.DeepEquals(previous,now))return null;
        if(now.ValueKind!=JsonValueKind.Null && !(npc?EquipmentArt.ValidEffect(now):WeaponCoating.Read(now)!=null))
            return "Invalid "+field+". Reopen the effect editor.";
        var capability=npc?"worldActorEffectsV1":"worldWeaponCoatingsV1";
        if(!CanCreate(snapshot) || snapshot.AdditionalFields!.TryGetValue(capability,out var flag)!=true || flag.ValueKind!=JsonValueKind.True)
            return "Keep this draft. Publishing requires "+capability+" on the GameServer.";
        return AlignmentIssue(previous,now,snapshot);
    }
}

public sealed partial class Item
{
    internal void SetCoating(WeaponCoating? coating)
    {
        var server=JsonNode.Parse(AdditionalFields!["server"].GetRawText())!.AsObject();
        if(coating==null)server.Remove("weaponCoating");
        else {
            var value=JsonSerializer.SerializeToElement(coating,WorldReview.Json);
            if(ItemType!="consumable" || WeaponCoating.Read(value)==null)throw new InvalidDataException("Choose a valid consumable and coating.");
            server["weaponCoating"]=JsonNode.Parse(value.GetRawText());
        }
        AdditionalFields["server"]=JsonSerializer.SerializeToElement(server);
        NotifyPropertyChanged(nameof(AdditionalFields));
    }
}

public partial class EquipmentStudio
{
    internal const int SampleSwordStyle=13;
    private Action? updateBonus;
    internal ComboBox? ElementChoice;
    internal Slider? Duration,Damage;
    internal WeaponCoating? Coating=>ElementChoice?.SelectedItem is string element && draft.Effect!=null?
        new(1,(int)Duration!.Value,element,element=="none"?0:(int)Damage!.Value,draft.Effect):null;

    internal void ConfigureCoating(WeaponCoating? coating)
    {
        ElementChoice=new ComboBox{ItemsSource=WeaponCoating.Elements,SelectedItem=coating?.Element??"none"};
        var panel=new StackPanel{Margin=new Thickness(6)};
        var note=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)};
        Slider Numeric(int min,int max,int initial){
            var slider=new Slider{Minimum=min,Maximum=max,IsSnapToTickEnabled=true,TickFrequency=1,Value=initial};
            var row=new DockPanel();
            foreach(int step in new[]{-1,1}){
                var button=new Button{Content=step<0?"−1":"+1",MinWidth=43};
                DockPanel.SetDock(button,step<0?Dock.Left:Dock.Right);
                button.Click+=(_,_)=>slider.Value=Math.Clamp(slider.Value+step,min,max);
                row.Children.Add(button);
            }
            row.Children.Add(slider);panel.Children.Add(row);return slider;
        }
        panel.Children.Add(new TextBlock{Text="Bonus damage type",FontWeight=FontWeights.SemiBold});
        panel.Children.Add(ElementChoice);
        var amount=new TextBlock();panel.Children.Add(amount);
        Damage=Numeric(1,1000,Math.Max(1,coating?.BonusDamage??1));
        var time=new TextBlock();panel.Children.Add(time);
        Duration=Numeric(1,240,coating?.DurationMinutes??30);
        panel.Children.Add(note);
        panel.Children.Add(new TextBlock{Text="The preview weapon is a sample. The server must validate each use, target, expiry and hit. Selecting a flame alone grants no damage.",TextWrapping=TextWrapping.Wrap});
        void Update()
        {
            ((DockPanel)Damage.Parent).IsEnabled=ElementChoice.SelectedItem as string!="none";
            amount.Text=Damage.IsEnabled?$"Extra damage per eligible hit    +{Damage.Value}":"Cosmetic only";
            time.Text=$"Duration    {Duration.Value} minutes";
            note.Text=Coating is {} c?$"{c.Effect.Kind} effect   •   "+(c.Element=="none"?"No bonus":$"+{c.BonusDamage} {c.Element} damage"):
                "Select an animated effect before applying.";
            ValidateInput();
        }
        ElementChoice.SelectionChanged+=(_,_)=>Update();
        Damage.ValueChanged+=(_,_)=>Update();Duration.ValueChanged+=(_,_)=>Update();
        updateBonus=Update;
        Library.ItemsSource=options.Where(p=>p.Value.Effect!=null).Select(p=>p.Key).ToArray();
        Title="Weapon coating";
        ((TabItem)Tabs.Items[0]).Visibility=Visibility.Collapsed;
        Tabs.Items.Add(new TabItem{Header="Potion bonus",Content=panel,Padding=new Thickness(9,6,9,6)});
        Tabs.SelectedIndex=1;
        Confirm.Content="Apply coating";
        Message.Text="Consumable draft. Presets store visuals only. Choose damage separately in Potion bonus.";
        Update();
    }
}

public partial class MainWindow
{
    private void AddCoating(StackPanel panel,Item item,Action refresh)
    {
        if(!item.HasSetting("itemType"))return;
        bool has=item.HasSetting("weaponCoating");
        if(item.ItemType!="consumable" && !has)return;
        var saved=has?WeaponCoating.Read(item.AdditionalFields!["server"].GetProperty("weaponCoating")):null;
        var row=new WrapPanel();
        if(item.ItemType=="consumable")row.Children.Add(Button("Weapon coating…",()=>RunFileAction(()=>{
            if(androidDirectory==null)throw new InvalidDataException("Choose the Android project first.");
            var art=AvatarLayer.Load(androidDirectory);
            var weapon=AvatarLayer.Catalogue(art).First(l=>l.Key=="gearRightStyle" && l.Style==EquipmentStudio.SampleSwordStyle);
            var initial=EquipmentProfile.Plain with{Effect=saved?.Effect??new ActorEffect("fire","#FF591C",0,0,100,100,95,12,false)};
            var studio=new EquipmentStudio(androidDirectory,art,weapon,item.Name,initial){Owner=this};
            studio.ConfigureCoating(saved);
            if(studio.ShowDialog()!=true || studio.Coating==null)return;
            item.SetCoating(studio.Coating);refresh();Status.Text="Coating draft updated. Save this consumable.";
        })));
        if(has)row.Children.Add(Button("Remove coating",()=>{item.SetCoating(null);refresh();}));
        panel.Children.Add(row);
        if(saved!=null)panel.Children.Add(Hint($"{saved.Effect.Kind}  ·  {saved.DurationMinutes} min  ·  "+
            (saved.BonusDamage>0?$"+{saved.BonusDamage} {saved.Element} damage":"Cosmetic only")));
        var recipes=working.Recipes.Where(r=>r.Outputs.Any(o=>o.ItemDefinitionId==item.Id)).Select(r=>r.Name).ToArray();
        panel.Children.Add(Hint((recipes.Length==0?"Add this item as an output in Recipes → Alchemy.":"Crafted by "+string.Join(", ",recipes))+
            " Coating use and damage require GameServer support."));
    }
}

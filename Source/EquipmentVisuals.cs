using IRLMMO.Publishing;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal static partial class WorldReview
{
    internal static bool VisualsEnabled(ContentSnapshot snapshot)=>CanCreate(snapshot) &&
        snapshot.AdditionalFields!.TryGetValue("worldEquipmentVisuals",out var flag) && flag.ValueKind==JsonValueKind.True;

    internal static bool ProfilesEnabled(ContentSnapshot snapshot)=>VisualsEnabled(snapshot) &&
        snapshot.AdditionalFields!.TryGetValue("worldEquipmentProfilesV1",out var flag) && flag.ValueKind==JsonValueKind.True;

    internal static bool EffectsEnabled(ContentSnapshot snapshot)=>ProfilesEnabled(snapshot) &&
        snapshot.AdditionalFields!.TryGetValue("worldEquipmentProfilesV2",out var flag) && flag.ValueKind==JsonValueKind.True;

    internal static bool UsesAlignment(JsonElement value)=>value.ValueKind==JsonValueKind.Object &&
        (value.TryGetProperty("rotation",out _) || value.TryGetProperty("fireLength",out _) ||
         value.EnumerateObject().Any(p=>UsesAlignment(p.Value)));
    static bool Advanced(JsonElement data)=>data.ValueKind==JsonValueKind.Object &&
        (data.EnumerateObject().Any(p=>p.Name is "curve" or "second" or "attackOnly" or "coreColor" || Advanced(p.Value)) ||
         data.TryGetProperty("kind",out var k) && k.ValueKind==JsonValueKind.String && k.GetString() is "snow" or "hearts" or "leaves" or "bats" or "bubbles");
    static bool Workshop(JsonElement data)=>data.ValueKind==JsonValueKind.Object &&
        data.EnumerateObject().Any(p=>p.Name is "spread" or "lifetime" or "endColor" or "tintTo" || Workshop(p.Value) ||
            p.Name=="kind" && p.Value.ValueKind==JsonValueKind.String && p.Value.GetString() is "lights" or "butterflies" or "rainbow" or "heartorbit" or "swirl");
    internal static string? AlignmentIssue(JsonElement original,JsonElement current,ContentSnapshot snapshot)=>
        (Workshop(original)||Workshop(current) || current.ValueKind==JsonValueKind.Object && current.TryGetProperty("second",out _)) &&
        !(snapshot.AdditionalFields?.TryGetValue("worldEffectWorkshopV1",out var workshop)==true && workshop.ValueKind==JsonValueKind.True)
        ?"Keep this draft until the server advertises worldEffectWorkshopV1.":
        (Advanced(original)||Advanced(current)) &&
        !(snapshot.AdditionalFields?.TryGetValue("worldAdvancedEffectsV1",out var advanced)==true && advanced.ValueKind==JsonValueKind.True)
        ?"Save locally until the server advertises worldAdvancedEffectsV1.":
        (UsesAlignment(original) || UsesAlignment(current)) &&
        !(snapshot.AdditionalFields?.TryGetValue("worldEffectAlignmentV1",out var flag)==true && flag.ValueKind==JsonValueKind.True)
        ?"Keep this draft. Rotation and fire length require worldEffectAlignmentV1 on the GameServer.":null;

    internal static JsonElement ItemVisual(JsonElement row)=>
        row.ValueKind==JsonValueKind.Object && row.TryGetProperty("server",out var cfg) && cfg.ValueKind==JsonValueKind.Object &&
        cfg.TryGetProperty("avatarOverrides",out var styles)?styles:JsonSerializer.SerializeToElement(new{});

    internal static string? VisualIssue(JsonElement? before,JsonElement after,ContentSnapshot snapshot)
    {
        var styles=ItemVisual(after);
        var original=ItemVisual(before??default);
        bool changed=!JsonElement.DeepEquals(original,styles);
        var slot=after.TryGetProperty("equipmentSlot",out var target)?target.GetString():"";
        if(!changed && (before==null || before.Value.TryGetProperty("equipmentSlot",out var old) && old.GetString()==slot))return null;
        if(changed && !VisualsEnabled(snapshot))return "Install Equipment Visuals R5 on the GameServer and refresh the snapshot to publish worn artwork. Keep this draft.";
        var type=after.TryGetProperty("server",out var server) && server.TryGetProperty("itemType",out var t)?t.GetString():"";
        if(EquipmentArt.Error(type,slot,styles) is {} error)return error;
        static bool Custom(JsonElement data)=>data.ValueKind==JsonValueKind.Object && data.EnumerateObject().Any(p=>
            p.Value.ValueKind==JsonValueKind.Number && p.Value.TryGetInt32(out var n) && n is >=1000 and <2000);
        if((Custom(styles)||Custom(original)) && !(snapshot.AdditionalFields?.TryGetValue("worldCustomEquipmentV1",out var cap)==true && cap.ValueKind==JsonValueKind.True))
            return "Publish the matching avatar pack and enable worldCustomEquipmentV1 first. Keep this draft.";
        static bool Animated(JsonElement data)=>data.ValueKind==JsonValueKind.Object &&
            data.TryGetProperty("equipmentVisuals",out var profiles) && profiles.ValueKind==JsonValueKind.Object &&
            profiles.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.Object && p.Value.TryGetProperty("effect",out _));
        if((Animated(styles)||Animated(original))&&!EffectsEnabled(snapshot))
            return "Animated equipment requires worldEquipmentProfilesV2. Keep this draft until the server supports effects.";
        if(AlignmentIssue(original,styles,snapshot) is {} issue)return issue;
        if(!ProfilesEnabled(snapshot) && (styles.TryGetProperty("equipmentVisuals",out _) ||
            original.ValueKind==JsonValueKind.Object && original.TryGetProperty("equipmentVisuals",out _)))
            return "Equipment profiles require server support (worldEquipmentProfilesV1). Keep this draft or restore the original appearance.";
        return null;
    }
}

public sealed partial class Item
{
    internal void AssignLayer(AvatarLayer? layer,EquipmentProfile? profile=null)
    {
        if(!HasSetting("itemType"))throw new InvalidDataException("Open a server snapshot to edit item appearances.");
        var map=new JsonObject();
        if(layer!=null) {
            map[layer.Key]=layer.Style;
            if(profile!=null)map["equipmentVisuals"]=profile.For(layer);
        }
        if(EquipmentArt.Error(ItemType,EquipmentSlot,JsonSerializer.SerializeToElement(map)) is {} why)
            throw new InvalidDataException(why);
        var server=JsonNode.Parse(AdditionalFields!["server"].GetRawText())!.AsObject();
        server["avatarOverrides"]=map;
        AdditionalFields["server"]=JsonSerializer.SerializeToElement(server);
        NotifyPropertyChanged(nameof(AdditionalFields));
    }
}

public partial class MainWindow
{
    internal static AuditRow[] WornChoices(ContentAudit audit,Item item)
    {
        var keys=EquipmentArt.Keys(item.EquipmentSlot);
        return audit.Rows.Values.Where(r=>r.Value is AvatarLayer {Equipment:true} layer && keys.Contains(layer.Key)).ToArray();
    }

    internal static void ConfigureWornPicker(LibraryView view,AvatarPreview preview,Item item)
    {
        view.Accept.Content="Use this style";
        view.Footer.Text="Select to try on. Double-click or choose Use this style to apply to this item. Cancel keeps the current look.";
        view.SetUsageChoices(["All","No item use","Unused by items and NPCs","On items","NPC only","Reserved"]);
        ExplainRelease(view.Tool("Unused gear",()=>view.Usage.SelectedItem="No item use"),"Find new designs",
            "Show compatible styles without an item assignment, including NPC-only appearances. Reserved styles stay hidden.");
        ExplainRelease(view.Tool("No item or NPC",()=>view.Usage.SelectedItem="Unused by items and NPCs"),"Find unique designs",
            "Exclude every item, NPC and reservation in this draft. Players’ personal outfits are outside the draft.");
        var profile=EquipmentProfile.Read(item);
        bool worn=true;
        void Show(AuditRow? row)
        {
            if(row?.Value is not AvatarLayer layer)return;
            view.Preview.Source=worn?preview.Render(AvatarLayer.Wear([layer]),layer.Skin,profile):
                profile==null?row.Picture:preview.Isolate(layer.Skin,profile);
            view.Description.Text=$"{layer.Key} = {layer.Style}  ·  avatar.irlpak\n"+(row.Reserved?"Reserved for future use. ":"")+
                (item.EquipmentSlot=="main_hand" && layer.Key=="gearLeftStyle"?
                "Left-hand art for a main-hand weapon. An equipped off-hand can cover it.":"This changes only the worn layer. The inventory icon stays the same.");
        }
        view.Changed+=Show;
        var toggle=view.Tool("Show layer only",()=>{});
        toggle.Click+=(_,_)=>{worn=!worn;toggle.Content=worn?"Show layer only":"Try on";Show(view.Current);};
        ExplainRelease(toggle,"Preview mode","Switch between a sample character and the isolated layer. The character uses default colours.");
        Show(view.Current);
    }

    private void EditWornArt(StackPanel panel,Item item,Action refresh)
    {
        if(!item.HasSetting("itemType"))return;
        var profile=EquipmentProfile.Read(item);
        bool enabled=profile==null?WorldReview.VisualsEnabled(baseline):
            profile.Effect!=null?WorldReview.EffectsEnabled(baseline):WorldReview.ProfilesEnabled(baseline);
        if(profile?.Effect is {} fx)panel.Children.Add(Hint($"Animated effect  ·  {fx.Kind}  ·  {fx.Color}  ·  {fx.Opacity}% opacity"));
        var entries=AvatarLayer.Overrides(item).ToArray();
        var allowed=EquipmentArt.Keys(item.EquipmentSlot);
        bool compatible=allowed.Length>0 && item.ItemType==(item.EquipmentSlot=="main_hand"?"weapon":"armor");
        if(!compatible && entries.Length==0)
        {
            if(item.EquipmentSlot.Length>0)panel.Children.Add(Hint("This slot has no LayerLab clothing or weapon layer."));
            return;
        }
        void Apply(AvatarLayer? layer,EquipmentProfile? effects=null)
        {
            item.AssignLayer(layer,effects);
            refresh();
            Status.Text="Appearance changed in this item. Save the record, then review it in Publish world.";
        }
        var buttons=new WrapPanel();
        if(compatible && entries.Length==1 && allowed.Contains(entries[0].Key)) {
            buttons.Children.Add(Button("Visual effects & colours",()=>RunFileAction(()=>{
                if(androidDirectory==null)throw new InvalidDataException("Choose the Android project first.");
                var art=AvatarLayer.Load(androidDirectory);
                var layer=AvatarLayer.Catalogue(art).Single(l=>l.Key==entries[0].Key && l.Style==entries[0].Style);
                var editor=new EquipmentStudio(androidDirectory,art,layer,item.Name,profile){Owner=this};
                if(editor.ShowDialog()!=true)return;
                Apply(layer,editor.Selection);
            })));
            if(profile!=null)buttons.Children.Add(Button("Remove effects",()=>RunFileAction(()=>{
                if(androidDirectory==null)throw new InvalidDataException("Choose the Android project first.");
                var layer=AvatarLayer.Catalogue(AvatarLayer.Load(androidDirectory)).Single(l=>l.Key==entries[0].Key && l.Style==entries[0].Style);
                Apply(layer);
            })));
        }
        if(compatible)buttons.Children.Add(ExplainRelease(Button("Choose worn art…",()=>RunFileAction(()=>{
            if(androidDirectory==null)throw new InvalidDataException("Choose the Android project to load LayerLab artwork.");
            var preview=AvatarLayer.Load(androidDirectory);
            var choices=WornChoices(Audit(),item);
            if(choices.Length==0)throw new InvalidDataException("No compatible artwork found in the LayerLab atlas.");
            var current=choices.FirstOrDefault(r=>r.Value is AvatarLayer l && entries.Contains((l.Key,l.Style)));
            var selected=PickRows("Worn art · "+item.Name,choices,current,true,configure:(view,_,_)=>ConfigureWornPicker(view,preview,item));
            if(selected?.Value is AvatarLayer layer)Apply(layer,profile);
        })),"Choose worn art","Browse compatible layers. The sample avatar updates on selection. Confirm the choice, save this item and publish its server record. No pack rebuild is needed for shipped styles."));
        if(entries.Length>0)buttons.Children.Add(ExplainRelease(Button("Clear style",()=>Apply(null)),"Remove this override",
            "Restore the underlying character layer when this item is equipped. Keeps all stats, slot, icon and other items unchanged. Revert discards unsaved changes."));
        if(entries.Any(pair=>!allowed.Contains(pair.Key)))panel.Children.Add(Hint("The old style does not fit this slot. Replace it or clear it before publishing."));
        panel.Children.Add(new Border{BorderThickness=new Thickness(3,0,0,0),BorderBrush=Brush(enabled?"#138A31":"#AA7506"),Child=buttons});
        if(profile!=null && !enabled){
            panel.Children.Add(Hint("Draft only. Save the item to keep its colours. Publishing requires server support for equipment profiles."));
            return;
        }
        panel.Children.Add(Hint(enabled?"Direct to server · Save and use Publish world. Verify new artwork in both packs first.":
            "Draft only · Install Equipment Visuals R5 and refresh the snapshot before publishing artwork."));
    }
}

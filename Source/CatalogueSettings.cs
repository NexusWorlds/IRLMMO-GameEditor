using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

// Keep the server projection intact, including unknown fields. Avoid a second copy of
// the same setting in the draft, so a snapshot refresh can reconcile individual edits.
public abstract partial class ContentRecord
{
    internal bool HasSetting(string key) => AdditionalFields?.TryGetValue("server",out var server)==true &&
        server.ValueKind==JsonValueKind.Object && server.TryGetProperty(key,out var field) &&
        field.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    protected T Setting<T>(string key,T fallback) => HasSetting(key) ?
        AdditionalFields!["server"].GetProperty(key).Deserialize<T>()! : fallback;

    protected void ChangeSetting<T>(string key,T value)
    {
        if(!HasSetting(key)) return;
        var server=JsonNode.Parse(AdditionalFields!["server"].GetRawText())!.AsObject();
        server[key]=JsonSerializer.SerializeToNode(value);
        AdditionalFields["server"]=JsonSerializer.SerializeToElement(server);
    }
}

public sealed partial class Npc
{
    [JsonIgnore] public string MarkerAssetKey {get=>Setting("markerAssetKey","");set=>ChangeSetting("markerAssetKey",value);}
    [JsonIgnore] public double InteractionRadiusMeters {get=>Setting("interactionRadiusMeters",0d);set=>ChangeSetting("interactionRadiusMeters",value);}
    [JsonIgnore] public bool CanTalk {get=>Setting("canTalk",false);set=>ChangeSetting("canTalk",value);}
    [JsonIgnore] public bool CanInspect {get=>Setting("canInspect",false);set=>ChangeSetting("canInspect",value);}
}

public sealed partial class Item
{
    [JsonIgnore] public string Rarity {get=>Setting("rarity","");set=>ChangeSetting("rarity",value);}
    [JsonIgnore] public bool IsTradeable {get=>Setting("isTradeable",false);set=>ChangeSetting("isTradeable",value);}
    [JsonIgnore] public bool IsEnabled {get=>Setting("isEnabled",false);set=>ChangeSetting("isEnabled",value);}
    [JsonIgnore] public long VendorPurchaseValue {get=>Setting("vendorPurchaseValue",0L);set=>ChangeSetting("vendorPurchaseValue",value);}
    [JsonIgnore] public int VendorResaleBasisPoints {get=>Setting("vendorResaleBasisPoints",0);set=>ChangeSetting("vendorResaleBasisPoints",value);}
    [JsonIgnore] public string ItemType {get=>Setting("itemType","");set=>ChangeSetting("itemType",value);}
}

public partial class MainWindow
{
    private void NpcSettings(StackPanel panel,Npc npc)
    {
        if(!npc.HasSetting("canTalk")) return;
        if(!WorldReview.Expanded(baseline))
        {
            panel.Children.Add(Hint("For interaction range, talk, inspect and map markers, install World Publishing R3 and refresh the server snapshot."));
            return;
        }
        panel.Children.Add(Field("Interaction range in metres (1–500)",nameof(Npc.InteractionRadiusMeters)));
        panel.Children.Add(EnemyFlag("Can talk",nameof(Npc.CanTalk)));
        panel.Children.Add(EnemyFlag("Can inspect",nameof(Npc.CanInspect)));
        panel.Children.Add(Labeled("Map marker",LookupPicker(Keys(working.Npcs.Select(n=>n.MarkerAssetKey)),nameof(Npc.MarkerAssetKey))));
        panel.Children.Add(Hint("A marker selects existing art. Changing the marker does not add a shop or unlock a class. Leave talking enabled for quest contacts."));
    }

    private void ItemSettings(StackPanel panel,Item item)
    {
        if(!item.HasSetting("rarity"))return;
        if(!WorldReview.Expanded(baseline))
        {
            panel.Children.Add(Hint("For rarity, trading and vendor values, install World Publishing R3 and refresh the server snapshot."));
            return;
        }
        panel.Children.Add(Labeled("Rarity",ChoiceList(["common","uncommon","rare","epic","legendary"],nameof(Item.Rarity))));
        panel.Children.Add(EnemyFlag("Tradeable",nameof(Item.IsTradeable)));
        panel.Children.Add(EnemyFlag("Enabled",nameof(Item.IsEnabled)));
        if(item.HasSetting("vendorPurchaseValue"))
            panel.Children.Add(Field("Base vendor value in gold",nameof(Item.VendorPurchaseValue)));
        panel.Children.Add(Field("Resale rate in basis points (2,500 = 25%)",nameof(Item.VendorResaleBasisPoints)));
        panel.Children.Add(Hint("The NPC shop offer sets the price players pay at that shop. Binding rules still apply to trades."));
    }
}

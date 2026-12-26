using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

// The wearable style in a server record is zero-based. Spine skin numbers start at one.
internal sealed record AvatarLayer(string Skin,string Label,string Category,string Property,int Style)
{
    internal static bool IsEquipment(string category) => category is "gear_right" or "gear_left" or "top" or "bottom" or "boots" or "gloves" or "eyewear" or "helmet" or "back";
    internal bool Equipment => IsEquipment(Category);
    internal bool CustomEquipment => Equipment && Style is >=1000 and <2000;
    internal string? CustomName {get;init;}
    internal bool EarlierVersion {get;init;}
    internal string DisplayName=>EarlierVersion?Name+" (earlier "+Style+")":Name;
    internal string Name => CustomName??Label+" "+(Style+1).ToString("00");
    internal string Key => JsonNamingPolicy.CamelCase.ConvertName(Property);
    internal static AvatarPreview Load(string android)=>AvatarPreview.Load(Path.Combine(android,"app","src","main","assets","avatar","layerlab"));
    internal static IEnumerable<AvatarLayer> Catalogue(AvatarPreview preview)
    {
        foreach(var id in preview.AvailableLayers)
        {
            if(id=="skin/skin_1"){yield return new(id,"Base skin","skin","",0);continue;}
            var category=id.Split('/')[0];
            var field=Appearance.StyleFields.FirstOrDefault(f=>f.Category==(category=="hair_hat"?"hair_short":category));
            if(field==null || !int.TryParse(id.Split('_').Last(),out var num) || num<1)continue;
            yield return new(id,category=="hair_hat"?"Hair under helmet":field.Label,category,field.Property,num-1){CustomName=preview.Label(id),EarlierVersion=preview.EarlierVersion(id)};
        }
    }

    internal static IEnumerable<(string Key,int Style)> Overrides(Item item)
    {
        if(item.AdditionalFields?.TryGetValue("server",out var info)!=true || info.ValueKind!=JsonValueKind.Object ||
            !info.TryGetProperty("avatarOverrides",out var overrides) || overrides.ValueKind!=JsonValueKind.Object)yield break;
        foreach(var pair in overrides.EnumerateObject())
            if(pair.Value.ValueKind==JsonValueKind.Number && pair.Value.TryGetInt32(out var style))yield return (pair.Name,style);
    }

    internal static Appearance Wear(IEnumerable<AvatarLayer> layers)
    {
        var look=new Appearance();
        foreach(var layer in layers)
        {
            if(layer.Property.Length>0)typeof(Appearance).GetProperty(layer.Property)!.SetValue(look,layer.Style);
            if(layer.Category=="hair_hat")look.HelmetStyle=0;
        }
        return look;
    }
}

internal sealed partial class ContentAudit
{
    private void AddLayerLab(Item[] items,Npc[] npcs)
    {
        if(android==null)return;
        AvatarPreview preview;
        try{preview=AvatarLayer.Load(android);}
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            Add(new("LayerLab","catalogue","Avatar catalogue unavailable","Source",ex){Detail=ex.Message,Problems={"Check the Android avatar atlas."}});
            return;
        }
        var index=new Dictionary<(string,int),AuditRow>();
        foreach(var layer in AvatarLayer.Catalogue(preview))
        {
            var row=Add(new("LayerLab",layer.Skin,layer.DisplayName,layer.Label,layer){
                Pack=layer.CustomName!=null?"Custom equipment":layer.Equipment?"Equipment":"Character",
                Detail=(layer.Property==""?"Base layer":$"{layer.Key} = {layer.Style}")+"  ·  avatar.irlpak",
                Art=()=>preview.Isolate(layer.Skin)});
            if(layer.Category!="hair_hat")index[(layer.Key,layer.Style)]=row;
        }
        foreach(var item in items)
        foreach(var (key,style) in AvatarLayer.Overrides(item))
        {
            if(style<0)continue;
            if(index.TryGetValue((key,style),out var art))
                Link(Record(item),art,"Equipped · "+item.EquipmentSlot,false);
            else Record(item)?.Problems.Add($"Unknown avatar layer {key} = {style}");
        }
        foreach(var npc in npcs)
        {
            Link(Record(npc),Find("LayerLab","skin/skin_1"),"Base skin",false);
            foreach(var field in Appearance.StyleFields)
            {
                int style=field.Read(npc.Appearance);
                if(style<0)continue;
                string type=field.Category=="hair_short" && npc.Appearance.HelmetStyle>=0?"hair_hat":field.Category;
                Link(Record(npc),Find("LayerLab",$"{type}/{type}_f_{style+1}"),"NPC appearance",false);
            }
        }
    }
}

public partial class MainWindow
{
    private FrameworkElement LayerCards(AvatarPreview preview,AvatarLayer[] layers,double height,EquipmentProfile? profile=null)
    {
        var panel=new WrapPanel {Margin=new Thickness(0,4,0,2)};
        void Card(ImageSource art,string label,string tip)
        {
            var tile=new StackPanel();
            tile.Children.Add(new Border{Background = WebsiteTheme.Card,CornerRadius=new CornerRadius(5),Padding=new Thickness(8),
                Child=new Image{Height=height,Width=height,Source=art,Stretch=Stretch.Uniform}});
            tile.Children.Add(new TextBlock{Text=label,TextAlignment=TextAlignment.Center,FontSize=12,Margin=new Thickness(0,4,0,0)});
            panel.Children.Add(ExplainRelease(new Border{Child=tile,Margin=new Thickness(0,0,8,4)},label,tip));
        }
        Card(preview.Render(AvatarLayer.Wear(layers),layers.FirstOrDefault()?.Skin,profile),"Equipped","LayerLab sample at peak colour strength. The inventory icon is separate.");
        foreach(var layer in layers)
            Card(preview.Isolate(layer.Skin,profile),layer.Name,layer.Skin+"\n"+layer.Key+" = "+layer.Style);
        return panel;
    }

    private void AddWornAppearance(StackPanel panel,Item item,Action refresh)
    {
        var entries=AvatarLayer.Overrides(item).ToArray();
        if(entries.Length==0 && string.IsNullOrEmpty(item.EquipmentSlot) && item.ItemType!="weapon")return;
        panel.Children.Add(new TextBlock{Text="Avatar appearance · LayerLab",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,9,0,3)});
        if(entries.Length==0)panel.Children.Add(Hint("No worn LayerLab style assigned. Changing the inventory icon leaves the avatar unchanged."));
        else try
        {
            if(androidDirectory==null)throw new InvalidDataException("Choose the Android project to load the LayerLab atlas.");
            var preview=AvatarLayer.Load(androidDirectory);
            var layers=AvatarLayer.Catalogue(preview).Where(l=>l.Category!="hair_hat" && entries.Contains((l.Key,l.Style))).ToArray();
            if(layers.Length>0)panel.Children.Add(LayerCards(preview,layers,105,EquipmentProfile.Read(item)));
            foreach(var (key,style) in entries)
            {
                var layer=layers.FirstOrDefault(l=>l.Key==key && l.Style==style);
                if(layer==null){panel.Children.Add(Hint(key+" = "+style+(style<0?" · Hidden":" · Missing layer")));continue;}
                int count=1+working.Items.Count(i=>i.Id!=item.Id && AvatarLayer.Overrides(i).Contains((key,style)));
                panel.Children.Add(Hint($"{key} = {style}  ·  {count} item{(count==1?"":"s")}\n{layer.Skin}"));
                panel.Children.Add(ExplainRelease(Button("Where used",()=>{
                    if(Audit().Find("LayerLab",layer.Skin) is {} row)Inspect(row);
                }),"Shared artwork","See every item and NPC using this visual in the current draft."));
            }
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){panel.Children.Add(Hint("Appearance unavailable · "+ex.Message));}
        EditWornArt(panel,item,refresh);
    }

    private void ShowLayer(AvatarLayer layer)
    {
        if(androidDirectory==null)return;
        RunFileAction(()=>{
            var win=WindowFor("LayerLab · "+layer.Name);
            var content=new StackPanel{Margin=new Thickness(18)};
            content.Children.Add(LayerCards(AvatarLayer.Load(androidDirectory),[layer],220));
            content.Children.Add(Hint(layer.Skin+(layer.Property==""?"":$"  ·  {layer.Key} = {layer.Style}")));
            if(layer.Equipment)content.Children.Add(Button("Import artwork using this template",()=>RunFileAction(()=>{
                var importer=new GearImportWindow(androidDirectory,layer){Owner=win};
                if(importer.ShowDialog()==true){
                    win.Close();sources=null;RefreshLibrary();
                    Status.Text="Added "+importer.Saved+". Sync Windows and rebuild the avatar packs before publishing.";
                }
            })));
            if(layer.Equipment)content.Children.Add(Button("Visual effects & colours",()=>RunFileAction(()=>{
                var studio=new EquipmentStudio(androidDirectory,AvatarLayer.Load(androidDirectory),layer,"Preset workshop",null,previewOnly:true){Owner=win};
                studio.ShowDialog();
            })));
            content.Children.Add(Buttons(Button("Copy skin ID",()=>Clipboard.SetText(layer.Skin)),Button("Close",win.Close)));
            win.Content=content;win.SizeToContent=SizeToContent.WidthAndHeight;win.ShowDialog();
        });
    }
}

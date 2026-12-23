using IRLMMO.Visuals;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using IRLMMO.Publishing;

namespace IRLMMO.GameEditor;

internal sealed record EquipmentProfile(string Color,string Accent,int Strength,int Pulse,int PeriodMs,ActorEffect? Effect=null,string? TintTo=null)
{
    internal static readonly EquipmentProfile Plain=new("#FFFFFF","#FFFFFF",100,0,2000);
    internal static readonly Dictionary<string,EquipmentProfile> Examples=new() {
        ["Original"]=Plain,
        ["Glacier"]=new("#73D9FF","#D6FAFF",95,30,2400),
        ["Ember"]=new("#FF7141","#FFBA52",100,55,1500),
        ["Amethyst"]=new("#BD81FF","#F8C9FF",95,40,3000),
        ["Forest"]=new("#63D99B","#ACFF91",90,0,2000),
        ["Rose gold"]=new("#FF9CA0","#FFDC92",80,0,2000),
        ["Storm steel"]=new("#7191B7","#97ADC3",85,0,2000)
    };
    internal JsonObject For(AvatarLayer layer)
    {
        var profile=new JsonObject{
            ["version"]=Effect==null?1:2,["style"]=layer.Style,["color"]=Color,["accent"]=Accent,
            ["strength"]=Strength,["pulse"]=Pulse,["periodMs"]=PeriodMs
        };
        if(TintTo!=null)profile["tintTo"]=TintTo;
        if(Effect!=null)profile["effect"]=JsonSerializer.SerializeToNode(Effect);
        return new JsonObject{[layer.Key]=profile};
    }
    internal static EquipmentProfile? Read(Item item)
    {
        var entries=AvatarLayer.Overrides(item).Take(2).ToArray();
        if(entries.Length!=1)return null;
        var (key,n)=entries[0];
        var styles=item.AdditionalFields!["server"].GetProperty("avatarOverrides");
        if(!styles.TryGetProperty("equipmentVisuals",out var data) || !EquipmentArt.ValidProfile(data,key,n))return null;
        var p=data.GetProperty(key);
        return new(p.GetProperty("color").GetString()!,p.GetProperty("accent").GetString()!,
            p.GetProperty("strength").GetInt32(),p.GetProperty("pulse").GetInt32(),p.GetProperty("periodMs").GetInt32(),
            p.TryGetProperty("effect",out var effect)?effect.Deserialize<ActorEffect>():null,p.TryGetProperty("tintTo",out var target)?target.GetString():null);
    }

    internal Color Tint(string slot)
    {
        var rgb=(Color)ColorConverter.ConvertFromString(slot.StartsWith("top_arm_") || slot is "helmet_back" or "bottom_l" or "bottom_r"?Accent:Color);
        byte Channel(byte c)=>(byte)Math.Round(255+(c-255)*Strength/100d);
        return System.Windows.Media.Color.FromRgb(Channel(rgb.R),Channel(rgb.G),Channel(rgb.B));
    }
}

// Presets are independent copies. Editing a preset cannot silently change published equipment.
internal sealed class GearPresets(string path)
{
    internal static string Location=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO","GameEditor","equipment-presets.json");
    internal Dictionary<string,EquipmentProfile> Load()
    {
        var all=new Dictionary<string,EquipmentProfile>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(path))return all;
        var entries=JsonSerializer.Deserialize<Dictionary<string,EquipmentProfile>>(File.ReadAllBytes(path))
            ?? throw new InvalidDataException("Empty equipment preset library.");
        foreach(var (key,profile) in entries) {
            if(profile==null || !EquipmentArt.ValidProfile(JsonSerializer.SerializeToElement(
                profile.For(new AvatarLayer("","","top","TopStyle",0))),"topStyle",0))
                throw new InvalidDataException("Invalid preset "+key);
            all.Add(key,profile);
        }
        return all;
    }
    internal void Change(string name,EquipmentProfile? profile)
    {
        if(name.Trim().Length is <1 or >48 || EquipmentProfile.Examples.Keys.Concat(SeasonalLibrary.All.Keys).Any(k=>k.Equals(name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Choose a unique preset name of 1–48 characters.");
        var all=Load();
        if(profile==null)all.Remove(name);
        else if(!all.TryAdd(name,profile))throw new InvalidDataException("That name already exists. Choose a different name.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(all,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(temp,path,true);
    }
}

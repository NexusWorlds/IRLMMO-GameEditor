using System.IO;
using System.Resources;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IRLMMO.Authoring;

public sealed record MarketListing(string Vendor,string Id,string ItemId,int Price,string CurrencyType,
    int Quantity,int MaximumPurchase,bool Enabled);

public static class ShopRules
{
    public const string Gold="gold", Tokens="frostlight";
    const string Market="adventure.frostlight_market_preview.";
    public const string Merry=Market+"merchant", Holly=Market+"tailor", Pipkin=Market+"keeper";
    public static bool Seasonal(string id)=>id is Merry or Holly or Pipkin;
    // These dedicated village contracts have their own ownership, resale and payment flows.
    public static bool GoldOnly(string id)=>id is "npc.vendor.pet.hilda_nadir.v1" or "npc.vendor.furniture.v1";
    public static bool Supported(string vendor,string currency)=>currency==Gold||currency==Tokens&&!GoldOnly(vendor);
    public static bool ReservedPet(string id)=>id is "festival_gift_lollipop" or "festival_gift_crystal"
        or "companion_pet_lollipop" or "companion_pet_crystal" or "world_boss_pet_cage_lollipop" or "world_boss_pet_cage_crystal";
    static readonly Lazy<MarketListing[]> seed=new(()=>{
        var asm=typeof(ShopRules).Assembly;
        var name=asm.GetManifestResourceNames().Single(n=>n.EndsWith(".ShopDefaults.resources",StringComparison.Ordinal));
        var json=new ResourceManager(name[..^10],asm).GetString("Offers")??throw new InvalidDataException("Missing vendor catalogue.");
        var rows=JsonSerializer.Deserialize<MarketListing[]>(json,JsonSerializerOptions.Web)!;
        Validate(rows);
        return rows;
    });
    public static MarketListing[] Defaults()=>seed.Value.ToArray();
    public static void Validate(MarketListing[] rows){
        if(rows.Length>120)throw new InvalidDataException("The festival supports up to 120 offers.");
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items=new HashSet<(string,string)>();
        foreach(var r in rows){
            if(r==null || !Seasonal(r.Vendor) || !Regex.IsMatch(r.Id??"",@"\A[a-zA-Z0-9_.-]{1,100}\z") ||
                !ids.Add(r.Id!) || string.IsNullOrWhiteSpace(r.ItemId)||r.ItemId.Length>180 || !items.Add((r.Vendor,r.ItemId)))
                throw new InvalidDataException("Choose one listing per item in each shop and keep unique offer IDs.");
            if(!Supported(r.Vendor,r.CurrencyType) || r.Price is <1 or >100000000 ||
                r.Quantity is <1 or >9999 || r.MaximumPurchase is <1 or >9999 || (long)r.Quantity*r.MaximumPurchase>9999)
                throw new InvalidDataException("Choose Gold or Frostlight Tokens, a positive price and up to 9,999 items per order.");
            bool parcel=r.ItemId is "festival_gift_lollipop" or "festival_gift_crystal";
            if(r.Vendor==Pipkin ? !parcel : ReservedPet(r.ItemId)||r.ItemId.StartsWith("companion_pet_")||r.ItemId.StartsWith("world_boss_pet_cage_"))
                throw new InvalidDataException("Keep the two exclusive holiday parcels at Pipkin's stall.");
            if((parcel||r.ItemId.StartsWith("festival_santa_")) && (r.Quantity!=1||r.MaximumPurchase!=1))
                throw new InvalidDataException("Costume pieces and pet parcels are sold one at a time.");
        }
    }
}

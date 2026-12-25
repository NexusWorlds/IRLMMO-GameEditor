using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Core.Combat;
using IRLMMO.Authoring;
using IRLMMO.Publishing;

namespace IRLMMO.Api.Endpoints;

// Operates on the transaction's tracked records and a detached copy of runtime settings.
// There is no database or process-wide write in this planner.
internal sealed partial class WorldMutation(IEnumerable<object> rows, PublishedWorld next, Guid actor)
{
    internal readonly List<object> Inserts = [];
    private readonly ILookup<Type,object> records = rows.ToLookup(x => x.GetType());
    private IEnumerable<T> All<T>() => records[typeof(T)].Cast<T>().Concat(Inserts.OfType<T>());
    private T Get<T>(Func<T,bool> match) where T:class =>
        All<T>().SingleOrDefault(match) ?? throw new InvalidDataException(
            $"{typeof(T).Name} has no matching stored row. Refresh the snapshot or use Individual exports for bundled content.");

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid, string message)
    {
        if (!valid) throw new InvalidDataException(message);
    }

    private static T Read<T>(WorldEdit edit, T original)
    {
        var current = JsonSerializer.SerializeToElement(original, JsonSerializerOptions.Web);
        Require(JsonElement.DeepEquals(current, edit.Before), "The original value changed. Refresh your snapshot.");
        return edit.After.Deserialize<T>(JsonSerializerOptions.Web) ?? throw new InvalidDataException("A value is required.");
    }

    private static string Text(WorldEdit edit, string old, int max=100, bool blank=false)
    {
        var value = Read(edit, old);
        Require(value.Length <= max && (blank || !string.IsNullOrWhiteSpace(value))
            && !value.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n')),
            $"Enter valid text up to {max} characters.");
        return value;
    }

    private static T Number<T>(WorldEdit edit, T old, decimal min, decimal max) where T:struct,IConvertible
    {
        var value = Read(edit, old);
        Require(Convert.ToDecimal(value) >= min && Convert.ToDecimal(value) <= max, $"Choose a value from {min} to {max}.");
        return value;
    }

    private void CheckItem(string item) =>
        Require(All<ItemDefinitionEntity>().Any(i => i.Id == item && i.IsEnabled), $"Missing or disabled item {item}.");

    internal void Apply(WorldEdit[] edits)
    {
        Require(edits is { Length: >0 and <=1000 }, "Choose between 1 and 1,000 fields.");
        foreach (var change in edits)
            Require(change != null && EquipmentProfiles.Unique(change.Before) && EquipmentProfiles.Unique(change.After),
                "Duplicate keys are not supported.");
        var changes = edits;
        edits = Structures(edits);
        var seen = new HashSet<(string,string,string)>();
        foreach (var edit in edits)
        {
            Require(edit != null && !string.IsNullOrWhiteSpace(edit.Id) && edit.Id.Length <= 180 &&
                !string.IsNullOrWhiteSpace(edit.Field) && !string.IsNullOrEmpty(edit.Kind), "Invalid target.");
            Require(WorldFields.Supported(edit.Kind, edit.Id, edit.Field, expanded:true) && seen.Add((edit.Kind,edit.Id,edit.Field))
                && !JsonElement.DeepEquals(edit.Before, edit.After), $"Unsupported, repeated or unchanged field: {edit.Target}.");
            try { ApplyField(edit); }
            catch (InvalidDataException error) { throw new InvalidDataException(edit.Target + " — " + error.Message); }
        }
        foreach (var group in edits.Where(e=>e.Kind=="story_dialogue").GroupBy(e=>e.Id))
            Dialogue(group.Key,group.ToArray());
        foreach (var id in edits.Where(e=>e.Kind=="enemy").Select(e=>e.Id).Distinct())
        {
            var enemy = Get<CreatureDefinitionEntity>(r=>r.Id==id);
            Require(enemy.MinimumEncounterLevel <= enemy.MaximumEncounterLevel, $"Reversed encounter range for {id}.");
        }
        foreach (var id in edits.Where(e=>e.Kind=="recipe").Select(e=>e.Id).Distinct())
        {
            var recipe=Get<RecipeDefinitionEntity>(r=>r.Id==id);
            recipe.RowVersion++;
            recipe.UpdatedAt=DateTimeOffset.UtcNow;
            var ingredients=All<RecipeIngredientLineEntity>().Where(r=>r.RecipeDefinitionId==id).Select(r=>r.ItemDefinitionId);
            var outputs=All<RecipeOutputLineEntity>().Where(r=>r.RecipeDefinitionId==id).Select(r=>r.ItemDefinitionId);
            Require(!ingredients.Intersect(outputs).Any(), $"Recipe {id} cannot consume its own output.");
        }
        // Validate the final pair, independent of field order, including rollback.
        foreach(var id in edits.Where(e=>e.Kind=="item" && e.Field is "equipmentSlot" or EquipmentArt.Path).Select(e=>e.Id).Distinct())
        {
            var item=Get<ItemDefinitionEntity>(r=>r.Id==id);
            using var styles=JsonDocument.Parse(item.AvatarOverrides);
            ValidateWornArt(item,styles.RootElement);
        }
        ValidateCatalogue(edits);
        CheckStructures(changes);
        next.Prepare();
    }

    private void ApplyField(WorldEdit e)
    {
        string id=e.Id, field=e.Field;
        var parts=field.Split('/');
        var now=DateTimeOffset.UtcNow;
        switch (e.Kind)
        {
            case "npc":
                var npc=Get<NpcDefinitionEntity>(r=>r.Id==id);
                switch (parts[0])
                {
                    case "name": npc.DisplayName=Text(e,npc.DisplayName,80); break;
                    case "role": npc.Role=Text(e,npc.Role,80); break;
                    case "description": npc.Description=Text(e,npc.Description,2000,true); break;
                    case "greeting": npc.GreetingText=Text(e,npc.GreetingText,2000,true); break;
                    case "enabled": npc.IsEnabled=Read(e,npc.IsEnabled); break;
                    case "server": NpcSetting(e,npc); break;
                    case "appearance": Appearance(e,npc,parts[1]); break;
                    case "shop":
                        var offer=Get<NpcMerchantOfferEntity>(r=>r.NpcDefinitionId==id && r.OfferKey==parts[1] &&
                            ShopRules.Supported(id,r.CurrencyType) && r.ItemDefinitionId != null);
                        switch (parts[2])
                        {
                            case "itemId": offer.ItemDefinitionId=Text(e,offer.ItemDefinitionId!,180); break;
                            case "currencyType":
                                var currency=Text(e,offer.CurrencyType,24);
                                Require(ShopRules.Supported(id,currency),"Choose a supported currency for this merchant.");
                                offer.CurrencyType=currency;
                                break;
                            case "price": offer.UnitPrice=Number(e,offer.UnitPrice,1,100000000); break;
                            case "quantity": offer.GrantedQuantity=Number(e,offer.GrantedQuantity,1,9999); break;
                            case "maximumPurchase": offer.MaximumPurchaseQuantity=Number(e,offer.MaximumPurchaseQuantity,1,9999); break;
                            case "enabled": offer.IsEnabled=Read(e,offer.IsEnabled); break;
                            case "sortOrder": offer.SortOrder=Number(e,offer.SortOrder,0,1000000); break;
                            default: throw Unsupported();
                        }
                        if(offer.IsEnabled || parts[2]=="itemId")CheckItem(offer.ItemDefinitionId!);
                            Require(!offer.IsEnabled || !ShopRules.ReservedPet(offer.ItemDefinitionId!),"Holiday pets are exclusive to Pipkin.");
                        offer.UpdatedAt=now;
                        offer.RowVersion++;
                        break;
                    default: throw Unsupported();
                }
                npc.UpdatedAt=now;
                break;
            case "item":
                var item=Get<ItemDefinitionEntity>(r=>r.Id==id);
                switch (parts[0])
                {
                    case "name": item.Name=Text(e,item.Name,120); break;
                    case "description": item.Description=Text(e,item.Description,2000,true); break;
                    case "iconKey":
                        item.IconKey=Text(e,item.IconKey,180);
                        Require(System.Text.RegularExpressions.Regex.IsMatch(item.IconKey, @"^[a-zA-Z0-9_.-]+$"),"Invalid icon key.");
                        break;
                    case "server" when e.Field == "server/weaponCoating":
                        SetCoating(item,e.Before,e.After);
                        break;
                    case "category": case "equipmentSlot": case "server": ItemSetting(e,item); break;
                    case "requiredLevel": item.MinimumClassLevel=Number(e,item.MinimumClassLevel,1,50); break;
                    case "maximumStack":
                        item.StackLimit=Number(e,item.StackLimit,1,9999);
                        Require(!item.IsUnique || item.StackLimit==1,"A unique item cannot stack.");
                        break;
                    case "stats":
                        var stats=JsonNode.Parse(item.BaseStats)!.AsObject();
                        var key=parts[1];
                        Require(stats[key] is JsonValue, "Only existing integer stat keys can change.");
                        stats[key]=Number(e,stats[key]!.GetValue<int>(),-10000,10000);
                        item.BaseStats=stats.ToJsonString();
                        break;
                    default: throw Unsupported();
                }
                item.UpdatedAt=now;
                break;
            case "enemy": Enemy(e); break;
            case "recipe": Recipe(e,parts); break;
            case "class":
                var hero=Get<ClassDefinitionEntity>(r=>r.Id==id);
                if(field=="name")hero.Name=Text(e,hero.Name);
                else hero.Description=Text(e,hero.Description,2000,true);
                break;
            case "class_ability":
                var ability=Get<AbilityDefinitionEntity>(r=>r.Id==id && r.ClassId!="enemy");
                switch(field)
                {
                    case "name": ability.DisplayName=Text(e,ability.DisplayName); break;
                    case "description": ability.Description=Text(e,ability.Description,3000,true); break;
                    case "iconKey": ability.IconKey=Text(e,ability.IconKey,180); break;
                    case "resourceCost": ability.ResourceCost=Number(e,ability.ResourceCost,0,100000); break;
                    case "unlockLevel": ability.UnlockLevel=Number(e,ability.UnlockLevel,1,50); break;
                    case "cooldownMilliseconds": ability.CooldownMilliseconds=Number(e,ability.CooldownMilliseconds,0,3600000); break;
                    case "commitmentMilliseconds": ability.CommitmentMilliseconds=Number(e,ability.CommitmentMilliseconds,0,60000); break;
                    case "recoveryMilliseconds": ability.RecoveryMilliseconds=Number(e,ability.RecoveryMilliseconds,0,60000); break;
                    case "canBeInterrupted": ability.CanBeInterrupted=Read(e,ability.CanBeInterrupted); break;
                    case "canBeDodged": ability.CanBeDodged=Read(e,ability.CanBeDodged); break;
                    case "canCritical": ability.CanCritical=Read(e,ability.CanCritical); break;
                    default: throw Unsupported();
                }
                ability.UpdatedAt=now;
                break;
            case "talent_tree":
                var tree=Get<TalentTreeDefinitionEntity>(r=>r.Id==id);
                switch (field)
                {
                    case "name": tree.DisplayName=Text(e,tree.DisplayName); break;
                    case "description": tree.Description=Text(e,tree.Description,2000,true); break;
                    case "iconKey": tree.IconKey=Text(e,tree.IconKey,180); break;
                    case "displayOrder": tree.DisplayOrder=Number(e,tree.DisplayOrder,0,100000); break;
                    default: throw Unsupported();
                }
                tree.UpdatedAt=now;
                break;
            case "talent_node":
                var node=Get<TalentNodeDefinitionEntity>(r=>r.Id==id);
                switch (field)
                {
                    case "name": node.DisplayName=Text(e,node.DisplayName); break;
                    case "description": node.Description=Text(e,node.Description,2000,true); break;
                    case "iconKey": node.IconKey=Text(e,node.IconKey,180); break;
                    case "displayOrder": node.DisplayOrder=Number(e,node.DisplayOrder,0,100000); break;
                    default: throw Unsupported();
                }
                node.UpdatedAt=now;
                break;
            case "story_dialogue": break; // Publish one new version for the entire graph below.
            case "quest": Quest(e); break;
            case "server_setting": Tune(e); break;
            case "achievement": Awards(e); break;
            default: throw Unsupported();
        }
    }

    private static InvalidDataException Unsupported() => new("Use Individual exports for this change.");
}

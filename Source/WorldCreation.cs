using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IRLMMO.Publishing;

namespace IRLMMO.GameEditor;

internal static partial class WorldReview
{
    internal static bool CanCreate(ContentSnapshot snapshot) => Expanded(snapshot) &&
        snapshot.AdditionalFields?.TryGetValue("worldCreation",out var value)==true && value.ValueKind==JsonValueKind.True;

    internal static bool Listed(ContentSnapshot snapshot,string key,string id) =>
        snapshot.AdditionalFields?.TryGetValue(key,out var list)==true && list.ValueKind==JsonValueKind.Array &&
        list.EnumerateArray().Any(x=>x.GetString()==id);

    private static JsonElement QuestBody(JsonElement source)
    {
        var body=JsonNode.Parse(QuestDefaults(source).GetRawText())!.AsObject();
        // For projected quests the related fields are labels derived from the conditions.
        // Removing a condition must not re-create it on the server.
        if(body.Remove("server"))
        {
            body["relatedClass"]="";
            body["relatedProfession"]="";
        }
        body["type"]??="quest";
        body["relatedClass"]??="";
        body["relatedProfession"]??="";
        return JsonSerializer.SerializeToElement(body);
    }

    internal static string? UnsupportedPart(string kind,JsonElement row)
    {
        bool Filled(string field)=>row.TryGetProperty(field,out var v) && !string.IsNullOrWhiteSpace(v.ToString());
        if(kind=="enemy")
        {
            if(Filled("encounterKey") || Filled("creatureDefinitionId") && row.GetProperty("creatureDefinitionId").ToString()!=row.GetProperty("id").ToString())
                return "a dedicated encounter or a different creature definition";
            var stats=row.GetProperty("stats");
            foreach(var key in new[]{"attackPower","spellPower","armor","magicResistance","attackPowerMultiplier","armorMultiplier",
                "healthPerAdditionalPlayerPercent","damagePerAdditionalPlayerPercent"})
                if(stats.TryGetProperty(key,out var number) && number.ValueKind==JsonValueKind.Number)return key;
            if(stats.TryGetProperty("scaling",out var scaling) && scaling.ValueKind==JsonValueKind.Object &&
                !JsonElement.DeepEquals(scaling,JsonSerializer.SerializeToElement(new EnemyScaling {ArchetypeId="brawler"},Json)))
                return "custom scaling. Use the profile archetype and base health for direct publication";
            if(HasRows(stats,"modifiers"))return "custom stat modifiers";
        }
        if(kind=="item" && Filled("sourceNotes"))return "source notes";
        if(kind=="npc" && (Filled("type") || Filled("mentorKind") || Filled("entryDialogueId")))return "custom NPC type, mentor or dialogue";
        if(kind=="quest")
        {
            if(HasRows(row,"flow"))return "custom quest graph connections";
            if(row.TryGetProperty("gold",out var gold) && gold.GetInt64()!=0)return "direct gold rewards";
            foreach(var (field,options) in new (string,string[])[]{
                ("objectives",["collectItem","inventory_items","defeatEnemy","combat_victory","resource_definition","crafting_recipe"]),
                ("conditions",["hasItem","class","classLevel","professionLevel","anyClassLevel","completedQuest"]),
                ("rewards",["item"])})
                foreach(var rule in row.GetProperty(field).EnumerateArray())
                    if(!options.Contains(rule.GetProperty("kind").GetString()))return field+" · "+rule.GetProperty("kind");
        }
        return new[]{"placements","dialogue","actions","effects","abilities","phases","mechanics"}.FirstOrDefault(k=>HasRows(row,k));
    }

    internal static WorldGroup? ReviewWorld(RecordChange record,ContentSnapshot baseline,ContentSnapshot working)
    {
        if(record.After is {} candidate && EffectIssue(record.Category,record.Before,candidate,baseline) is {} problem)
            return new(record.Category+" / "+record.Id,[],problem);
        if(record.Category=="item" && record.After is {} proposed && VisualIssue(record.Before,proposed,baseline) is {} visual)
            return new("item / "+record.Id,[],visual);
        if(!CanCreate(baseline))return ReviewRecord(record,expanded:Expanded(baseline));
        var kind=record.Category;
        var id=record.Id;
        var caption=kind+" / "+id;
        if(record.After is {} row && (kind is "npc" or "item" or "enemy" or "quest") &&
            (record.Before==null || kind=="quest" && Listed(baseline,"authoredQuestIds",id)))
        {
            if(Listed(baseline,"withdrawnQuestIds",id) && kind=="quest")return new(caption,[],"This quest has been withdrawn.");
            if((kind is "item" or "npc") && !row.TryGetProperty("server",out _))
                return new(caption,[],"This draft predates R4. Create a new record after refreshing the R4 snapshot to set its server options.");
            if(UnsupportedPart(kind,row) is {} blocked)return new(caption,[],"Use Individual exports for "+blocked+".");
            bool create=record.Before==null;
            var before=create?JsonSerializer.SerializeToElement<object?>(null):QuestBody(record.Before!.Value);
            var after=kind=="quest"?QuestBody(row):row;
            if(JsonElement.DeepEquals(before,after))return null;
            string label=(create?"Create ":"Update ")+kind+" · "+row.GetProperty("name")+" ("+id+")";
            return new(label,[new(kind,id,create?"create":"definition",before,after)]);
        }
        // The server projects NPC quest links from the quest's two endpoints.
        if(kind=="npc" && record.Before is {} old && record.After is {} changed)
        {
            var prev=old.GetProperty("quests").EnumerateArray().Select(x=>x.GetProperty("targetId").GetString()).ToHashSet();
            var revised=changed.GetProperty("quests").EnumerateArray().Select(x=>x.GetProperty("targetId").GetString()).ToArray();
            if(prev.IsSubsetOf(revised) && revised.Except(prev).All(key=>working.Quests.Any(q=>q.Id==key && (q.OfferNpcId==id || q.TurnInNpcId==id))))
            {
                var node=JsonNode.Parse(changed.GetRawText())!.AsObject();
                node["quests"]=JsonNode.Parse(old.GetProperty("quests").GetRawText());
                record=record with { After=JsonSerializer.SerializeToElement(node) };
            }
        }
        return ReviewRecord(record,expanded:true,structures:true);
    }

    internal static HashSet<string> CheckPackInputs(IEnumerable<WorldEdit> edits,string? android,IconCatalogue? icons,string? frozen=null)
    {
        var packs=new HashSet<string>();
        var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Include(string pack,string path)
        {
            packs.Add(pack+".irlpak");
            if(!files.Add(path))return;
            if(!File.Exists(path) || new FileInfo(path).Length==0)
                throw new InvalidDataException("Missing artwork · "+Path.GetFileName(path));
            if(frozen==null)return;
            string copy=Path.Combine(frozen,Path.GetRelativePath(android!,path));
            if(File.Exists(copy)){
                using var original=File.OpenRead(path);
                using var reviewed=File.OpenRead(copy);
                if(original.Length==reviewed.Length && System.Security.Cryptography.SHA256.HashData(original).SequenceEqual(
                        System.Security.Cryptography.SHA256.HashData(reviewed)))return;
            }
            throw new InvalidDataException("Artwork changed since the pack preview · "+Path.GetFileName(path)+". Prepare a new preview first.");
        }
        foreach(var change in edits.Where(x=>x.Kind switch{
            "item"=>x.Field is "create" or "iconKey" or EquipmentArt.Path,
            "enemy"=>x.Field is "create" or "visualAssetKey",
            "npc"=>x.Field is "create" or "appearance" || x.Field.StartsWith("appearance/",StringComparison.Ordinal),
            _=>false
        }))
        {
            if(string.IsNullOrEmpty(android))throw new InvalidDataException("Connect the Android project so the shared pack artwork can be checked.");
            var root=Path.Combine(android,"app","src","main");
            var assets=Path.Combine(root,"assets");
            var worn=change.Kind=="item" && change.Field==EquipmentArt.Path?change.After:ItemVisual(change.After);
            if(change.Kind=="npc" || change.Kind=="item" && worn.ValueKind==JsonValueKind.Object && worn.EnumerateObject().Any())
            {
                    var avatar=Path.Combine(assets,"avatar","layerlab");
                    var atlas=Path.Combine(avatar,"fantasy_character.atlas");
                    if(!File.Exists(atlas) || !File.Exists(Path.Combine(avatar,"fantasy_character.json")) ||
                        File.ReadLines(atlas).Where(l=>l.EndsWith(".webp")).Any(l=>!File.Exists(Path.Combine(avatar,l))))
                        throw new InvalidDataException("Missing avatar.irlpak layers. Check the character atlas in the Android project.");
                    Include("avatar",atlas);
                    var skeleton=Path.Combine(avatar,"fantasy_character.json");
                    Include("avatar",skeleton);
                    var pages=File.ReadLines(atlas).Select(l=>l.Trim()).Where(l=>l.EndsWith(".webp") || l.EndsWith(".png")).ToArray();
                    if(pages.Length==0 || pages.Any(l=>Path.GetFileName(l)!=l))throw new InvalidDataException("Invalid LayerLab atlas.");
                    foreach(var page in pages)Include("avatar",Path.Combine(avatar,page));
                    var styles=AvatarLayer.Catalogue(AvatarLayer.Load(android)).ToArray();
                    void Style(string prop,JsonElement value)
                    {
                        if(!prop.EndsWith("Style") || value.ValueKind==JsonValueKind.Null)return;
                        if(!value.TryGetInt32(out int n) || n< -1 || n>=0 && !styles.Any(l=>l.Key==prop && l.Style==n && l.Category!="hair_hat"))
                            throw new InvalidDataException(change.Id+" · Missing LayerLab style "+prop+" = "+value);
                    }
                    var look=change.Kind=="item"?worn:change.Field=="create"?change.After.GetProperty("appearance"):change.After;
                    if(look.ValueKind==JsonValueKind.Object)foreach(var pair in look.EnumerateObject())Style(pair.Name,pair.Value);
                    else Style(change.Field.Split('/').Last(),look);
            }
            switch(change.Kind)
            {
                case "item" when change.Field!=EquipmentArt.Path:
                    var icon=(change.Field=="create"?change.After.GetProperty("iconKey"):change.After).GetString()??"";
                    var drawable=icons?.Find(icon)?.Key;
                    if(drawable==null || !Regex.IsMatch(drawable,@"^(icon_[a-z0-9_]+|pack_[a-z0-9_]+|ability_mage_stillglass_ward|home_furniture_(wardrobe|weapons_rack|jewelry_stand)_v1)$") ||
                       !new[]{"res","res-catalogue"}.Any(dir=>new[]{".png",".webp"}.Any(ext=>File.Exists(Path.Combine(root,dir,"drawable-nodpi",drawable+ext)))))
                        throw new InvalidDataException(change.Id+" · Choose an icon from inventory.irlpak. Missing pack input for "+icon);
                    foreach(var dir in new[]{"res","res-catalogue"})
                    foreach(var ext in new[]{".png",".webp"}){
                        var file=Path.Combine(root,dir,"drawable-nodpi",drawable+ext);
                        if(File.Exists(file))Include("inventory",file);
                    }
                    break;
                case "enemy":
                    var key=(change.Field=="create"?change.After.GetProperty("visualAssetKey"):change.After).GetString();
                    Include("enemies",Path.Combine(assets,"creatures","creature_visual_catalog.json"));
                    using(var catalog=JsonDocument.Parse(IRLMMO.Visuals.MaterialSwap.Expanded(File.ReadAllText(Path.Combine(assets,"creatures","creature_visual_catalog.json")))))
                    {
                        var entry=catalog.RootElement.GetProperty("entries").EnumerateArray()
                            .FirstOrDefault(r=>r.GetProperty("visualAssetKey").GetString()==key && r.GetProperty("actorKind").GetString()=="wild_creature");
                        var folder=Path.GetFullPath(Path.Combine(assets,"creatures","enemies"))+Path.DirectorySeparatorChar;
                        if(entry.ValueKind!=JsonValueKind.Object || !entry.TryGetProperty("animations",out var animations) ||
                           !animations.TryGetProperty("idle",out _) || !animations.EnumerateObject().All(frame=>{
                               var file=Path.GetFullPath(Path.Combine(assets,entry.GetProperty("assetRoot").GetString()!,frame.Value.GetProperty("asset").GetString()!));
                               if(!file.StartsWith(folder,StringComparison.OrdinalIgnoreCase) || !file.EndsWith(".webp"))return false;
                               Include("enemies",file);return true;
                           }))throw new InvalidDataException(change.Id+" · Choose a creature whose animation sheets are included in enemies.irlpak. Check "+key);
                    }
                    break;
            }
        }
        return packs;
    }
}

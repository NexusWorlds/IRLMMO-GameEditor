using IRLMMO.Publishing;
using System.IO;
using System.Text.Json;

namespace IRLMMO.GameEditor;

internal static partial class WorldReview
{
    internal static void CheckLinkedCreates(IEnumerable<WorldEdit> changes,IEnumerable<WorldEdit> available)
    {
        var pending=available.Where(x=>x.Field=="create").Select(x=>(x.Kind,x.Id)).ToHashSet();
        pending.ExceptWith(changes.Where(x=>x.Field=="create").Select(x=>(x.Kind,x.Id)));
        if(pending.Count==0)return;
        var missing=new SortedSet<string>();
        void Visit(JsonElement value,string key,string rule="")
        {
            switch(value.ValueKind)
            {
                case JsonValueKind.Array:
                    foreach(var entry in value.EnumerateArray())Visit(entry,key,rule);
                    return;
                case JsonValueKind.Object:
                    if(value.TryGetProperty("kind",out var kind))rule=kind.ToString();
                    foreach(var entry in value.EnumerateObject())Visit(entry.Value,entry.Name,rule);
                    return;
                case JsonValueKind.String:
                    string? type=key switch{
                        "offerNpcId" or "turnInNpcId" or "npcId"=>"npc",
                        "itemId" or "itemDefinitionId" or "requiredItemId"=>"item",
                        "requiredQuestId" or "questId"=>"quest",
                        "enemyId" or "enemyDefinitionId"=>"enemy",
                        "target"=>rule switch{
                            "defeatEnemy" or "killEnemy"=>"enemy",
                            "item" or "hasItem" or "collectItem" or "inventory_possession" or "inventory_turn_in" or "quest_item_use"=>"item",
                            "completedQuest"=>"quest",
                            "talkToNpc"=>"npc",
                            _=>null
                        },
                        _=>null
                    };
                    if(type!=null && pending.Contains((type,value.ToString())))missing.Add(type+" / "+value);
                    return;
            }
        }
        foreach(var change in changes)Visit(change.After,change.Field.Split('/').Last());
        if(missing.Count!=0)throw new InvalidDataException("Select these linked records in the same release or publish them first.\n"+string.Join("\n",missing));
    }

    internal static string ArtStatus(HashSet<string> packs,ReleasePreview? preview,ReleaseProjects? p)
    {
        if(packs.Count==0)return "";
        var names=string.Join(", ",packs.Order());
        if(preview==null || p==null || preview.Android!=p.Android || preview.Windows!=p.Windows)
            return "\nArtwork found in project files · "+names+". Pack contents unverified. For new art, cancel and prepare a client preview first.";
        var rows=preview.Files.Where(x=>packs.Contains(x.Name)).ToList();
        if(rows.Count!=packs.Count*2 || packs.Any(name=>new[]{"Android","Windows"}.Any(platform=>!rows.Any(r=>r.Name==name && r.Platform==platform))))
            throw new InvalidDataException("A required client pack is missing. Prepare a fresh preview.");
        var unresolved=rows.Where(r=>r.Baseline==null || r.Changed).Select(r=>r.Platform+" "+r.Name);
        return "\nShared preview sources checked · "+names+". "+(unresolved.Any()?
            "Confirm distribution before relying on new art · "+string.Join(", ",unresolved):
            "Both bundled pack lists match. Check that players have the target builds.");
    }
}

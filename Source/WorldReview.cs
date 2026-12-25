using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using IRLMMO.Authoring;
using IRLMMO.Publishing;

namespace IRLMMO.GameEditor;

internal sealed record WorldGroup(string Caption, WorldEdit[] Edits, string? Reason=null);
internal static partial class WorldReview
{
    internal static readonly JsonSerializerOptions Json=JsonSerializerOptions.Web;

    internal static List<WorldGroup> Build(ContentSnapshot baseline,ContentSnapshot working,
        IEnumerable<DungeonDefinition> maps,List<Award> awards)
    {
        var groups=new List<WorldGroup>();
        var (world,local)=ContentFiles.WorldChanges(baseline,working,maps);
        if(local>0)groups.Add(new($"{local} dungeon-only records",[],"Use Map Editor → Send to Test."));
        foreach(var record in world)
            if(ReviewWorld(record,baseline,working) is {} group)groups.Add(group);

        if(baseline.AdditionalFields?.TryGetValue("worldAwards",out var previous)==true && previous.ValueKind==JsonValueKind.Array)
        {
            var desired=JsonSerializer.SerializeToElement(awards,Json);
            if(!JsonElement.DeepEquals(previous,desired))
            {
                var old=MainWindow.SnapshotAwards(baseline);
                var changed=old.Select(x=>x.Key).Union(awards.Select(x=>x.Key)).Count(id=>
                    JsonSerializer.Serialize(old.Find(x=>x.Key==id),Json)!=JsonSerializer.Serialize(awards.Find(x=>x.Key==id),Json));
                if(changed>0)groups.Add(new(previous.GetArrayLength()==0
                    ? $"Achievements / {changed} changed · publish all {awards.Count} for the first time"
                    : $"Achievements / {changed} different definitions",
                    [new("achievement","catalogue","definitions",previous,desired)]));
            }
        }
        return groups;
    }

    internal static bool Expanded(ContentSnapshot data) =>
        data.Source=="IRLMMO GameServer" && data.AdditionalFields?.TryGetValue("worldFieldVersion",out var fieldVersion)==true &&
        fieldVersion.ValueKind==JsonValueKind.Number && fieldVersion.TryGetInt32(out var version) && version>=WorldFields.CatalogueVersion;

    private static JsonElement QuestDefaults(JsonElement row)
    {
        // The draft omits false, zero and null. The endpoint checks explicit before values.
        var node=JsonNode.Parse(row.GetRawText())!.AsObject();
        node["minimumActiveClassLevel"] ??= 0;
        node["mailOverflowRewards"] ??= false;
        node["rotationGroup"] ??= "";
        return JsonSerializer.SerializeToElement(node);
    }

    internal static string RulePath(string collection, string kind, string target) =>
        $"{collection}/{kind}/{(target.Length==0 ? "_" : target)}";

    private static bool HasRows(JsonElement row, string key) =>
        row.TryGetProperty(key,out var list) && list.ValueKind==JsonValueKind.Array && list.GetArrayLength()>0;

    // With a field set, also inspect unchanged values to show their destinations before editing.
    internal static WorldGroup? ReviewRecord(RecordChange record, HashSet<string>? fields = null, bool expanded = false,bool structures = false)
    {
        var caption=record.Category+" / "+record.Id;
        if(record.Before is not {} before || record.After is not {} after)
        {
            return new(caption,[],record.Before==null && record.Category is "npc" or "item" or "quest" or "enemy"
                ? "Install World Creation R4 and refresh the server snapshot to create records."
                : "Use Individual exports for this type of addition or permanent deletion.");
        }
        if(record.Category=="enemy" && before.TryGetProperty("encounterKey",out var key) && !string.IsNullOrEmpty(key.GetString()))
        {
            return new(caption,[],"This boss has a dedicated raid profile. Use Individual exports.");
        }
        if(expanded && record.Category=="quest")
        {
            before=QuestDefaults(before);
            after=QuestDefaults(after);
        }
        bool hasSource=before.TryGetProperty("server",out var source) && source.ValueKind==JsonValueKind.Object;
        bool Eligible(string kind, string id, string path)
        {
            if(!WorldFields.Supported(kind,id,path,expanded))return false;
            if(kind=="item" && path=="equipmentSlot")
                return before.TryGetProperty(path,out var slot) && !string.IsNullOrEmpty(slot.GetString()) &&
                    (!hasSource || (source.TryGetProperty("itemType",out var type) && type.GetString() is "accessory" or "armor"));
            if(kind=="item" && path=="server/vendorPurchaseValue")
                return hasSource && source.TryGetProperty("vendorPurchaseValue",out var price) && price.ValueKind==JsonValueKind.Number;
            if(kind=="quest")
            {
                if(path=="objectives/0/amount" && hasSource && (HasRows(source,"requiredItems") || HasRows(source,"progressSteps")))return false;
                if(path is "offerNpcId" or "turnInNpcId")
                    return before.TryGetProperty(path,out var npc) && !string.IsNullOrEmpty(npc.GetString());
                if(path.Split('/') is ["rewards","item",var item,"amount"])
                    return hasSource && HasRows(source,"itemRewards") && source.GetProperty("itemRewards").EnumerateArray()
                        .Count(x=>x.GetProperty("itemDefinitionId").GetString()==item)==1;
            }
            return true;
        }
        var edits=new List<WorldEdit>();
        var skipped=new HashSet<string>();
        void Walk(JsonElement a,JsonElement b,string path)
        {
            if(fields is null && JsonElement.DeepEquals(a,b))return;
            var kind=record.Category;
            var id=record.Id;
            if(kind=="npc" && path.StartsWith("dialogue/",StringComparison.Ordinal) &&
               before.TryGetProperty("server",out var server) && server.TryGetProperty("dialogueKeys",out var keys) &&
               keys.ValueKind==JsonValueKind.Array && keys.GetArrayLength()==1 && keys[0].ValueKind==JsonValueKind.String)
            {
                kind="story_dialogue";
                id=keys[0].GetString()!;
            }
            if(Eligible(kind,id,path))
            {
                fields?.Add(path);
                if(fields is null || !JsonElement.DeepEquals(a,b))edits.Add(new(kind,id,path,a,b));
                return;
            }
            if(a.ValueKind==JsonValueKind.Object && b.ValueKind==JsonValueKind.Object &&
                (path=="" || (expanded && path=="server" && kind is "npc" or "item") || path is "appearance" or "stats" or "movement" || path.Contains('/')))
            {
                foreach(var name in a.EnumerateObject().Concat(b.EnumerateObject()).Select(p=>p.Name).Distinct())
                {
                    string child=path==""?name:path+"/"+name;
                    if(name=="currencyType" && kind=="npc" && path.StartsWith("shop/")){
                        var gold=JsonSerializer.SerializeToElement("gold");
                        Walk(a.TryGetProperty(name,out var fromCurrency)?fromCurrency:gold,b.TryGetProperty(name,out var toCurrency)?toCurrency:gold,child);
                    }
                    else if(child is "appearance/actorEffect" or "server/weaponCoating" && Eligible(kind,id,child))
                    {
                        var empty=JsonSerializer.SerializeToElement<object?>(null);
                        Walk(a.TryGetProperty(name,out var prev)?prev:empty,b.TryGetProperty(name,out var next)?next:empty,child);
                    }
                    else if(!a.TryGetProperty(name,out var old) || !b.TryGetProperty(name,out var revised))
                        skipped.Add(child);
                    else if(name.Contains('/'))
                    {
                        if(!JsonElement.DeepEquals(old,revised))skipped.Add(child);
                    }
                    else Walk(old,revised,child);
                }
                return;
            }
            if(expanded && kind=="quest" && path is "conditions" or "rewards" &&
                a.ValueKind==JsonValueKind.Array && b.ValueKind==JsonValueKind.Array)
            {
                string Identity(JsonElement row) => RulePath(path,row.GetProperty("kind").GetString()!,row.GetProperty("target").GetString()!);
                var ruleKeys=a.EnumerateArray().Select(Identity).ToArray();
                if(ruleKeys.Any(k=>k.Split('/').Length!=3) || !ruleKeys.SequenceEqual(b.EnumerateArray().Select(Identity)))
                {
                    if(!JsonElement.DeepEquals(a,b))skipped.Add(path+" (changed requirements or rewards)");
                    return;
                }
                for(int i=0;i<ruleKeys.Length;i++)
                    if(ruleKeys.Count(k=>k==ruleKeys[i])==1)Walk(a[i],b[i],ruleKeys[i]);
                    else if(!JsonElement.DeepEquals(a[i],b[i]))skipped.Add(ruleKeys[i]);
                return;
            }
            if(a.ValueKind==JsonValueKind.Array && b.ValueKind==JsonValueKind.Array &&
                (path is "shop" or "ingredients" or "outputs" or "stats" or "dialogue" or "objectives" ||
                 path.EndsWith("/choices",StringComparison.Ordinal)))
            {
                if(path=="objectives")
                {
                    if(a.GetArrayLength()==1 && b.GetArrayLength()==1)Walk(a[0],b[0],path+"/0");
                    else if(fields is null || !JsonElement.DeepEquals(a,b))skipped.Add(path);
                    return;
                }
                var selector=path=="stats"?"kind":"id";
                string Key(JsonElement row)=>row.TryGetProperty(selector,out var value)?value.ToString():"";
                var first=a.EnumerateArray().Select(Key).ToArray();
                var second=b.EnumerateArray().Select(Key).ToArray();
                if(structures && !first.SequenceEqual(second) && second.All(k=>k!="" && !k.Contains('/')) &&
                    second.Distinct().Count()==second.Length)
                {
                    if(kind=="npc" && path=="shop" && first.SequenceEqual(second.Where(k=>first.Contains(k))))
                    {
                        for(int i=0;i<second.Length;i++)
                        {
                            int index=Array.IndexOf(first,second[i]);
                            if(index<0)edits.Add(new(kind,id,"addOffer/"+second[i],JsonSerializer.SerializeToElement<object?>(null),b[i]));
                            else Walk(a[index],b[i],path+"/"+second[i]);
                        }
                        return;
                    }
                    if(kind=="item" && path=="stats")
                    {
                        edits.Add(new(kind,id,"statSet",a,b));
                        return;
                    }
                }
                if(first.Any(k=>k.Contains('/')||k=="") || first.Distinct().Count()!=first.Length ||
                   !first.SequenceEqual(second))
                {
                    if(fields is null || !JsonElement.DeepEquals(a,b))skipped.Add(path+" (new, removed or reordered lines)");
                    return;
                }
                for(int i=0;i<first.Length;i++)Walk(a[i],b[i],path+"/"+first[i]);
                return;
            }
            if(fields is null || !JsonElement.DeepEquals(a,b))skipped.Add(path);
        }
        Walk(before,after,"");
        if(skipped.Count>0)return new(caption,[],"Keep this record together. Use Individual exports for "+string.Join(", ",skipped)+".");
        return edits.Count>0 ? new(caption,edits.ToArray()) : null;
    }

    internal static WorldEdit[] Combine(IEnumerable<WorldGroup> groups)
    {
        var result=new List<WorldEdit>();
        foreach(var group in groups.SelectMany(g=>g.Edits).GroupBy(c=>(c.Kind,c.Id,c.Field)))
        {
            var first=group.First();
            if(group.Any(c=>!JsonElement.DeepEquals(c.Before,first.Before)||!JsonElement.DeepEquals(c.After,first.After)))
                throw new InvalidDataException("Two editors disagree about "+first.Target+". Match the edits before publishing.");
            result.Add(first);
        }
        return result.ToArray();
    }

    internal static string Describe(WorldEdit edit)
    {
        if(edit.Field is "create" or "definition" || edit.Field.StartsWith("addOffer/"))
        {
            var options=new JsonSerializerOptions{WriteIndented=true};
            string previous=edit.Field=="definition" ? "Previous quest\n"+JsonSerializer.Serialize(edit.Before,options)+"\n" : "";
            return edit.Target+"\n"+previous+JsonSerializer.Serialize(edit.After,options);
        }
        if(edit.Kind!="achievement")
            return $"{edit.Target}\n    Before    {edit.Before}\n    After       {edit.After}";
        var before=edit.Before.EnumerateArray().ToDictionary(a=>a.GetProperty("key").GetString()!);
        var after=edit.After.EnumerateArray().ToDictionary(a=>a.GetProperty("key").GetString()!);
        return string.Join("\n",before.Keys.Union(after.Keys)
            .Where(k=>!before.ContainsKey(k)||!after.ContainsKey(k)||!JsonElement.DeepEquals(before[k],after[k]))
            .Select(k=>$"{k}\n    Before    {before.GetValueOrDefault(k)}\n    After       {after.GetValueOrDefault(k)}"));
    }

    internal static async Task<byte[]> Send(Uri portal,string code,WorldRequest input,HttpMessageHandler? handler=null)
    {
        if(!ServerSnapshotClient.IsConnectionKey(code))throw new InvalidDataException("Paste the 64-character world publishing code from Editor snapshot.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(input,Json);
        if(bytes.Length>4*1024*1024)throw new InvalidDataException("The selection exceeds 4 MiB. Choose fewer records.");
        using var client=new HttpClient(handler??new HttpClientHandler{ AllowAutoRedirect=false,UseCookies=false },handler==null)
        {
            Timeout=TimeSpan.FromSeconds(85),MaxResponseContentBufferSize=32*1024*1024
        };
        using var message=new HttpRequestMessage(HttpMethod.Post,new Uri(portal,"editor/world"));
        message.Headers.Add("X-World-Key",code);
        message.Content=new ByteArrayContent(bytes);
        message.Content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
        using var response=await client.SendAsync(message);
        var data=await response.Content.ReadAsByteArrayAsync();
        if(!response.IsSuccessStatusCode)
        {
            string reason=(int)response.StatusCode switch
            {
                401 or 403=>"Create a new publishing code and check Publish world content in Roles.",
                404=>"Install the World Publishing server patch on both the API and Admin portal.",
                _=>"Portal returned HTTP "+(int)response.StatusCode+". Check release history before retrying."
            };
            try
            {
                using var error=JsonDocument.Parse(data);
                if(error.RootElement.TryGetProperty("message",out var value))reason=value.GetString()??reason;
            }
            catch(JsonException) { }
            throw new InvalidDataException(reason);
        }
        if(response.Content.Headers.ContentType?.MediaType!="application/json")
            throw new InvalidDataException("The portal did not return a publishing response. Check its address.");
        return data;
    }
}

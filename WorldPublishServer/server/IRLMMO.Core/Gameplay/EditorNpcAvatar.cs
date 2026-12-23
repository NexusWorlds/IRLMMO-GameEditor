using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Core.Gameplay;

public static class EditorNpcAvatar
{
    // Mirror GameEditor Appearance. Empty NPC records have the same effective
    // values as the default avatar shown by the editor and clients.
    private static readonly JsonObject Defaults = new()
    {
        ["schemaVersion"]=2,
        ["hairStyle"]=0, ["beardStyle"]=-1, ["eyesStyle"]=0, ["browStyle"]=0,
        ["mouthStyle"]=0, ["eyewearStyle"]=-1, ["topStyle"]=0, ["bottomStyle"]=0,
        ["glovesStyle"]=0, ["bootsStyle"]=0, ["helmetStyle"]=-1, ["backStyle"]=-1,
        ["gearRightStyle"]=-1, ["gearLeftStyle"]=-1,
        ["skinColor"]="#E9B58E", ["hairColor"]="#4A3023",
        ["beardColor"]="#4A3023", ["browColor"]="#4A3023"
    };

    public static JsonObject Editable(string? raw)
    {
        var node=string.IsNullOrWhiteSpace(raw) ? null : JsonNode.Parse(raw);
        var avatar=node as JsonObject ?? (node is null ? new JsonObject() :
            throw new InvalidDataException("This NPC does not have an editable avatar."));
        if(avatar["renderer"] is {} renderer && renderer.ToString() is not ("" or "avatar"))
            throw new InvalidDataException("This NPC uses a custom renderer. Edit its artwork separately.");
        if(avatar["schemaVersion"] is {} version && !JsonNode.DeepEquals(version,Defaults["schemaVersion"]))
            throw new InvalidDataException("This NPC uses a different avatar version.");
        foreach(var pair in Defaults)
            if(avatar[pair.Key] is null)avatar[pair.Key]=pair.Value!.DeepClone();
        return avatar;
    }

    public static JsonObject? ForTavern(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return null;
        try
        {
            var avatar=Editable(raw);
            var result=new JsonObject();
            foreach(var pair in Defaults)
            {
                var part=avatar[pair.Key]!;
                if(part.GetValueKind()!=pair.Value!.GetValueKind())return null;
                result[pair.Key]=part.DeepClone();
            }
            return result;
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException)
        {
            // Legacy custom artwork must not interrupt contract sync.
            return null;
        }
    }
}

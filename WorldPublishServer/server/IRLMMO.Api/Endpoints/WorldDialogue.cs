using IRLMMO.Core.Entities;
using IRLMMO.Core.Villages;
using IRLMMO.Publishing;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class WorldMutation
{
    private void Dialogue(string key,WorldEdit[] edits)
    {
        var versions=All<NpcDialogueVersionEntity>().Where(v=>v.DialogueKey==key).ToArray();
        var old=versions.Where(v=>v.Status==PlayerVillageStoryPolicy.PublishedStatus).MaxBy(v=>v.Version)
            ?? throw new InvalidDataException("No published chapter for "+key);
        var now=DateTimeOffset.UtcNow;
        var copy=new NpcDialogueVersionEntity
        {
            Id=Guid.NewGuid(), DialogueKey=key, NpcDefinitionId=old.NpcDefinitionId, ChapterKey=old.ChapterKey,
            Version=checked(versions.Max(v=>v.Version)+1), Status=old.Status, SchemaVersion=old.SchemaVersion,
            WorkingTitle=old.WorkingTitle, EntryNodeKey=old.EntryNodeKey, ExistingVillageEntryNodeKey=old.ExistingVillageEntryNodeKey,
            GuestEntryNodeKey=old.GuestEntryNodeKey, CreatedByUserId=actor, PublishedByUserId=actor,
            CreatedAt=now, PublishedAt=now, UpdatedAt=now
        };
        var previous=All<NpcDialogueNodeEntity>().Where(n=>n.DialogueVersionId==old.Id)
            .OrderBy(n=>n.SortOrder).ThenBy(n=>n.NodeKey,StringComparer.Ordinal).ToArray();
        var nodes=previous.ToDictionary(n=>n.Id,n=>new NpcDialogueNodeEntity
        {
            Id=Guid.NewGuid(),DialogueVersionId=copy.Id,NodeKey=n.NodeKey,SpeakerText=n.SpeakerText,
            CloseDialogue=n.CloseDialogue,SortOrder=n.SortOrder
        });
        var choices=All<NpcDialogueChoiceEntity>().Where(c=>c.DialogueVersionId==old.Id)
            .OrderBy(c=>c.SortOrder).ThenBy(c=>c.ChoiceKey,StringComparer.Ordinal).Select(c=>new NpcDialogueChoiceEntity
            {
                Id=Guid.NewGuid(),DialogueVersionId=copy.Id,NodeId=nodes[c.NodeId].Id,ChoiceKey=c.ChoiceKey,
                Label=c.Label,NextNodeKey=c.NextNodeKey,ConditionsJson=c.ConditionsJson,EffectsJson=c.EffectsJson,SortOrder=c.SortOrder
            }).ToArray();
        foreach(var edit in edits)
        {
            if(edit.Field=="name")
            {
                copy.WorkingTitle=Text(edit,string.IsNullOrWhiteSpace(copy.WorkingTitle)?key:copy.WorkingTitle,120);
                continue;
            }
            var path=edit.Field.Split('/');
            var node=nodes.Values.SingleOrDefault(n=>n.NodeKey==path[1]) ?? throw Unsupported();
            if(path.Length==3)node.SpeakerText=Text(edit,node.SpeakerText,3000);
            else
            {
                var choice=choices.SingleOrDefault(c=>c.NodeId==node.Id && c.ChoiceKey==path[3]) ?? throw Unsupported();
                choice.Label=Text(edit,choice.Label,200);
            }
        }
        var graph=new StoryDialogueDefinition(copy.Id,key,copy.NpcDefinitionId,copy.ChapterKey,copy.Version,
            copy.Status,copy.SchemaVersion,copy.WorkingTitle,copy.EntryNodeKey,copy.ExistingVillageEntryNodeKey,
            copy.GuestEntryNodeKey,"",nodes.Values.Select(n=>new StoryDialogueNodeDefinition(n.NodeKey,n.SpeakerText,
                n.CloseDialogue,choices.Where(c=>c.NodeId==n.Id).Select(c=>new StoryDialogueChoiceDefinition(c.ChoiceKey,
                    c.Label,c.NextNodeKey,c.ConditionsJson,c.EffectsJson)).ToArray())).ToArray());
        var validation=PlayerVillageStoryPolicy.Validate(graph);
        Require(validation.Valid,string.Join(" ",validation.Errors));
        copy.ContentHash=PlayerVillageStoryPolicy.ComputeContentHash(graph);
        old.Status=PlayerVillageStoryPolicy.RetiredStatus;
        old.UpdatedAt=now;
        old.RowVersion++;
        Inserts.Add(copy);
        Inserts.AddRange(nodes.Values);
        Inserts.AddRange(choices);
    }
}

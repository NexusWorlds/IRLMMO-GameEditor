using System.Text.Json;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Publishing;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class WorldMutation
{
    private void SetQuest(WorldEdit edit)
    {
        var data=edit.After;
        var id=edit.Id;
        if(edit.Field=="definition")
            Require(next.CreatedQuests.ContainsKey(id) && IdOf(edit.Before,"id")==id && !next.Withdrawn.Contains(id),
                "Only available editor-created quests can be restructured.");
        Require(!data.TryGetProperty("gold",out var gold) || gold.GetInt64()==0,"Use XP and item rewards for world quests.");
        NoLines(data,"flow");
        var giver=IdOf(data,"offerNpcId",180);
        var receiver=Get<NpcDefinitionEntity>(n=>n.Id==IdOf(data,"turnInNpcId",180));
        var cadence=Label(data,"cadence");
        var rotation=Key(Input(data,"rotationGroup",""),"",64,true);
        WorldObjectiveSchedule? schedule=cadence switch {
            "Once" when rotation==""=>null,
            "Daily" or "Weekly"=>new(cadence=="Daily"?WorldObjectiveCadence.Daily:WorldObjectiveCadence.Weekly,
                rotation==""?null:rotation),
            _=>throw new InvalidDataException("Use Daily or Weekly for a rotation group.")
        };
        var rewards=new List<WorldObjectiveItemReward>();
        var requirements=new List<WorldObjectiveItemRequirement>();
        ItemDefinitionEntity Item(string key)
        {
            CheckItem(key);
            return Get<ItemDefinitionEntity>(i=>i.Id==key);
        }
        foreach(var reward in Lines(data,"rewards",32))
        {
            var item=Item(IdOf(reward,"target",180));
            Require(IdOf(reward,"kind")=="item" && rewards.All(r=>r.ItemDefinitionId!=item.Id),"Use one reward per item.");
            rewards.Add(new(item.Id,item.Name,CountOf(reward,"amount")));
        }
        var cls=Label(data,"relatedClass",80,true);
        var profession=Label(data,"relatedProfession",80,true);
        string? previous=null;
        WorldObjectiveClassPrerequisite? classLevel=null;
        WorldObjectiveProfessionPrerequisite? trade=null;
        WorldObjectiveAnyOwnedClassPrerequisite? any=null;
        var kinds=new HashSet<string>();
        foreach(var line in Lines(data,"conditions",32))
        {
            string kind=IdOf(line,"kind");
            Require(kinds.Add(kind) || kind=="hasItem","Duplicate condition "+kind);
            var target=Label(line,"target",180,true);
            int amount=CountOf(line,"amount");
            switch(kind)
            {
                case "completedQuest": previous=IdOf(line,"target",180); break;
                case "hasItem":
                    var required=Item(target);
                    Require(requirements.All(r=>r.ItemDefinitionId!=target),"Combine duplicate hand-in items.");
                    requirements.Add(new(target,required.Name,amount));
                    break;
                case "class":
                    Require(target!="" && (cls=="" || cls==target),"Match the related class.");
                    cls=target;
                    break;
                case "classLevel":
                    Require(amount<=50 && All<ClassDefinitionEntity>().Any(c=>c.Id==target),"Check class and level.");
                    classLevel=new(target,amount,false);
                    break;
                case "anyClassLevel":
                    Require(amount<=50,"Check class level.");
                    any=new(amount);
                    break;
                case "professionLevel":
                    Require(profession=="" || profession==target,"Match the related profession.");
                    profession=target;
                    trade=new(target,amount);
                    break;
                default: throw new InvalidDataException("Unsupported condition "+kind+". Use minimum active class level for level gates.");
            }
        }
        if(cls!="")Require(All<ClassDefinitionEntity>().Any(c=>c.Id==cls),"Unknown class.");
        if(profession!="")
        {
            Require(All<ProfessionDefinitionEntity>().Any(p=>p.Id==profession),"Unknown profession.");
            trade??=new(profession,1);
        }
        var goals=Lines(data,"objectives");
        Require(goals.Length==1,"Choose one progress objective. Use hasItem lines for multiple hand-ins.");
        var goal=goals[0];
        var type=IdOf(goal,"kind");
        var key=Label(goal,"target",180,true);
        string display,resource="",itemKey="";
        int count=CountOf(goal,"amount",1,100000);
        switch(type)
        {
            case "collectItem":
                Require(requirements.Count==0,"For multiple items select inventory_items and enter all items under hasItem.");
                itemKey=key;
                display=Item(key).Name;
                break;
            case "inventory_items":
                Require(requirements.Count>0,"Add hasItem lines for each item to hand in.");
                display="Required items";
                count=requirements.Sum(r=>r.Quantity);
                break;
            case "combat_victory": display="Combat victories"; break;
            case "defeatEnemy":
                resource=key;
                display=Get<CreatureDefinitionEntity>(r=>r.Id==key && r.IsEnabled).DisplayName;
                break;
            case "resource_definition":
                resource=key;
                display=Get<ResourceDefinitionEntity>(r=>r.Id==key).Name;
                break;
            case "crafting_recipe":
                resource=itemKey=key;
                display=Get<RecipeDefinitionEntity>(r=>r.Id==key && r.IsEnabled).Name;
                break;
            default: throw new InvalidDataException("Choose collectItem, inventory_items, defeatEnemy, combat_victory, resource_definition or crafting_recipe.");
        }
        var inventory=type is "collectItem" or "inventory_items";
        next.CreatedQuests[id]=new(id,Label(data,"name",120),Label(data,"description",2000),IdOf(data,"type"),
            type,resource,itemKey,display,inventory,count,Number(Input(data,"experience",0L),0L,0,10000000),
            giver,receiver.Id,receiver.DisplayName,RequiredClassId:cls==""?null:cls,
            GrantClassPrerequisite:classLevel,PrerequisiteClaimedObjectiveKey:previous,
            RequiredItems:requirements.Count==0?null:requirements,ConsumeTargetItemOnClaim:type=="collectItem",
            GrantProfessionPrerequisite:trade,ItemRewards:rewards.Count==0?null:rewards,
            RequiredItemsDriveProgress:inventory,GrantAnyOwnedClassPrerequisite:any,Schedule:schedule,
            MinimumActiveClassLevel:CountOf(data,"minimumActiveClassLevel",0,50),
            MailOverflowRewards:data.GetProperty("mailOverflowRewards").GetBoolean());
    }

    private void CheckStructures(WorldEdit[] changes)
    {
        foreach(var change in changes.Where(e=>e.Kind=="npc" && e.Field=="create"))
        foreach(var link in Lines(change.After,"quests"))
        {
            var key=IdOf(link,"targetId",180);
            if(!next.CreatedQuests.TryGetValue(key,out var quest))
            {
                Require(WorldObjectiveCatalog.TryGet(key,out quest),"Include the linked quest in this release.");
                if(next.Quests.TryGetValue(key,out var update))quest=update.Apply(quest);
            }
            Require(quest.GrantNpcDefinitionId==change.Id || quest.TurnInNpcDefinitionId==change.Id,
                "Choose this NPC as the offer or turn-in NPC on "+key);
        }
        foreach(var quest in next.CreatedQuests.Values.Where(q=>!next.Withdrawn.Contains(q.Key)))
        {
            foreach(var key in new[]{quest.GrantNpcDefinitionId,quest.TurnInNpcDefinitionId})
                Require(All<NpcDefinitionEntity>().Any(n=>n.Id==key && n.CanTalk && n.IsEnabled),
                    quest.Key+" requires an enabled talking NPC "+key);
            foreach(var reward in quest.ItemRewards??[])CheckItem(reward.ItemDefinitionId);
            foreach(var required in quest.RequiredItems??[])CheckItem(required.ItemDefinitionId);
            if(quest.CountsInventory && quest.TargetItemDefinitionId!="")CheckItem(quest.TargetItemDefinitionId);
            if(quest.TargetKind=="defeatEnemy")
                Require(All<CreatureDefinitionEntity>().Any(r=>r.Id==quest.TargetResourceDefinitionId && r.IsEnabled),
                    "Missing or disabled target for "+quest.Key);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase){quest.Key};
            for(var key=quest.PrerequisiteClaimedObjectiveKey;key!=null;)
            {
                Require(seen.Add(key) && !next.Withdrawn.Contains(key),"Circular or withdrawn prerequisite for "+quest.Key);
                if(next.CreatedQuests.TryGetValue(key,out var prior))key=prior.PrerequisiteClaimedObjectiveKey;
                else
                {
                    Require(WorldObjectiveCatalog.TryGet(key,out var known),"Unknown prerequisite "+key);
                    key=known.PrerequisiteClaimedObjectiveKey;
                }
            }
        }
    }
}

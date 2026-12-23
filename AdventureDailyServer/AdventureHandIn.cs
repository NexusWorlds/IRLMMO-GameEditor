using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Gameplay;

namespace IRLMMO.Api.Endpoints;

internal sealed partial class TestDungeonLayout
{
    internal WorldObjectiveDefinition? HandIn { get; private set; }

    // A Test upload can be a source of real rewards. Authorize the economic terms
    // on the server before admitting a local giver to the shared quest catalogue.
    private bool ReadHandIn()
    {
        if (Quest.Objectives is not [{ Kind: "inventory_items" } goal]) return false;
        const string village = "frostlight_bellrunner";
        const string prefix = "adventure." + village + ".";
        string[] ingredients = ["frostlight.winterberry_sprig","frostlight.rimeglass_shard","frostlight.solstice_ember"];
        if (Map.Id != village || Map.Zone == null || Quest.Id != prefix+"heart_of_frostlight" ||
            Quest.OfferNpcId != prefix+"santa" || Quest.TurnInNpcId != Quest.OfferNpcId ||
            !Map.Objects.Any(o => o.Kind == 1 && o.ContentId == Quest.OfferNpcId && o.Interactable) ||
            !Content.TryGetValue(Quest.Id, out var row) || goal.Amount != ingredients.Length ||
            row.GetProperty("cadence").GetString() != "Daily" || !row.GetProperty("mailOverflowRewards").GetBoolean() ||
            row.GetProperty("gold").GetInt64() != 0 || row.GetProperty("experience").GetInt64() != 0 ||
            row.TryGetProperty("rotationGroup", out _) || row.TryGetProperty("minimumActiveClassLevel", out _))
            throw new InvalidDataException("No approved daily exchange matches this map, giver and schedule.");

        string Label(string key) => Content.TryGetValue(key,out var item) &&
            item.GetProperty("name").GetString() is {Length: >0 and <=160} name
            ? name : throw new InvalidDataException("Missing linked record for " + key);
        string ReadItem(JsonElement line,string kind) =>
            line.GetProperty("kind").GetString()==kind && line.GetProperty("amount").GetInt32()==1 &&
            line.GetProperty("target").GetString() is {} id
            ? id : throw new InvalidDataException("Unexpected exchange rule or quantity.");
        var inputs = row.GetProperty("conditions").EnumerateArray().Select(x=>ReadItem(x,"hasItem")).ToArray();
        var rewards = row.GetProperty("rewards").EnumerateArray().Select(x=>ReadItem(x,"item")).ToArray();
        if (!ingredients.Order(StringComparer.Ordinal).SequenceEqual(inputs.Order(StringComparer.Ordinal)) ||
            rewards is not ["frostlight.idol"])
            throw new InvalidDataException("Unapproved hand-in items or reward.");
        HandIn = new(Quest.Id,Quest.Name,Quest.Description,"quest","inventory_items","","","Idol reagents",
            true,goal.Amount,0,Quest.OfferNpcId,Quest.TurnInNpcId,Label(Quest.OfferNpcId),
            RequiredItems: inputs.Select(id=>new WorldObjectiveItemRequirement(id,Label(id),1,true)).ToArray(),
            ItemRewards: [new(rewards[0],Label(rewards[0]),1)],RequiredItemsDriveProgress:true,
            Schedule:new(WorldObjectiveCadence.Daily),MailOverflowRewards:true);
        return true;
    }
}

internal sealed partial class TestDungeonRun
{
    // Cache the display values only. World services own progress, reset, consumption and delivery.
    internal sealed record HandInView(bool Accepted,bool Claimed,int Count,object[] Rows);
    internal HandInView? DailyView { get; private set; }
    internal DateTimeOffset NextReset { get; private set; }

    internal async Task<string?> VisitGiver(IServiceProvider services, Guid characterId,
        string action, DateTimeOffset now, CancellationToken ct)
    {
        var quest = layout.HandIn!;
        if (!WorldObjectiveCatalog.TryGet(quest.Key,out var current) || !ReferenceEquals(quest,current))
            return "The village quest changed. Re-enter the village to refresh it.";
        var progress = services.GetRequiredService<ObjectiveProgressService>();
        try
        {
            if (action=="acceptQuest")
                await progress.GrantObjectiveAsync(characterId,quest.Key,now,ct);
            else if (action=="turnInQuest")
            {
                var result = await services.GetRequiredService<ObjectiveClaimService>()
                    .ClaimAsync(characterId,quest.Key,ct);
                if (!result.Success) return result.Message;
            }
            var state = await progress.LoadNpcQuestStateAsync(characterId,quest.GrantNpcDefinitionId!,now,ct);
            var entry = state.Objectives.SingleOrDefault(o=>o.ObjectiveDefinitionKey==quest.Key);
            bool claimed = entry?.Status=="claimed";
            object[] rows = [];
            if (entry!=null && !claimed)
            {
                var items = await progress.LoadRequiredItemProgressAsync(characterId,[entry],now,ct);
                if (items.TryGetValue(quest.Key,out var counts))
                    rows = counts.Select(c=>(object)new { kind="inventory_items",label=c.DisplayName,
                        progress=Math.Min(c.CurrentQuantity,c.RequiredQuantity),required=c.RequiredQuantity }).ToArray();
            }
            DailyView = new(entry!=null,claimed,claimed?quest.RequiredCount:entry?.ProgressCurrent??0,rows);
            NextReset = quest.Schedule!.PeriodStart(now).AddDays(1);
            return null;
        }
        catch (ObjectiveNotGrantedException e) { return e.Message; }
    }
}

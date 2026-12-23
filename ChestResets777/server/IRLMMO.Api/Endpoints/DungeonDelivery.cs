using System.Security.Cryptography;
using IRLMMO.Authoring;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Only called under DungeonFinderRegistry.Gate, after checking membership, run id and layout.
internal sealed class DungeonDelivery(IrlmmoDbContext db, IServiceProvider services, DungeonFinderInstance instance, DateTimeOffset now)
{
    private readonly Dictionary<Guid,CombatLootDelivery> deliveries=[];
    private readonly Dictionary<Guid,List<string>> receipts=[];
    private async Task Grant(Guid id,ItemDefinitionEntity item,int quantity,CancellationToken ct)
    {
        if(!deliveries.TryGetValue(id,out var delivery)){
            var owner=await db.Characters.SingleAsync(x=>x.Id==id,ct);
            delivery=new CombatLootDelivery(db,services.GetRequiredService<InventoryItemMutationAuthority>(),
                instance.Id,owner,now,Guid.NewGuid());
            deliveries[id]=delivery;
        }
        int before=delivery.Loot.Count;
        await delivery.GrantAsync(item,quantity,ct);
        if(!receipts.TryGetValue(id,out var rows))receipts[id]=rows=[];
        rows.Add(delivery.Loot.Count==before?item.Name+" already owned":
            $"{quantity} × {item.Name}"+(delivery.Loot[^1].SentToMail?" (mail)":""));
    }
    private async Task Commit(Func<Task> mutate,CancellationToken ct)
    {
        await using var transaction=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        try{
            await mutate();
            foreach(var delivery in deliveries.Values)delivery.StageOverflow();
            await db.SaveChangesAsync(ct);
            await DungeonFinderRegistry.SaveAsync(db,ct);
            await transaction.CommitAsync(ct);
        }catch{
            DungeonFinderRegistry.ReloadRequired();
            throw;
        }
    }

    internal async Task<string?> Open(TestDungeonRun run,TestDungeonLayout.Placement marker,CancellationToken ct)
    {
        if(!run.MayClaim(marker))return "Move closer, check the conditions or wait for this resource to return.";
        var prize=marker.Prize;
        var viewer=run.Viewer;
        if(marker.Kind==10)return "Update your game client to play the gathering minigame.";
        bool personal=run.PersonalChest(marker);
        if(personal && (!instance.Arrived.TryGetValue(viewer,out var opener) || !ReferenceEquals(opener,run) || opener.Completed))
            return "Enter the adventure zone before opening this chest.";
        Guid[] members=personal ? [viewer] : instance.Arrived.Where(pair=>!pair.Value.Completed).Select(pair=>pair.Key).ToArray();
        var lines=prize?.Lines??[];
        var itemIds=lines.Select(l=>l.Item).Distinct().ToArray();
        var definitions=await db.ItemDefinitions.AsNoTracking().Where(x=>x.IsEnabled&&itemIds.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,ct);
        if(itemIds.Length!=definitions.Count||lines.Any(l=>definitions[l.Item].IsUnique&&l.High!=1))
            return "An item is unavailable or a unique item has an invalid quantity. Nothing was consumed.";
        var quests=lines.Select(l=>l.Quest).Where(q=>q.Length>0).Distinct().ToArray();
        var active=await db.CharacterObjectives.AsNoTracking().Where(x=>members.Contains(x.CharacterId)&&
            x.Status=="active"&&quests.Contains(x.ObjectiveDefinitionKey)).Select(x=>new{x.CharacterId,x.ObjectiveDefinitionKey}).ToListAsync(ct);
        bool Eligible(PrizeLine l,Guid id)=>l.Quest.Length==0||active.Any(a=>a.CharacterId==id&&a.ObjectiveDefinitionKey==l.Quest)||
            instance.Dungeon.Layout.Quest.Id==l.Quest&&instance.Arrived[id].HasActiveLocalQuest;
        bool Any(PrizeLine l)=>members.Any(id=>Eligible(l,id));
        if(prize!=null&&prize.Gold==0&&!lines.Any(Any))return personal ? "You have no eligible quest rewards here." : "No eligible quest rewards for this party.";
        bool unavailable=false;
        await Commit(async ()=>{
            if(personal &&
               !await AdventureChestStore.Reserve(db,viewer,instance.Dungeon.Layout.Map.Id,marker.Id,now,prize!.ChestReadyAt(now.ToUnixTimeMilliseconds()),ct)){
                unavailable=true;
                return;
            }
            if(!run.Claim(marker))throw new InvalidOperationException("This reward was already claimed.");
            await DungeonQuestCredit.Apply(db,instance,run,now,ct);
            var markerOp=IRLMMO.Infrastructure.Guilds.GuildProgressionService.DeterministicOperationId(viewer,"dungeon_object",$"{instance.Id}:{marker.Id}");
            await new IRLMMO.Infrastructure.Guilds.GuildProgressionService(db).StageExperienceContributionAsync(
                viewer,25,"dungeon_object",instance.Id.ToString(),markerOp,now,ct);
            if(prize==null){run.Notice((marker.Passage?.Style=="Pickup"?"Collected ":"Rescued ")+marker.Name);return;}
            foreach(var id in members.Order()){
                receipts[id]=[];
                if(prize.Gold>0){
                    var result=await services.GetRequiredService<GoldTransactionAuthority>().CreditAsync(id,prize.Gold,"dungeon_chest",
                        instance.Id.ToString("D"),Guid.NewGuid(),new{placement=marker.Id},now,ct);
                    if(!result.Success)throw new InvalidOperationException("Dungeon gold could not be credited.");
                    receipts[id].Add($"{prize.Gold} gold");
                }
            }
            foreach(var (line,qty) in prize.Draw(Any,RandomNumberGenerator.GetInt32)){
                var item=definitions[line.Item];
                var eligible=members.Where(id=>Eligible(line,id)).Order().ToArray();
                if(eligible.Length>1&&!line.Each){
                    instance.Claims.Enqueue(GroupLootOffer.Create(item.Id,item.Name,item.Description,item.IconKey,item.Rarity,qty,
                        eligible.Select(id=>new EnemyLootRoller(id,id,instance.Roster[id].Name))),now);
                    foreach(var id in eligible)if(!receipts[id].Contains("Roll in Location"))receipts[id].Add("Roll in Location");
                }
                else foreach(var id in eligible)await Grant(id,item,qty,ct);
            }
            foreach(var (id,rows) in receipts)
                instance.Claims.Tell(id,marker.Name+" · "+(rows.Count==0?"No drops":string.Join(", ",rows)));
        },ct);
        if(unavailable){
            await run.LoadChestTimersAsync(db,now,true,ct);
            return "This chest is still recharging.";
        }
        return null;
    }

    internal async Task Advance(Guid viewer,string action,string? target,CancellationToken ct)
    {
        var claims=instance.Claims;
        if(claims.Offers.Count==0)return;
        if(action is not ("roll" or "pass")&&now<claims.Offers[0].ReadyAt)return;
        await Commit(async ()=>{
            if(action is "roll" or "pass")claims.Answer(viewer,target,action=="roll",now);
            if(claims.Resolve(now) is not {} offer)return;
            string report=offer.ItemName+" · Everyone passed";
            if(offer.Winner is {CharacterId:Guid id} winner){
                var item=await db.ItemDefinitions.AsNoTracking().SingleAsync(x=>x.Id==offer.ItemId&&x.IsEnabled,ct);
                await Grant(id,item,offer.Quantity,ct);
                report=$"{winner.Name} rolled {winner.Score} · {offer.Quantity} × {item.Name}";
            }
            foreach(var choice in offer.Choices)
                if(choice.CharacterId is Guid player)
                    claims.Tell(player,receipts.TryGetValue(player,out var rows)?$"Roll {choice.Score} · "+string.Join(", ",rows):report);
        },ct);
    }
}

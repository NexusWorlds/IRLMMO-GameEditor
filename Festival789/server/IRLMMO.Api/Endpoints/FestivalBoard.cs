using IRLMMO.Authoring;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

// Project ordinary world quests onto adventure NPCs. The quest journal, grant and claim
// services own all state. This partial also replaces the old merchant dialogue file on upgrade.
internal sealed partial class TestDungeonRun
{
    internal sealed record NpcTask(string Id, string Name, string Description, string OfferNpcId,
        int Required, int Progress, bool Accepted, bool TurnedIn, string? Receipt = null);
    internal NpcTask[] AdventureOffers = [];
    private DateTimeOffset nextOfferRefresh;
    private FestivalJournal.Season? offerSeason;
    private string? offerGiver;

    internal static string? GiverForMap(string map) => map switch
    {
        "frostlight_market_preview" => WorldObjectiveCatalog.MerryNpc,
        "frostlight_bellrunner" => WorldObjectiveCatalog.FestivalSanta,
        _ => null
    };

    internal async Task RefreshOffersAsync(IrlmmoDbContext db, IServiceProvider services, Guid characterId,
        string? giver, DateTimeOffset now, bool force, CancellationToken ct)
    {
        var season = FestivalJournal.Open(now);
        if (giver == null || season == null)
        {
            AdventureOffers = [];
            offerGiver = null;
            return;
        }
        if (!force && offerGiver == giver && offerSeason == season && now < nextOfferRefresh) return;
        var service = services.GetRequiredService<ObjectiveProgressService>();
        // Reaching the village makes the delivery ready. Only an explicit NPC turn-in pays it.
        if (giver == WorldObjectiveCatalog.FestivalSanta)
        {
            var invitation = await db.CharacterObjectives.SingleOrDefaultAsync(o=>o.CharacterId==characterId
                && o.ObjectiveDefinitionKey==WorldObjectiveCatalog.FestivalInvitationKey,ct);
            if (invitation?.Status=="active" && FestivalInvitation.Current(invitation.ClaimResultSnapshot, now))
            {
                invitation.ProgressCurrent=invitation.ProgressRequired;
                invitation.Status="completed";
                invitation.CompletedAt=invitation.UpdatedAt=now;
                await db.SaveChangesAsync(ct);
            }
        }
        var (definitions, objectives, grantable) = await service.LoadNpcQuestStateAsync(characterId, giver, now, ct);
        var rows=new List<NpcTask>();
        foreach (var quest in definitions)
        {
            if (quest.TargetKind!="festival_activity" && quest.Key!=WorldObjectiveCatalog.FestivalInvitationKey) continue;
            var row=objectives.FirstOrDefault(o=>o.ObjectiveDefinitionKey==quest.Key);
            if (row?.Status=="claimed" || (row==null && (quest.GrantNpcDefinitionId!=giver || !grantable.Contains(quest.Key)))) continue;
            var book=WorldObjectiveCatalog.FestivalContent;
            if(!book.Pages.TryGetValue(quest.Key,out var lines))continue;
            int current=row?.ProgressCurrent??0, required=row?.ProgressRequired??quest.RequiredCount;
            var text=book.Text(quest.Key,row==null?lines.Offer:current>=required?lines.Ready:lines.Progress,current,required);
            rows.Add(new(quest.Key,quest.Title,text,giver,row?.ProgressRequired??quest.RequiredCount,
                row?.ProgressCurrent??0,row!=null,false));
        }
        AdventureOffers=rows.ToArray();
        offerSeason=season;
        offerGiver=giver;
        nextOfferRefresh=now.AddSeconds(15);
        var boundary=VancouverClock.Midnight(now,1);
        if (nextOfferRefresh>boundary) nextOfferRefresh=boundary;
    }

    internal async Task<NpcTask> VisitAdventureObjectiveAsync(IrlmmoDbContext db,IServiceProvider services,
        Guid characterId,string giver,string key,string action,DateTimeOffset now,CancellationToken ct)
    {
        await RefreshOffersAsync(db,services,characterId,giver,now,true,ct);
        var row=AdventureOffers.SingleOrDefault(r=>r.Id==key && r.OfferNpcId==giver)
            ?? throw new ObjectiveNotGrantedException("That quest is no longer available. Speak to the NPC again.");
        if(action=="talk")return row;
        if(action=="acceptQuest" && !row.Accepted && giver==WorldObjectiveCatalog.MerryNpc)
        {
            await services.GetRequiredService<ObjectiveProgressService>().GrantObjectiveAsync(characterId,key,now,ct);
            await RefreshOffersAsync(db,services,characterId,giver,now,true,ct);
            var accepted=AdventureOffers.SingleOrDefault(r=>r.Id==key && r.Accepted)
                ?? throw new ObjectiveNotGrantedException("Reopen the quest journal to check this quest.");
            var content=WorldObjectiveCatalog.FestivalContent;
            return accepted with { Description=content.Text(key,content.Pages[key].Accepted,accepted.Progress,accepted.Required) };
        }
        if(action!="turnInQuest" || !row.Accepted || row.Progress<row.Required)
            throw new ObjectiveNotGrantedException("Complete the quest before turning it in.");
        var book=WorldObjectiveCatalog.FestivalContent;
        var lines=book.Pages[key];
        var claim=await services.GetRequiredService<ObjectiveClaimService>().ClaimAdventureObjectiveAsync(characterId,key,giver,ct);
        if(!claim.Success)throw new ObjectiveNotGrantedException(claim.Message);
        await RefreshOffersAsync(db,services,characterId,giver,now,true,ct);
        return row with { TurnedIn=true, Receipt=book.Text(key,claim.IsReplay?lines.Replay:lines.Completed,row.Progress,row.Required) };
    }
}

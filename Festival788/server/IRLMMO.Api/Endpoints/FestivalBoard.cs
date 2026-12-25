using IRLMMO.Authoring;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;
using IRLMMO.Infrastructure.Data;
using IRLMMO.Infrastructure.Economy;
using IRLMMO.Infrastructure.Gameplay;
using Microsoft.EntityFrameworkCore;

namespace IRLMMO.Api.Endpoints;

internal static class FestivalBoard
{
    internal static async Task<object> Visit(IrlmmoDbContext db,IServiceProvider services,Guid id,string? choice,
        FestivalJournal.Season season,DateTimeOffset now,CancellationToken ct){
        var choices=new List<object>();
        void Add(string code,string label)=>choices.Add(new{id="winter:"+code,label});
        object Page(string text)=>new{text,choices,canTrade=false};
        object Home(string text){
            Add("trade","Shop for decorations");
            foreach(var group in new[]{"Daily","Weekly"})
                if(season.Quests.Any(q=>q.Cadence==group))Add("tasks:"+group,group+" quests");
            return Page(text);
        }
        var parts=choice?.Split(':')??[];
        if(parts.Length<3||parts[1]!="tasks"||parts[2] is not ("Daily" or "Weekly"))
            return Home("Looking for decorations? I also have a few errands. Your progress counts as you play. Choose one reward per day and one per week.");
        var group=parts[2];
        var weekly=group=="Weekly";
        var start=FestivalRules.Start(now,weekly);
        var rows=season.Quests.Where(q=>q.Cadence==group).OrderBy(q=>q.Id,StringComparer.Ordinal).ToArray();
        if(rows.Length==0)return Home("The quest list changed.");
        var reset=weekly?"Monday at midnight":"midnight";
        var stamp=season.Edition+"-"+VancouverClock.Day(start);
        Task<bool> Paid(CancellationToken token)=>db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM festival_claims WHERE player={id} AND edition={season.Edition}
            AND cadence={group} AND period_start={start}
            """).AnyAsync(token);
        Task<List<string>> Actions(CancellationToken token)=>db.Database.SqlQuery<string>($"""
            SELECT kind AS "Value" FROM festival_receipts WHERE player={id} AND edition={season.Edition}
            AND at_utc>={start} AND at_utc<={now}
            """).ToListAsync(token);
        if(await Paid(ct))return Home($"{group} reward already collected. Resets {reset} in Vancouver.");
        var schedule=new WorldObjectiveSchedule(weekly?WorldObjectiveCadence.Weekly:WorldObjectiveCadence.Daily,"frostlight."+group);
        var lead=schedule.SelectQuest(id,start,rows.Select(q=>q.Id).ToArray());
        var ordered=rows.OrderByDescending(q=>q.Id==lead).ToArray();
        if(parts.Length>=4&&parts[3]!=stamp)return Home("A new period has started. Check the current quests.");
        if(parts.Length==6&&parts[5]=="claim"&&rows.SingleOrDefault(q=>q.Id==parts[4]) is {} quest){
            var note=await services.GetRequiredService<SerializableEconomyExecutor>().ExecuteAsync("festival_quest",async token=>{
                await services.GetRequiredService<EconomyRowLockService>().LockInventoryStatesAsync([id],token);
                var at=services.GetRequiredService<TimeProvider>().GetUtcNow();
                if(FestivalJournal.Open(at)!=season||FestivalRules.Start(at,weekly)!=start)return "The festival or quest period changed.";
                if(FestivalRules.Progress(quest,await Actions(token))<quest.Count)return "Keep going. That quest is not complete.";
                var first=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO festival_claims(player,edition,cadence,period_start,quest,tokens,paid_at)
                    VALUES({id},{season.Edition},{group},{start},{quest.Id},{quest.Tokens},{at})
                    ON CONFLICT DO NOTHING
                    """,token);
                if(first!=1)return "Already collected for this period.";
                var wallet=await db.CharacterCurrencyBalances.SingleOrDefaultAsync(x=>x.CharacterId==id&&x.CurrencyType==Frostlight.Currency,token);
                if(wallet==null){
                    wallet=new CharacterCurrencyBalanceEntity{CharacterId=id,CurrencyType=Frostlight.Currency};
                    db.CharacterCurrencyBalances.Add(wallet);
                }
                FrostlightWallet.Stage(db,wallet,quest.Tokens,Guid.NewGuid(),"festival_quest",quest.Id,at);
                return $"{quest.Name} complete! +{quest.Tokens} Frostlight tokens. Balance {wallet.Balance}.";
            },ct);
            return Home(note);
        }
        var actions=await Actions(ct);
        var index=parts.Length==5?Array.FindIndex(ordered,q=>q.Id==parts[4]):0;
        if(index<0)index=0;
        var selected=ordered[index];
        long progress=FestivalRules.Progress(selected,actions);
        if(progress>=selected.Count)Add($"tasks:{group}:{stamp}:{selected.Id}:claim",$"Collect {selected.Tokens} tokens");
        if(ordered.Length>1)Add($"tasks:{group}:{stamp}:{ordered[(index+1)%ordered.Length].Id}","Another route");
        Add("home","Back to Merry");
        return Page($"{group} · {selected.Name} ({index+1}/{rows.Length})\n{FestivalQuest.Actions[selected.Activity]} · {progress}/{selected.Count}\n{selected.Tokens} tokens. Choose one {group.ToLowerInvariant()} reward. Resets {reset} in Vancouver.");
    }
}

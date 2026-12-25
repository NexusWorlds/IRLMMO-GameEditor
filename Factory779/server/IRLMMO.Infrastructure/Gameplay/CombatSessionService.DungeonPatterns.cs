using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class CombatSessionService {
    static string? DungeonPattern(CombatSessionEntity session)=>
        ReadStringProperty(session.DifficultyProfileJson,"dungeonPattern") is {} id && id is ("barrage" or "repair" or "winter") ? id : null;
    internal static (string key,string title,int seconds) NextRotation(string style,int turn,bool final) =>
        (style,turn%4) switch {
            ("barrage",1)=>("blizzard","Wind-up Volley",3),
            ("barrage",3)=>("smash","Captain's Salute",4),
            ("barrage",_)=>("smash","Ratchet Strike",2),
            ("repair",1)=>("blizzard","Boiler Vent",3),
            ("repair",3)=>("bloom","Emergency Repair",5),
            ("repair",_)=>("smash","Stamping Press",2),
            ("winter",_) when final&&turn%2==1=>("blizzard","Shatter the Wish",3),
            ("winter",2)=>("blizzard","Midnight Frost",4),
            _=>("smash","Frozen Thread",2)
        };
    sealed class RotationState { public int Turn {get;set;} }
    async Task<bool> AdvanceRotation(string style,CombatSessionEntity session,List<CombatParticipantEntity> actors,
        List<CombatActionEntity> actions,List<CombatStatusEffectEntity> statuses,List<CombatAttentionEntity> attention,
        DateTimeOffset now,CancellationToken ct){
        var boss=actors.FirstOrDefault(a=>a.Team=="enemies"&&a.CurrentHealth>0);
        var party=actors.Where(WorldBossFightPolicy.IsLivingFighter).OrderBy(a=>a.Id).ToArray();
        if(boss==null||party.Length==0)return false;
        var state=JsonSerializer.Deserialize<RotationState>(boss.ClassEngineStateJson)??new();
        bool final=style=="winter"&&boss.CurrentHealth<=boss.MaximumHealth*.35m;
        var cast=actions.FirstOrDefault(a=>a.Id==boss.CurrentActionId&&a.Status==CombatActionStatus.Committed);
        if(cast!=null&&cast.ResolvesAt<=now){
            void Strike(CombatParticipantEntity p,decimal fraction){
                var scale=IncomingDamageModifier(statuses,boss,p,actors,"magical_contact",now);
                var damage=AngelCombatPolicy.MechanicDamage(p.MaximumHealth,fraction,scale);
                ApplyDamage(session,cast,boss,p,damage,CombatContactOutcome.Solid,"magical_contact",actors,attention,now);
            }
            if(cast.AbilityId=="enemy_frostlight_bloom")
                ApplyHealing(session,cast.AbilityId,boss,boss,boss.MaximumHealth*.04m,actors,attention,now);
            else if(cast.AbilityId=="enemy_frostlight_blizzard")
                foreach(var p in party)Strike(p,final?.115m:.08m);
            else if(party.FirstOrDefault(p=>p.Id==cast.TargetParticipantId) is {} target)
                Strike(target,style=="barrage"&&state.Turn%4==0?.30m:.16m);
            cast.Status=CombatActionStatus.Resolved;cast.RecoveryEndsAt=cast.UpdatedAt=now;
            boss.CurrentActionId=null;boss.State=CombatParticipantState.Recovering;
            boss.ReadyAt=now.AddSeconds(final?1:2);
            AddEvent(session,"action_resolved",boss.Id,cast.TargetParticipantId,cast.AbilityId,new{actionId=cast.Id},now);
        }else if(cast==null&&boss.State==CombatParticipantState.Ready&&now>=boss.ReadyAt){
            var index=state.Turn++;
            var (key,title,seconds)=NextRotation(style,index,final);
            var target=key=="bloom"?boss:party[index%party.Length];
            var end=now.AddSeconds(seconds);
            var action=new CombatActionEntity{Id=Guid.NewGuid(),CombatSessionId=session.Id,ActorParticipantId=boss.Id,
                TargetParticipantId=target.Id,AbilityId="enemy_frostlight_"+key,ClientActionId=$"rotation:{Guid.NewGuid():N}",
                Status=CombatActionStatus.Committed,Sequence=await NextActionSequenceAsync(session.Id,ct),
                RequestedAt=now,CommittedAt=now,ResolvesAt=end,UpdatedAt=now};
            db.CombatActions.Add(action);actions.Add(action);boss.CurrentActionId=action.Id;boss.State=CombatParticipantState.Committed;
            boss.ReadyAt=end;
            AddEvent(session,"action_committed",boss.Id,target.Id,action.AbilityId,new{actionId=action.Id,displayName=title},now);
        }else return false;
        boss.ClassEngineStateJson=JsonSerializer.Serialize(state);Touch(boss,now);
        return true;
    }
}

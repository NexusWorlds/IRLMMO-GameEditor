using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Infrastructure.Gameplay;

public static class GuildRaid {
    // A courtyard occupant remains in HomeOccupants while fighting. The character
    // projection can represent only one location. Persist the return instance on
    // the combat session and move all four world-state fields together.
    public static bool Enter(CharacterWorldStateEntity world, Guid court, Guid encounter){
        if(court==Guid.Empty || encounter==Guid.Empty || world.WorldState!=CharacterWorldState.InHome ||
            world.ActiveHomeInstanceId!=court || world.HomeRole!=IRLMMO.Core.Housing.HomeOccupantRole.Guest ||
            world.ActiveEncounterId!=null)return false;
        world.ActiveHomeInstanceId=null;
        world.HomeRole=null;
        world.ActiveEncounterId=encounter;
        world.WorldState=CharacterWorldState.InCombat;
        return true;
    }

    public static void Exit(CharacterWorldStateEntity world, Guid? eligibleCourt){
        world.ActiveEncounterId=null;
        world.ActiveHomeInstanceId=eligibleCourt;
        world.HomeRole=eligibleCourt.HasValue?IRLMMO.Core.Housing.HomeOccupantRole.Guest:null;
        world.WorldState=eligibleCourt.HasValue?CharacterWorldState.InHome:CharacterWorldState.Exploring;
    }

    public static Func<bool> CourtyardOpen {get;set;}=()=>false;
}

public sealed partial class CombatSessionService {
    static bool GuildGuardian(CombatSessionEntity session)=>
        ReadStringProperty(session.DifficultyProfileJson,"guildGuardian")=="active";
    sealed class GuardianState{
        public int Move {get;set;}
        public Guid? Frozen {get;set;}
        public DateTimeOffset Thaw {get;set;}
        public bool Melt {get;set;}
    }
    async Task<bool> AdvanceGuardian(CombatSessionEntity session,List<CombatParticipantEntity> actors,
        List<CombatActionEntity> actions,List<CombatStatusEffectEntity> statuses,List<CombatAttentionEntity> attention,
        DateTimeOffset now,CancellationToken ct){
        var boss=actors.SingleOrDefault(a=>a.Team=="enemies"&&a.CreatureSpawnId==session.EncounterId);
        if(boss==null)return false;
        var party=actors.Where(WorldBossFightPolicy.IsLivingFighter).OrderBy(a=>a.Id).ToArray();
        var state=JsonSerializer.Deserialize<GuardianState>(boss.ClassEngineStateJson)??new();
        bool changed=false;
        var adds=actors.Where(a=>a.Team=="enemies" && a!=boss && a.CurrentHealth>0).ToArray();
        void Retire(CombatParticipantEntity a){
            a.CurrentHealth=0;a.State=CombatParticipantState.Incapacitated;Touch(a,now);changed=true;
        }
        void Spawn(string name,string visual,decimal fraction){
            var hp=Math.Max(1m,Math.Round(boss.MaximumHealth*fraction));
            var a=new CombatParticipantEntity{Id=Guid.NewGuid(),CombatSessionId=session.Id,Team="enemies",ParticipantKind="creature",ClassId="enemy",
                DisplayName=name,VisualAssetKey=visual,ActualLevel=boss.ActualLevel,EffectiveLevel=boss.EffectiveLevel,FormationLine=CombatFormationLine.Front,
                CurrentHealth=hp,MaximumHealth=hp,StatSnapshotJson=boss.StatSnapshotJson,State=CombatParticipantState.Ready,ReadyAt=now.AddMinutes(1),
                JoinedAt=now,UpdatedAt=now,StateVersion=1};
            actors.Add(a);db.CombatParticipants.Add(a);changed=true;
        }
        if(boss.CurrentHealth<=0||party.Length==0){
            foreach(var a in adds)Retire(a);
            return changed;
        }
        foreach(var a in adds.Where(a=>a.JoinedAt.AddSeconds(a.DisplayName=="Ice Block"?7:16)<=now))Retire(a);
        if(state.Frozen!=null && (now>=state.Thaw||!adds.Any(a=>a.DisplayName=="Ice Block"&&a.CurrentHealth>0))){
            var p=party.FirstOrDefault(a=>a.Id==state.Frozen);
            if(p!=null&&p.State==CombatParticipantState.Recovering&&p.ReadyAt==state.Thaw){p.ReadyAt=now;p.State=CombatParticipantState.Ready;Touch(p,now);}
            state.Frozen=null;changed=true;
        }
        if(!state.Melt&&boss.CurrentHealth<=boss.MaximumHealth*.18m){
            state.Melt=true;changed=true;
            AddEvent(session,"guardian_melt",boss.Id,null,"",new{displayName="Meltdown • the heart is exposed!"},now);
        }
        var cast=actions.FirstOrDefault(a=>a.Id==boss.CurrentActionId&&a.Status==CombatActionStatus.Committed);
        if(cast!=null && cast.ResolvesAt<=now){
            var victim=party.FirstOrDefault(p=>p.Id==cast.TargetParticipantId);
            using var json=JsonDocument.Parse(session.DifficultyProfileJson);
            var power=json.RootElement.GetProperty("guildPower").GetDecimal();
            var support=adds.Count(a=>a.DisplayName=="Little Snowman"&&a.CurrentHealth>0);
            void Strike(CombatParticipantEntity p,decimal fraction){
                var scale=IncomingDamageModifier(statuses,boss,p,actors,"magical_contact",now);
                var damage=AngelCombatPolicy.MechanicDamage(p.MaximumHealth,fraction*power*(1+support*.2m),scale);
                ApplyDamage(session,cast,boss,p,damage,CombatContactOutcome.Solid,"magical_contact",actors,attention,now);
            }
            switch(cast.AbilityId){
                case "enemy_frostlight_bloom":
                    ApplyHealing(session,cast.AbilityId,boss,boss,boss.MaximumHealth*.035m,actors,attention,now);break;
                case "enemy_frostlight_hooves":
                    if(party.Length>1&&victim!=null&&victim.State==CombatParticipantState.Ready){
                        state.Frozen=victim.Id;state.Thaw=now.AddSeconds(7);
                        victim.ReadyAt=state.Thaw;victim.State=CombatParticipantState.Recovering;Touch(victim,now);
                        Spawn("Ice Block","enemy.fairy.snow",.018m);
                    }else if(victim!=null)Strike(victim,.06m);
                    break;
                case "enemy_frostlight_chime":
                    if(support==0)for(int i=0;i<Math.Min(3,1+party.Length/5);i++)Spawn("Little Snowman","enemy.cactus.snow",.026m);
                    break;
                case "enemy_frostlight_blizzard":
                    foreach(var p in party)Strike(p,state.Melt?.14m:.10m);break;
                default: if(victim!=null)Strike(victim,party.Length==1?.095m:.21m);break;
            }
            cast.Status=CombatActionStatus.Resolved;cast.RecoveryEndsAt=cast.UpdatedAt=now;
            boss.CurrentActionId=null;boss.State=CombatParticipantState.Recovering;
            boss.ReadyAt=now.AddSeconds(state.Melt?1:3);
            AddEvent(session,"action_resolved",boss.Id,cast.TargetParticipantId,cast.AbilityId,new{actionId=cast.Id},now);changed=true;
        }else if(cast==null && boss.State==CombatParticipantState.Ready && now>=boss.ReadyAt){
            var index=state.Move++;
            var (key,title,seconds)=(index%6) switch{
                1=>("chime","Little Snowmen",3),
                2 when party.Length>1=>("hooves","Deep Freeze",3),
                3=>("blizzard","Winter's Wrath",4),
                5 when !state.Melt=>("bloom","Packing Snow",4),
                _=>("smash","Snowball Barrage",2)};
            var roll=CombatResolutionPolicy.DeterministicUnit(session.Id,index,"snowball");
            var target=party[Math.Min(party.Length-1,(int)(roll*party.Length))];
            var end=now.AddSeconds(seconds);
            var action=new CombatActionEntity{Id=Guid.NewGuid(),CombatSessionId=session.Id,ActorParticipantId=boss.Id,
                TargetParticipantId=target.Id,AbilityId="enemy_frostlight_"+key,ClientActionId=$"guardian:{Guid.NewGuid():N}",
                Status=CombatActionStatus.Committed,Sequence=await NextActionSequenceAsync(session.Id,ct),
                RequestedAt=now,CommittedAt=now,ResolvesAt=end,UpdatedAt=now};
            db.CombatActions.Add(action);actions.Add(action);boss.CurrentActionId=action.Id;boss.State=CombatParticipantState.Committed;
            boss.ReadyAt=end;changed=true;
            AddEvent(session,"action_committed",boss.Id,target.Id,action.AbilityId,new{actionId=action.Id,displayName=title},now);
        }
        if(changed){boss.ClassEngineStateJson=JsonSerializer.Serialize(state);Touch(boss,now);}
        return changed;
    }
}

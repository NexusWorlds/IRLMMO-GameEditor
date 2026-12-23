using System.Text.Json;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Core.Gameplay;

namespace IRLMMO.Infrastructure.Gameplay;

public sealed partial class CombatSessionService
{
    private static bool IsKragthorn(CombatSessionEntity session) => IsWorldBossCombat(session)
        && ReadStringProperty(session.DifficultyProfileJson,"worldBossKey")==Frostlight.Key;

    // The boss has no player class engine. Its own state is persisted with the combat frame.
    private sealed class WinterState
    {
        public DateTimeOffset Wave {get;set;}
        public DateTimeOffset Cast {get;set;}
        public DateTimeOffset FuryUntil {get;set;}
        public DateTimeOffset HealTick {get;set;}
        public DateTimeOffset SnowTick {get;set;}
        public int SnowLeft {get;set;}
        public int Move {get;set;}
        public int Escaped {get;set;}
        public int Kills {get;set;}
        public int Broken {get;set;}
        public int Wrath {get;set;}
        public bool Silence {get;set;}
        public bool Finale {get;set;}
        public bool FinaleDone {get;set;}
        public List<Guid> Herd {get;set;}=[];
        public static WinterState Read(CombatParticipantEntity p)=>JsonSerializer.Deserialize<WinterState>(p.ClassEngineStateJson)??new();
    }

    private async Task<bool> AdvanceFrostlight(CombatSessionEntity session,List<CombatParticipantEntity> actors,
        List<CombatActionEntity> actions,List<CombatStatusEffectEntity> statuses,List<CombatAttentionEntity> attention,
        Dictionary<string,AbilityDefinitionEntity> abilities, DateTimeOffset now,CancellationToken ct)
    {
        var boss=actors.Single(p=>p.Team=="enemies"&&p.CreatureSpawnId==session.EncounterId);
        var players=actors.Where(WorldBossFightPolicy.IsLivingFighter).ToArray();
        var s=WinterState.Read(boss);
        var phase=Frostlight.Phase(boss.CurrentHealth,boss.MaximumHealth);
        bool changed=false;
        if(s.Wave==default){
            s.Wave=session.StartedAt.AddSeconds(10);
            s.Cast=session.StartedAt.AddSeconds(2);
            changed=true;
        }
        var casting=actions.FirstOrDefault(a=>a.Id==boss.CurrentActionId&&a.Status==CombatActionStatus.Committed);
        if(boss.CurrentHealth<=0 || players.Length==0){
            foreach(var add in actors.Where(x=>Frostlight.Add(x)&&x.CurrentHealth>0))Retire(add);
            return changed;
        }
        bool Alive(string name)=>actors.Any(x=>Frostlight.Add(x)&&x.CurrentHealth>0&&x.DisplayName==name);
        foreach(var goat in actors.Where(p=>s.Herd.Contains(p.Id)).ToArray()){
            if(goat.CurrentHealth>0 && goat.JoinedAt.AddSeconds(18)>now)continue;
            CancelGoat(goat);
            s.Herd.Remove(goat.Id);
            changed=true;
            if(goat.CurrentHealth>0){
                Retire(goat);s.Escaped++;s.Wrath++;
                Announce("escaped",goat.DisplayName);
                continue;
            }
            s.Kills++;
            switch(goat.DisplayName){
                case "Frostbite": foreach(var f in players){f.CurrentShield+=Math.Round(f.MaximumHealth*.15m);Touch(f,now);}break;
                case "Hollyhorn": foreach(var f in players){f.CurrentHealth=Math.Min(f.MaximumHealth,f.CurrentHealth+Math.Round(f.MaximumHealth*.2m));Touch(f,now);}break;
                case "Cinderhoof": s.FuryUntil=now.AddSeconds(12);break;
                case "Twinkle": s.Silence=true;break;
            }
            Announce("freed",goat.DisplayName);
        }
        if(boss.CurrentHealth<=Math.Ceiling(boss.MaximumHealth*.05m) && !s.Finale){
            if(casting!=null)CombatRecoveryPolicy.Cancel(casting,"last_chime",now);
            foreach(var goat in actors.Where(p=>s.Herd.Contains(p.Id)))Retire(goat);
            s.Herd.Clear();s.SnowLeft=0;s.Finale=true;s.Wrath=0;
            foreach(var name in new[]{"Dawn Bell","Noon Bell","Dusk Bell"})Spawn(name,Frostlight.Bell,.014m);
            await Begin("chime","The Last Chime",10,null);
            return Save();
        }
        if(!s.Finale && now>=s.Wave && s.Herd.Count==0){
            int first=(int)(CombatResolutionPolicy.DeterministicUnit(session.Id,s.Wave.UtcTicks,"herd")*4)%4;
            int second=(first+1+(int)(CombatResolutionPolicy.DeterministicUnit(session.Id,s.Wave.UtcTicks,"partner")*3)%3)%4;
            // Same raid-size budget as Angel's orbs, independent of Angel's personal HP reductions.
            foreach(var index in new[]{first,second})s.Herd.Add(Spawn(Frostlight.Goats[index],Frostlight.Goat(index),.04m));
            s.Wave=now.AddSeconds(phase==3?25:35);s.HealTick=now.AddSeconds(2);
            Announce("herd","Call the Herd");
        }
        var haste=Alive("Cinderhoof");
        foreach(var goat in actors.Where(p=>s.Herd.Contains(p.Id)&&p.CurrentHealth>0))
            await AdvanceGoat(goat);
        if(s.SnowLeft>0 && now>=s.SnowTick){
            var pulse=new CombatActionEntity {Id=Guid.NewGuid(),ActorParticipantId=boss.Id,AbilityId="enemy_frostlight_blizzard"};
            Hit(pulse,.07m);s.SnowLeft--;s.SnowTick=s.SnowTick.AddSeconds(2);changed=true;
        }
        if(!players.Any(WorldBossFightPolicy.IsLivingFighter))return Save();
        if(casting!=null && casting.ResolvesAt<=now && Frostlight.Scripted(casting.AbilityId)){
            var fraction=1m+s.Wrath*.2m;s.Wrath=0;
            switch(casting.AbilityId){
                case "enemy_frostlight_smash": Hit(casting,.47m*fraction,true);break;
                case "enemy_frostlight_breath": Hit(casting,.26m*fraction);break;
                case "enemy_frostlight_hooves":
                    Hit(casting,.12m*fraction);
                    foreach(var f in players.Where(WorldBossFightPolicy.IsLivingFighter)){
                        var cd=ReadCooldowns(f.CooldownsJson);
                        foreach(var key in cd.Keys.Where(k=>cd[k]>now && k!=CombatTempoPolicy.GlobalCooldownKey).ToArray())
                            cd[key]=cd[key].AddSeconds(2);
                        f.CooldownsJson=JsonSerializer.Serialize(cd,JsonOptions);Touch(f,now);
                    }
                    break;
                case "enemy_frostlight_despair": Hit(casting,.45m*fraction);break;
                case "enemy_frostlight_shatter":Hit(casting,.22m*fraction);break;
                case "enemy_frostlight_blizzard":s.SnowLeft=4;s.SnowTick=now.AddSeconds(2);break;
                case "enemy_frostlight_chime":
                    var bells=actors.Where(p=>p.VisualAssetKey==Frostlight.Bell&&p.CurrentHealth>0).ToArray();
                    s.Broken=3-bells.Length;s.FinaleDone=true;
                    if(bells.Length>0)Hit(casting,Frostlight.Burst(bells.Length));
                    foreach(var bell in bells)Retire(bell);
                    if(s.Broken==3){s.FuryUntil=now.AddSeconds(8);s.Cast=s.FuryUntil;Announce("backfire","Stunned");}
                    break;
            }
            casting.Status=CombatActionStatus.Resolved;casting.UpdatedAt=now;casting.RecoveryEndsAt=now;
            boss.CurrentActionId=null;boss.State=CombatParticipantState.Ready;
            AddEvent(session,"action_resolved",boss.Id,casting.TargetParticipantId,casting.AbilityId,new{actionId=casting.Id},now);
            s.Cast=s.Cast>now?s.Cast:now.AddMilliseconds(haste?1000:1500);boss.ReadyAt=s.Cast;
            return Save();
        }
        if(casting==null && now>=s.Cast && boss.ReadyAt<=now && (!s.Finale||s.FinaleDone)){
            var move=s.Move++%(phase>=3?8:4);
            if(s.Silence && move%2==1){s.Silence=false;s.Cast=now.AddSeconds(4);Announce("silenced","Twinkle");}
            else if(move%2==0){
                var target=abilities.TryGetValue("enemy_basic_strike",out var basic)
                    ? ResolveEnemyTarget(boss,basic,actors,statuses,attention,session,now):null;
                await Begin("smash","Frosthorn Smash",haste?1:2,target??players.First(WorldBossFightPolicy.IsLivingFighter));
            }else if(move==1)await Begin("breath","Winter's Breath",3,null);
            else if(move==3 && phase<3)await Begin("hooves","Frozen Hooves",2,null);
            else if(move==3)await Begin("blizzard","Midnight Blizzard",3,null);
            else if(move==5)await Begin("shatter","Shatterfrost",3,null);
            else await Begin("despair","Bell of Despair",5,null);
        }
        return Save();

        bool Save(){
            if(changed){boss.ClassEngineStateJson=JsonSerializer.Serialize(s);Touch(boss,now);}
            return changed;
        }
        void Announce(string kind,string name){
            AddEvent(session,"frostlight_"+kind,boss.Id,null,"enemy_frostlight_"+kind,new{displayName=name},now);changed=true;
        }
        void Retire(CombatParticipantEntity p){
            CancelGoat(p);
            p.CurrentHealth=0;p.State=CombatParticipantState.Incapacitated;Touch(p,now);changed=true;
        }
        Guid Spawn(string name,string key,decimal fraction){
            var life=Math.Max(1m,Math.Round(boss.MaximumHealth*fraction));
            var p=new CombatParticipantEntity{Id=Guid.NewGuid(),CombatSessionId=session.Id,Team="enemies",ParticipantKind="creature",
                ClassId="enemy",DisplayName=name,VisualAssetKey=key,ActualLevel=boss.ActualLevel,EffectiveLevel=boss.EffectiveLevel,
                FormationLine=CombatFormationLine.Front,CurrentHealth=life,MaximumHealth=life,StatSnapshotJson=boss.StatSnapshotJson,
                State=CombatParticipantState.Ready,ReadyAt=now,JoinedAt=now,UpdatedAt=now,StateVersion=1};
            actors.Add(p);db.CombatParticipants.Add(p);changed=true;return p.Id;
        }
        void CancelGoat(CombatParticipantEntity goat){
            foreach(var action in actions.Where(a=>a.ActorParticipantId==goat.Id && a.Status==CombatActionStatus.Committed
                && Frostlight.Scripted(a.AbilityId)))
                CombatRecoveryPolicy.Cancel(action,"herd_departed",now);
            goat.CurrentActionId=null;
        }
        async Task AdvanceGoat(CombatParticipantEntity goat){
            if(goat.DisplayName=="Hollyhorn"){
                if(now<s.HealTick)return;
                ApplyHealing(session,"enemy_frostlight_bloom",goat,boss,boss.MaximumHealth*.005m,actors,attention,now);
                s.HealTick=now.AddSeconds(3);changed=true;
                return;
            }
            // Use existing telegraphs and committed actions. Never redirect a downed player's hit.
            var cast=actions.FirstOrDefault(a=>a.Id==goat.CurrentActionId && a.ActorParticipantId==goat.Id
                && a.Status==CombatActionStatus.Committed);
            if(cast!=null){
                if(cast.ResolvesAt>now)return;
                var single=cast.AbilityId=="enemy_frostlight_smash";
                var power = single ? .32m : cast.AbilityId == "enemy_frostlight_breath" ? .09m : .06m;
                Hit(cast,power,single,goat);
                cast.Status=CombatActionStatus.Resolved;cast.RecoveryEndsAt=cast.UpdatedAt=now;
                goat.CurrentActionId=null;goat.State=CombatParticipantState.Ready;
                goat.ReadyAt=now.AddSeconds(3);Touch(goat,now);
                AddEvent(session,"action_resolved",goat.Id,cast.TargetParticipantId,cast.AbilityId,new{actionId=cast.Id},now);
                changed=true;return;
            }
            if(goat.ReadyAt>now || goat.State!=CombatParticipantState.Ready)return;
            var (key,name,seconds)=goat.DisplayName switch{
                "Frostbite"=>("breath","Winter's Breath",3),
                "Cinderhoof"=>("smash","Frosthorn Smash",2),
                "Twinkle"=>("shatter","Shatterfrost",3),
                _=>throw new InvalidOperationException("Unknown Frostlight goat.")
            };
            if(now.AddSeconds(seconds)>=goat.JoinedAt.AddSeconds(18))return;
            CombatParticipantEntity? target=null;
            if(key=="smash"){
                var live=players.Where(WorldBossFightPolicy.IsLivingFighter).OrderBy(p=>p.Id).ToArray();
                if(live.Length==0)return;
                var roll=CombatResolutionPolicy.DeterministicUnit(session.Id,now.UtcTicks,"cinderhoof");
                target=live[Math.Min(live.Length-1,(int)(roll*live.Length))];
            }
            await Begin(key,name,seconds,target,goat);
        }
        async Task Begin(string key,string name,int seconds,CombatParticipantEntity? target,CombatParticipantEntity? caster=null){
            var source=caster??boss;
            var end=now.AddSeconds(seconds);
            var a=new CombatActionEntity{Id=Guid.NewGuid(),CombatSessionId=session.Id,ActorParticipantId=source.Id,
                TargetParticipantId=target?.Id,AbilityId="enemy_frostlight_"+key,ClientActionId=$"frost:{Guid.NewGuid():N}",
                Status=CombatActionStatus.Committed,Sequence=await NextActionSequenceAsync(session.Id,ct),
                RequestedAt=now,CommittedAt=now,ResolvesAt=end,UpdatedAt=now};
            db.CombatActions.Add(a);actions.Add(a);source.CurrentActionId=a.Id;source.State=CombatParticipantState.Committed;
            source.ReadyAt=end;if(source==boss)s.Cast=end;Touch(source,now);changed=true;
            AddEvent(session,"action_committed",source.Id,target?.Id,a.AbilityId,new{actionId=a.Id,displayName=name},now);
        }
        void Hit(CombatActionEntity a,decimal fraction,bool single=false,CombatParticipantEntity? caster=null){
            var source=caster??boss;
            foreach(var p in players.Where(p=>WorldBossFightPolicy.IsLivingFighter(p)&&(!single||p.Id==a.TargetParticipantId))){
                var type=single?"physical_contact":"magical_contact";
                var scale=IncomingDamageModifier(statuses,source,p,actors,type,now);
                var damage=AngelCombatPolicy.MechanicDamage(p.MaximumHealth,fraction,scale);
                if(source==boss && !single && Alive("Frostbite"))damage*=1.25m;
                if(a.AbilityId=="enemy_frostlight_shatter"&&p.CurrentShield<=0)damage*=1.7m;
                ApplyDamage(session,a,source,p,damage,CombatContactOutcome.Solid,type,actors,attention,now);
            }
        }
    }
}

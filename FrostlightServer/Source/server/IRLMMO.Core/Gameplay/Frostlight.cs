using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
namespace IRLMMO.Core.Gameplay;

public static class Frostlight
{
    public const string Key="kragthorn", Visual="enemy.boss.demon_goat", Idol="frostlight.idol",
        Currency="frostlight", Cage="world_boss_pet_cage_pip", Bell="enemy.frostlight.bell",
        Victory="frostlight_victory", Market="frostlight_market";
    public static readonly WorldBossRitual Ritual=new(Key,"The Heart of Frostlight",Idol,"Frostlight Idol",
        "Summon Kragthorn on open ground.",[]);
    public sealed record Calendar(bool Enabled,bool StaffOnly,DateTimeOffset? Start,DateTimeOffset? End)
    {
        public bool Open(DateTimeOffset now)=>Enabled&&(!Start.HasValue||now>=Start.Value)&&(!End.HasValue||now<End.Value);
    }
    // A missing publication is closed. Token rows are deliberately independent of this calendar.
    public static volatile Calendar Schedule=new(false,true,null,null);
    public static bool Active(DateTimeOffset now,bool staff=false){
        var season=Schedule;
        return season.Open(now)&&(!season.StaffOnly||staff);
    }
    public static bool Map(string id)=>id is "frostlight_bellrunner" or "frostlight_forest" or "frostlight_market_preview";
    public static long Credit(bool first)=>first?25:10;
    public static int Drops(bool upper)=>upper?2:1;
    public static int Phase(decimal health,decimal max)=>health*100<=max*5?4:health*100<=max*35?3:health*100<=max*70?2:1;
    public static readonly string[] Goats=["Frostbite","Hollyhorn","Cinderhoof","Twinkle"];
    public static string Goat(int index)=>"enemy.frostlight."+Goats[index].ToLowerInvariant();
    public static bool Add(CombatParticipantEntity actor)=>actor.Team=="enemies"&&actor.VisualAssetKey?.StartsWith("enemy.frostlight.",StringComparison.Ordinal)==true;
    public static bool Scripted(string? id)=>id?.StartsWith("enemy_frostlight_",StringComparison.Ordinal)==true;
    public static decimal Burst(int bells)=>Math.Clamp(bells,0,3)*.28m;
    public static CombatBattlefieldSnapshot Assign(CombatBattlefieldSnapshot board,IReadOnlyList<CombatParticipantEntity> actors)
    {
        var adds=actors.Where(p=>Add(p)&&p.CurrentHealth>0).OrderBy(p=>p.DisplayName,StringComparer.Ordinal).ToArray();
        if(adds.Length==0)return board;
        if(adds[0].VisualAssetKey==Bell){
            foreach(var (slot,label) in new[]{("enemy_top","Dawn Bell"),("enemy_middle","Noon Bell"),("enemy_bottom","Dusk Bell")})
                board=CombatEncounterMechanicPolicy.AssignParticipant(board,slot,adds.FirstOrDefault(p=>p.DisplayName==label)?.Id);
            return board;
        }
        board=CombatEncounterMechanicPolicy.AssignParticipant(board,CombatEncounterMechanicPolicy.EnemyTopSlotKey,adds[0].Id);
        return CombatEncounterMechanicPolicy.AssignParticipant(board,CombatEncounterMechanicPolicy.EnemyBottomSlotKey,adds.ElementAtOrDefault(1)?.Id);
    }
}

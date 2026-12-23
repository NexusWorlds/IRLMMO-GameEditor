using IRLMMO.Visuals;

namespace IRLMMO.GameEditor;

internal static class SeasonalLibrary
{
    static ActorEffect Fx(string type,string a,string b,int spread,int time,int size=110,int count=10,int height=12)=>
        new(type,a,0,height,size,100,94,count,false,Spread:spread,Lifetime:time,EndColor:b);
    internal static readonly Dictionary<string,ActorEffect> All=new(){
        ["Christmas / Snowfall"]=Fx("snow","#FFFDF1","#ABE9FF",240,175,167,18),
        ["Christmas / String lights"]=Fx("lights","#FA2438","#28FF7A",148,185,116,14) with{Second=Fx("sparkles","#FDDD56","#FFFCBC",204,78,92,7)},
        ["Christmas / Candy swirl"]=Fx("swirl","#FF1839","#FFF9F2",88,56) with{Second=Fx("orbit","#FFFFFC","#FF1336",127,79) with{Rotation=55}},
        ["Christmas / Golden stars"]=Fx("sparkles","#FFB51D","#FFF599",158,135,155),
        ["Valentine / Floating hearts"]=Fx("hearts","#F22660","#FFB4DB",125,147,135),
        ["Valentine / Pink sparkles"]=Fx("sparkles","#FF47BB","#FCB5DD",192,97),
        ["Valentine / Rose petals"]=Fx("leaves","#BD0E32","#FF5198",167,159,133),
        ["Valentine / Heart orbit"]=Fx("heartorbit","#FF4058","#FFBDCE",180,120) with{Second=Fx("orbit","#FFA0AB","#C81554",130,129)},
        ["Easter / Flower petals"]=Fx("leaves","#FE8FC4","#FFE247",232,175,112,16),
        ["Easter / Pastel sparkles"]=Fx("sparkles","#7FFBD5","#EEB4FF",185,108,142),
        ["Easter / Butterflies"]=Fx("butterflies","#FFBE55","#DD65FF",189,184,91,6) with{Second=Fx("sparkles","#FEFE8B","#90ECFC",210,107,84,5)},
        ["Easter / Rainbow trail"]=Fx("rainbow","#FF4B75","#29EFFF",121,90) with{Second=Fx("bubbles","#FFC931","#5DFF8A",152,111,84,7)},
        ["Halloween / Flying bats"]=Fx("bats","#1B0C36","#592779",235,153,140,8),
        ["Halloween / Ghostly mist"]=Fx("smoke","#B5F9ED","#765FAD",201,225,139,16,-20),
        ["Halloween / Soul flames"]=Fx("fire","#04D5A4","#7C29FF",133,148,107,16) with{CoreColor="#C9FFFB"},
        ["Halloween / Haunted aura"]=Fx("glow","#C935FC","#45FF7F",162,210,162) with{Behind=true,Second=Fx("smoke","#4FE0A1","#8418B9",162,192)}
    };
    internal static Dictionary<string,ActorEffect> ForActors(GearPresets presets){
        var result=new Dictionary<string,ActorEffect>(All);
        ActorEffect Clean(ActorEffect fx)=>fx with{AttackOnly=false,Curve=0,FireLength=null,
            Second=fx.Second==null || fx.Second.Kind=="trail"?null:Clean(fx.Second)};
        foreach(var (name,p) in presets.Load())if(p.Effect is {Kind:not "trail"} fx)result[name]=Clean(fx);
        return result;
    }
}

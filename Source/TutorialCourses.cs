using System.IO;
using System.Text.Json;

namespace IRLMMO.GameEditor;

// A local teaching replay of the committed practice lesson, not a game server.
internal record CourseMove(string Id,string Name,string Hint,int Damage,int Healing,bool Protects,int Cost);
internal record CourseStep(int Slot,string Text,bool Heavy);
internal record TutorialCourse(string Id,string Name,string Mentor,string Principle,CourseMove[] Moves,CourseStep[] Steps)
{
    internal static readonly TutorialCourse[] All=JsonSerializer.Deserialize<TutorialCourse[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TutorialCourses.json")),CombatLayout.Json)!;
    internal string Companion=>Id switch{"hunter"=>"wolf","necromancer"=>"skeleton","warlock"=>"bound demon",_=>""};
}
internal record LessonState(int Step,int Health=100,int Target=1000,int Max=1000,int Mana=100,int Stacks=0,string Pattern="",int Ticks=0,bool Shifted=false,bool Focused=false,int Grace=0,int Oath=0,string Feedback="Choose an action to begin.",int Round=0,int PledgeShield=0,int LastSlot=-1)
{
    internal bool Heavy(TutorialCourse c)=>Step<c.Steps.Length?c.Steps[Step].Heavy:Round%3==2;
    internal string Mechanic(TutorialCourse c)=>c.Id switch{
        "warrior"=>$"Edge {Stacks}/3 · "+(Stacks==3?"Perfect Edge":Pattern),"mage"=>"Weave · "+(Pattern==""?"No threads":Pattern.Replace("C","Cinder ").Replace("R","Rime "))+(Ticks>0?$" · Burn {Ticks}":""),
        "hunter" or "necromancer" or "warlock"=>$"{c.Companion} 100%  |  "+(Focused?"Focus Training Dummy":"Auto")+(PledgeShield>0?"  |  Ward":""),
        "bard"=>"Phrase: "+(Pattern==""?"choose opening":string.Join(" > ",Pattern.Select(n=>n=='1'?"Root":n=='3'?"Third":"Fifth"))),"dark_knight"=>$"Corruption {Stacks}/100",
        "chloromancer"=>$"Lifeweave: {(Max-Target)%6}/6  |  {6-(Max-Target)%6} to heal", "paladin"=>$"Oath {Oath}/3  |  SHIELD"+(Stacks>0?" · Opening":""),"priest"=>$"Grace {Grace}/3",
        _=>c.Companion!=""&&Focused?c.Companion+" · Focused":Ticks>0?$"Ongoing damage · {Ticks} ticks":"Ready"};
    internal string EnemyEffect(TutorialCourse c)=>c.Id switch{
        "hunter" when Stacks>0=>"ability_hunter_read_the_sign",
        "mage" when Ticks>0=>"ability_mage_draw_cinder",
        "necromancer" when Ticks>0=>"ability_art_dripping_curse",
        "chloromancer" when Ticks>0=>"ability_art_verdant_seed",_=>""};
    internal bool Condition(string condition,TutorialCourse c,CourseMove? m)=>condition switch{
        ""=>true,"mana"=>c.Moves.Any(x=>x.Cost>0),"focused"=>Focused,"two_cinders"=>Pattern=="CC","not_two_cinders"=>Pattern!="CC",
        "dot"=>Ticks>0,"opening"=>Stacks>0,"grace_full"=>Grace==3,"grace_not_full"=>Grace!=3,"oath_full"=>Oath==3,"oath_not_full"=>Oath!=3,
        "heavy"=>Heavy(c),"heavy_pet"=>Heavy(c)&&m?.Id=="warlock_lifepledge","heavy_player"=>Heavy(c)&&m?.Id!="warlock_lifepledge",_=>false};
    internal LessonState Act(TutorialCourse c,int slot){
        var m=c.Moves[slot];int damage=m.Damage+(Ticks>0?6:0),heal=m.Healing,stacks=Stacks,ticks=Math.Max(0,Ticks-1),grace=Grace,oath=Oath;
        var pattern=Pattern;bool shifted=Shifted,defended=m.Protects,focused=Focused;
        switch(c.Id){
            case "warrior" when slot is 0 or 1 or 2 or 5:var family=slot==1?"Guard":slot==2?"Command":"Strike";if(slot==0&&stacks==3){stacks=0;damage+=14;shifted=true;}else if(family!=pattern)stacks=Math.Min(3,stacks+1);pattern=family;break;
            case "hunter" or "paladin" when slot==0:stacks=1;break;
            case "hunter" or "paladin" when slot==1&&stacks>0:stacks=0;damage+=12;break;
            case "mage" when slot is 0 or 1:pattern=(pattern.Length==2?pattern[1..]:pattern)+(slot==0?"C":"R");break;
            case "mage" when slot==2:if(pattern.Length<2)return this;if(pattern=="CC"){damage+=18;ticks=3;}else if(pattern=="RR")defended=true;else{damage+=24;defended=true;}pattern="";break;
            case "mage" when slot==3&&pattern.Length>0:pattern=pattern[1..];break;
            case "mage" when slot==4:if(Ticks==0)return this;damage+=6*ticks;ticks=0;break;
            case "bard" when slot<3:pattern+="135"[slot];if(pattern.Length==3){if(pattern=="135"){defended=true;if(!shifted)damage+=16;}else if(pattern is "113" or "335" or "513"){if(shifted)heal=22;else damage+=16;}else if(pattern is "351" or "551")defended=true;pattern="";}break;
            case "bard" when slot==3:shifted=!shifted;pattern="";break;
            case "necromancer" or "chloromancer" when slot==0:ticks=3;break;
            case "warlock" when slot==3:shifted=true;break;
            case "warlock" when slot==4:heal=-10;break;
            case "dark_knight":stacks=Math.Clamp(stacks+(slot switch{0=>10,1=>14,2=>-8,3=>18,4=>-25,_=>0}),0,100);if(slot==3)shifted=true;break;
        }
        if(Shifted&&(c.Id is "dark_knight" or "warrior")&&damage>0){damage+=6;shifted=false;}
        if(m.Id is "hunter_pet_commands" or "necromancer_command_undead" or "warlock_command_demon")focused=true;
        if(c.Id=="priest"){if(slot is 0 or 1 or 5&&damage>0)grace=Math.Min(3,grace+1);if(slot==2&&Health<100)grace=grace==3?0:grace+1;}
        if(c.Id=="paladin"){if(slot is 0 or 1 or 5)oath=Math.Min(3,oath+(slot==5&&Stacks>0?2:1));if(slot is 2 or 3&&oath==3)oath=0;}
        bool guided=Step<c.Steps.Length;int target=Math.Max(guided?32:0,Target-damage),incoming=defended||target==0?0:Heavy(c)?24:Step==0?22:8;
        return this with{Step=guided?Step+1:Step,Health=Math.Max(1,Math.Min(100,Health+heal)-incoming),Target=target,Mana=Math.Min(100,Mana-m.Cost+(slot==5?32:12)),Stacks=stacks,Pattern=pattern,Ticks=ticks,Shifted=shifted,Focused=focused,Grace=grace,Oath=oath,Round=guided?0:Round+1,PledgeShield=m.Id=="warlock_lifepledge"?Math.Max(0,Health-Math.Max(1,Math.Min(100,Health+heal)-incoming))*14/10:0,LastSlot=slot,Feedback=$"{m.Name} · {damage} damage · {(incoming==0?"Defended":$"-{incoming} HP")}"};
    }
}
internal record LessonMoment(string Event,LessonState State,int Slot,string Instruction,string Label)
{
    internal CourseMove? Move(TutorialCourse c)=>Slot<0?null:c.Moves[Slot];
    internal bool Action=>TutorialWorkspace.ActionEvents.Contains(Event);
}
internal static class TutorialRoute
{
    internal static LessonState Start(TutorialCourse c,string mode){var initial=new LessonState(mode=="guided"?0:2);var end=initial;while(end.Step<c.Steps.Length)end=end.Act(c,c.Steps[end.Step].Slot);int max=1000-end.Target+36;return initial with{Target=max,Max=max};}
    internal static List<LessonMoment> Moments(TutorialCourse c,string mode){
        var s=Start(c,mode);var result=new List<LessonMoment>();
        void Add(string evt,int slot,string text,string label)=>result.Add(new(evt,s,slot,text,label));
        Add("intro",c.Steps[s.Step].Slot,"","Introduction");
        while(s.Step<c.Steps.Length){var step=c.Steps[s.Step];int slot=step.Slot;var move=c.Moves[slot];string label=move.Name;
            Add("before_action",slot,step.Text,label);if(step.Heavy)Add("heavy_warning",slot,step.Text,label+" · Heavy Tell");
            Add("required_action",slot,step.Text,label);
            if(slot==6)Add("tonic_target",slot,step.Text,"Drink potion");
            else if(move.Id is "hunter_pet_commands" or "necromancer_command_undead" or "warlock_command_demon")Add("companion_target",slot,step.Text,"Focus target");
            else if(move.Id is "priest_mend" or "priest_blessing_of_resolve" or "priest_faith_ward" or "chloromancer_green_mend" or "paladin_aegis_ward" or "paladin_blessing_of_courage" or "paladin_renewing_light" or "warrior_interpose")Add("ally_target",slot,step.Text,"Select ally");
            if(move.Id=="warlock_demons_tithe")Add("channeling",slot,step.Text,"Channeling");else if(s.Step==0)Add("first_cast",slot,step.Text,"First cast");
            bool first=s.Step==0;s=s.Act(c,slot);if(first)Add("after_first_move",slot,step.Text,"First result");
        }
        Add("free_finish",-1,"","Finish the fight");return result;
    }
}



namespace IRLMMO.GameEditor;

internal sealed partial class CombatFight
{
    internal int Meter;
    internal string Phrase="",Previous="";
    private bool harmony;
    private int lastAuto;
    internal int Cost(int slot)=>slot>=5 || Profile.Id=="dark_knight"?0:slot>=3?16:11;
    internal int Cooldown(int slot)=>slot switch{6=>200,5=>25,3 or 4=>145,_=>65};
    internal double Left(int slot)=>slot is >=0 and <8?Math.Max(0,Cooldowns[slot]-Tick)/20d:0;
    internal double Gcd=>Math.Max(0,Global-Tick)/20d;
    internal string Blocked(int slot)
    {
        if(!Running || !Me.Alive || RetreatAt>Tick)return "Unable to act";
        if(slot<0 || slot>7 || Moves[slot].Id=="")return "Empty slot";
        if(slot<6 && Global>Tick)return "Global cooldown";
        if(Left(slot)>0)return "Cooling down";
        if(Me.Mana<Cost(slot))return "Not enough mana";
        if(slot==6 && Potions==0)return "Out of potions";
        return Moves[slot].Id switch{
            "hunter_pet_commands" or "warlock_command_demon" or "necromancer_command_undead" or "warlock_lifepledge"
                when Pets[0] is not {Alive:true}=>"No active class pet",
            "priest_revive" when Team.All(u=>u.Alive)=>"Nobody to revive",
            "mage_knot_the_weave" when Meter<2=>"Draw two threads first",
            "hunter_take_the_gap" when Meter==0=>"Read the Sign first",
            _=>""
        };
    }
    private bool Support(int slot)=>Moves[slot].Id is "priest_mend" or "priest_revive" or "priest_blessing_of_resolve" or
        "chloromancer_green_mend" or "chloromancer_canopy_pulse" or "paladin_renewing_light" or "paladin_aegis_ward";
    private bool Interrupt(int slot)=>Moves[slot].Id is "hunter_trick_shot" or "warrior_break_step" or "dark_knight_sever";
    private void PlayAuto()
    {
        if(Tick<lastAuto+9 || Gcd>0)return;
        lastAuto=Tick;
        if(Me.Health<.32 && Blocked(6)==""){Use(6);return;}
        var weak=Team.MinBy(u=>u.Health)!;
        if(weak.Health<.58){
            int heal=Array.FindIndex(Moves,m=>m.Id is "priest_mend" or "chloromancer_green_mend" or "paladin_renewing_light");
            if(!weak.Alive)heal=Array.FindIndex(Moves,m=>m.Id=="priest_revive");
            if(heal>=0 && Blocked(heal)==""){Ally=weak.Index;Use(heal);return;}
        }
        if(Selected.CastEnd>Tick && !Eruption)
            for(int i=0;i<5;i++)if(Interrupt(i) && Blocked(i)==""){Use(i);return;}
        if(Profile.Id=="mage" && Meter==2 && Blocked(2)==""){Use(2);return;}
        if(Me.Health<.68 && Me.Shield==0 && Blocked(3)=="" && !Support(3)){Use(3);return;}
        for(int i=0;i<6;i++)if(!Support(i) && Blocked(i)==""){Use(i);return;}
    }
    internal void Use(int slot)
    {
        string why=Blocked(slot);
        if(why!=""){Note(why,Gold);return;}
        if(slot==7){
            if(ConfirmUntil>Tick){ConfirmUntil=0;RetreatAt=Tick+60;Note("Retreating in 3s",Gold);}
            else{ConfirmUntil=Tick+80;Note("Press Retreat again to confirm",Gold);}
            return;
        }
        ConfirmUntil=0;
        var move=Moves[slot];
        var ally=Team[Ally].Alive?Team[Ally]:Me;
        var target=Selected;
        Cooldowns[slot]=Tick+Cooldown(slot);
        if(slot==6){
            Potions--;Heal(Me,Me,440,"Potion");Me.Mana=Math.Min(100,Me.Mana+32);return;
        }
        Global=Tick+30;Me.Mana-=Cost(slot);
        LastAction=Me.Cast=move.Label;Me.CastIcon=move.Art;Me.CastLength=24;Me.CastEnd=Tick+Me.CastLength;
        int damage=slot==5?110:slot==2?255:184;
        if(Interrupt(slot) && target.CastEnd>Tick && target.Cast!="Eruption"){
            target.CastEnd=0;target.Next=Tick+47;Me.Interrupts++;
            Note(target.Name+" interrupted",Blue,target,"Interrupt",true);
        }
        switch(move.Id){
            case "priest_revive":
                var down=Team[Ally].Alive?Team.First(u=>!u.Alive):Team[Ally];
                down.HP=500;Me.Healing+=500;down.Next=Tick+20;
                Note(down.Name+" revived",Green,down,"Revived",true);damage=0;break;
            case "priest_mend":case "paladin_renewing_light":case "chloromancer_green_mend":
                Heal(Me,ally,Meter>=3?445:300,move.Label);damage=0;break;
            case "chloromancer_canopy_pulse":
                foreach(var u in Team.Where(u=>u.Alive))Heal(Me,u,165,"Canopy");
                damage=0;break;
            case "warrior_hold_the_line":case "warrior_iron_turn":case "mage_stillglass_ward":
            case "dark_knight_contain":case "necromancer_bone_ward":
                Ward(Me,Me,240,move.Label);damage=0;break;
            case "warrior_call_the_line":
                tauntUntil=Tick+140;Ward(Me,Me,150,"Guard");break;
            case "paladin_aegis_ward":case "priest_blessing_of_resolve":
                Ward(Me,ally,285,move.Label);damage=0;break;
            case "warlock_lifepledge":
                Me.HP=Math.Max(1,Me.HP-90);Ward(Me,Pets[0]!,175,"Pledge");damage=0;break;
            case "warlock_command_demon":case "hunter_pet_commands":case "necromancer_command_undead":
                ordersUntil=Tick+160;Hit(Pets[0]!,target,180,"Focus");damage=0;break;
            case "dark_knight_corrupting_strength":
                Ward(Me,Me,105,"Strength");damage=0;break;
            case "bard_shift_the_harmony":
                harmony=!harmony;Ward(Me,Me,90,"Harmony");damage=0;break;
            case "hunter_snareline":case "warlock_veinburn":case "mage_draw_cinder":
            case "necromancer_grave_chill":case "chloromancer_overgrowth":Mark(target);break;
            case "hunter_take_the_gap":case "mage_knot_the_weave":damage=350;break;
            case "warlock_demons_tithe":case "dark_knight_gloom_strike":Heal(Me,Me,80,"Drain");break;
        }
        if(damage>0)Hit(Me,target,damage,move.Label);
        UpdateClass(move.Id,move.Label,damage);
        Previous=move.Label;
        CheckEnd();
    }
    private void UpdateClass(string id,string label,int damage)
    {
        switch(Profile.Id){
            case "hunter":if(id=="hunter_read_the_sign")Meter=1;else if(id=="hunter_take_the_gap")Meter=0;break;
            case "priest":case "paladin":
                Meter=Meter>=3 && damage==0?0:Math.Min(3,Meter+1);break;
            case "dark_knight":Me.Mana=Math.Clamp(Me.Mana+(id=="dark_knight_contain"?-45:15),0,100);Meter=Me.Mana;break;
            case "warrior":Meter=(Meter+(label!=Previous?1:0))%4;break;
            case "chloromancer":
                if(damage>0)Meter+=2;
                if(Meter>=6){Meter=0;Heal(Me,Team.Where(u=>u.Alive).MinBy(u=>u.Health)!,170,"Lifeweave");}
                break;
            case "mage":case "bard":
                int size=Profile.Max;
                if(id=="mage_knot_the_weave"){Phrase="";Meter=0;}
                if(id is "mage_draw_cinder" or "mage_draw_rime" or "bard_root_note" or "bard_third_note" or "bard_fifth_note"){
                    if(Meter>=size){Phrase="";Meter=0;}
                    Phrase+=(Meter==0?"":" + ")+label;Meter++;
                    if(Meter==3 && harmony)Heal(Me,Me,130,"Harmony");
                }
                break;
        }
    }
    internal int Value=>Profile.Id switch{
        "necromancer" or "warlock"=>(int)Math.Round((Pets[0]?.Health??0)*100),
        "dark_knight"=>Me.Mana,_=>Meter};
    internal string Progress=>Profile.Meter+" "+Value+" / "+Profile.Max;
    internal string Mechanic=>Profile.Id switch{
        "hunter"=>Meter==1?"Opening":"Tracking",
        "mage" or "bard"=>Phrase==""?"Ready":Phrase,
        "necromancer" or "warlock"=>Pets[0] is {Alive:true} pet?pet.Name+" "+Value+"%":"No pet",
        _=>Value+" / "+Profile.Max};
    internal string Detail(string field)=>field switch{
        "companion"=>Pets[0] is {Alive:true} p?$"{p.Name} {p.Health:P0}":"No pet",
        "orders"=>ordersUntil>Tick?"Focus target":"Follow",
        "ally"=>Team[Ally].Name,"first"=>Phrase.Split(" + ")[0],"second"=>Meter>1?Phrase.Split(" + ")[1]:"—",
        "next"=>Meter>=3?"Resolve":new[]{"Root","Third","Fifth"}[Meter],
        "bardMode"=>harmony?"Harmonic":"Dissonant","lastResolvedFamily"=>Previous,
        "needed"=>(6-Meter).ToString(),"band"=>Me.Mana>=70?"Corrupted":"Stable",
        "revive"=>Team.Any(u=>!u.Alive)?"Ready":"—","bonus"=>Meter==2?"Weave ready":"—",
        "shield"=>"Equipped","verdict"=>Meter==3?"Ready":"Building",
        "fieldcraft" or "weave" or "phrase"=>Mechanic,
        "corruption" or "lifeweaveDamageRemainder" or "grace" or "oath" or "edge" or "edgeMarks"=>Value.ToString(),
        _=>"—"
    };
}

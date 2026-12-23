using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

// Offline examples. Identifiers follow the participant class engine, not a
// position in the class picker. A missing mechanic never becomes zero mana.
internal static class CombatData
{
    internal record Profile(string Id,string Name,string Meter,string Summary,int Value,int Max,
        params (string Key,string Title,string Sample)[] Details);
    internal static readonly Profile[] Classes=[
        new("hunter","Hunter","Fieldcraft","Opening",1,1,("fieldcraft","Fieldcraft","Opening"),("companion","Companion","Wolf · 84%"),("orders","Pet commands","Focus target")),
        new("bard","Bard","Phrase","Root → Third",2,3,("bardMode","Harmony","Dissonant"),("phrase","Phrase","Root → Third"),("next","Next note","Fifth"),("phraseTime","Phrase remaining","2.4s")),
        new("chloromancer","Chloromancer","Lifeweave","4/6 · 2 to heal",4,6,("lifeweaveDamageRemainder","Carried damage","4 / 6"),("needed","Damage to next heal","2")),
        new("dark_knight","Dark Knight","Corruption","64 / 100",64,100,("corruption","Corruption","64"),("band","Band","Corrupted"),("consumed","Consumed","No"),("tick","Next drain","—")),
        new("mage","Mage","Threads","Cinder + Rime · Pale Steam",2,2,("first","First thread","Cinder"),("second","Second thread","Rime"),("weave","Weave","Pale Steam"),("bonus","Weave effect","Damage + lower accuracy")),
        new("necromancer","Necromancer","Undead HP","Command Undead · 76%",76,100,("companion","Undead","Risen dead · 76%"),("orders","Command","Focus target"),("revive","Reanimate","Ready")),
        new("paladin","Paladin","Oath","2 / 3",2,3,("oath","Oath","2 / 3"),("shield","Shield equipped","Yes"),("exposure","Opening","4.2s"),("verdict","Verdict","Ready")),
        new("priest","Priest","Grace","2 / 3",2,3,("grace","Grace","2 / 3"),("ally","Healing target","Alden"),("revive","Revive","Ready")),
        new("warlock","Warlock","Demon HP","Bound demon · 68%",68,100,("companion","Bound demon","68%"),("orders","Demon command","Recall"),("channel","Channel","Dreadflow · 1.8s")),
        new("warrior","Warrior","Edge","Keen · 2 / 3",2,3,("edge","Edge","Keen"),("edgeMarks","Marks","2 / 3"),("lastResolvedFamily","Last family","Strike"),("equipment","Equipment","Shield"))
    ];
    internal static readonly Dictionary<string,string> Conditions=BuildConditions();
    private static Dictionary<string,string> BuildConditions()
    {
        var entries=new Dictionary<string,string>{
            [""]="No extra condition",["live"]="During combat",["low"]="My HP below 25%",["healthy"]="My HP at least 25%",
            ["buff"]="Buff active",["debuff"]="Debuff active",["staff"]="Staff only",["group"]="In a party",
            ["hasClassPet"]="My class pet present",["hasCosmetic"]="My non-combat pet present",
            ["single"]="Solo",["cast"]="Enemy casting",["stunned"]="Stunned (preview with Debuffs)",["shield"]="Shield active"};
        foreach(var c in Classes)entries["class."+c.Id]=c.Name+" only";
        for(int i=0;i<8;i++){
            entries[$"ready.{i}"]=CombatBindings.Slots[i]+" · Ready";
            if(i<7)entries[$"cooling.{i}"]=CombatBindings.Slots[i]+" · Cooling down";
        }
        return entries;
    }
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind)
    {
        bool meter=kind=="Meter";
        if(kind=="Text" || meter)
        {
            if(!meter){
                yield return new("class.name","Class · Name","{value}");
                yield return new("class.resourceName","Class · Resource name","{value}");
                yield return new("class.engine","Class · Mechanic summary","{value}");
            }
            yield return new("class.progress","Class · Active mechanic","{value}");
            yield return new("class.resource","Class · Mana or corruption","{value}");
            foreach(var c in Classes)
            {
                yield return new("class."+c.Id+".progress",c.Name+" · "+c.Meter,"{value}");
                if(!meter)foreach(var (key,title,_) in c.Details)yield return new("class."+c.Id+"."+key,c.Name+" · "+title+" detail","{value}");
            }
            for(int i=0;i<8;i++){
                if(i<7)yield return new("action."+i+".remaining",CombatBindings.Slots[i]+" · Timer","{value}");
                yield return new("action."+i+".available",CombatBindings.Slots[i]+" · Availability","{value}");
            }
            yield return new("global.remaining","Global cooldown","{value}");
        }
        foreach(string side in new[]{"self","target"})
        foreach(string effect in new[]{"buff","debuff"}){
            string title=(side=="self"?"Me":"Target")+" · "+(effect=="buff"?"Buff":"Debuff");
            string id="effect."+side+"."+effect;
            if(kind=="Text"){
                yield return new(id+".name",title+" · Name","{value}");
                yield return new(id+".stacks",title+" · Stacks","{value}");
            }
            if(kind=="Image")yield return new(id+".icon",title+" · Icon");
            if(kind is "Text" or "Meter")yield return new(id+".time",title+" · Remaining","{value}");
        }
    }
}

internal sealed partial class CombatCanvas
{
    internal readonly HashSet<string> OpenMenus=[];
    internal double Elapsed;
    internal readonly Dictionary<int,double> NextReady=[];
    private CombatData.Profile Class=>CombatData.Classes[Preview.ClassIndex];
    internal bool Live=>Preview.State is "Casting" or "Fighting" or "Boss" or "Training";
    internal double SecondsLeft(int slot)
    {
        if(Fight!=null)return Fight.Left(slot);
        if(slot<0 || slot==7 || Preview.Ready || Preview.Training)return 0;
        if(NextReady.TryGetValue(slot,out var end))return Math.Max(0,end-Elapsed);
        return slot==1?Math.Max(0,3.2-Elapsed):0;
    }
    internal double GlobalLeft=>Fight?.Gcd??(Preview.Ready?0:Math.Max(0,GlobalEnd-Elapsed));
    internal double GlobalEnd;
    internal bool CanUse(int slot)=>Fight!=null?Fight.Blocked(slot)=="":Live && slot is >=0 and <8 && Equipped(slot).Id!="" && SecondsLeft(slot)<=0 && (slot>=6 || GlobalLeft<=0);
    internal bool ConditionMet(string key)
    {
        if(key.StartsWith("class."))return key=="class."+Class.Id;
        if(key.StartsWith("ready."))return CanUse(key[^1]-'0');
        if(key.StartsWith("cooling."))return SecondsLeft(key[^1]-'0')>0;
        return key switch{
            ""=>true,"live"=>Live,"low"=>Preview.Low,"healthy"=>!Preview.Low,"staff"=>Preview.Staff,
            "hasClassPet"=>PetFor("self.classPet.sprite",0)!=null,"hasCosmetic"=>Preview.Cosmetic>0,
            "single"=>Preview.Party==1,"group"=>Preview.Party>1,"cast"=>Fight!=null?Fight.Running && Fight.Caster!=null:Preview.Shows("Casting",0),
            "stunned"=>Live && Preview.Debuffs,"shield"=>Fight!=null?Fight.Me.Shield>0:Preview.Buffs,"buff"=>Preview.Buffs,"debuff"=>Preview.Debuffs,_=>false};
    }
    private bool ClassAndEffectVisible(LayoutPart p)
    {
        if(!ConditionMet(p.Condition) || (Clean && p.Menu && !OpenMenus.Contains(p.Id)))return false;
        var key=p.Binding;
        if(key.StartsWith("class.") && key.Count(c=>c=='.')>=2 && !key.StartsWith("class."+Class.Id+"."))return false;
        if(Fight is {} f && key.StartsWith("effect.")){
            var unit=key.StartsWith("effect.self.")?f.Me:f.Selected;
            return (key.Contains(".debuff.")?unit.Curse:unit.Blessing)>f.Tick;
        }
        if(key.StartsWith("effect."))return key.Contains(".debuff.")?Preview.Debuffs:Preview.Buffs;
        return true;
    }
    internal (double Ratio,string Label)? Data(string key)
    {
        string Time(double seconds)=>seconds>0?seconds.ToString("0.0",CultureInfo.InvariantCulture)+"s":"Ready";
        if(Fight!=null && FightValue(key) is {} value)return value;
        var cls=Class;
        if(key=="class.name")return (1,cls.Name);
        if(key=="class.resourceName")return (1,cls.Id=="dark_knight"?"Corruption":"Mana");
        if(key=="class.resource")return (.64,cls.Id=="dark_knight"?"64 / 100":"640 / 1000");
        if(key=="class.engine")return (1,cls.Meter+" · "+cls.Summary);
        if(key=="party.classMechanic")return (1,cls.Id=="hunter"?cls.Summary:cls.Meter+" "+cls.Value+"/"+cls.Max);
        if(key.StartsWith("class.")){
            if(key.EndsWith(".progress"))return ((double)cls.Value/cls.Max,cls.Meter+"  "+cls.Value+" / "+cls.Max);
            foreach(var field in cls.Details)if(key.EndsWith("."+field.Key))return (1,field.Sample);
        }
        if(key.StartsWith("effect.")){
            bool harmful=key.Contains(".debuff."),target=key.StartsWith("effect.target.");
            var duration=harmful?8:12;
            double remaining=duration-(Elapsed+(target?2:0))%duration;
            return (remaining/duration,key.Split('.')[^1] switch{
                "name"=>harmful?(target?"Wither":"Burn"):(target?"Ward":"Blessing of Resolve"),
                "stacks"=>harmful?"×2":"×1",_=>Time(remaining)});
        }
        if(key=="global.remaining")return (Math.Clamp(GlobalLeft/1.5,0,1),Time(GlobalLeft));
        int slot=CombatBindings.Slot(key);
        if(slot>=0){
            if(Equipped(slot).Id=="")return (0,"Empty");
            if(key.EndsWith(".remaining"))return (SecondsLeft(slot)/(Fight!=null?Fight.Cooldown(slot)/20d:4),Time(SecondsLeft(slot)));
            if(key.EndsWith(".available"))return (CanUse(slot)?1:0,CanUse(slot)?"Ready":Live?"Unavailable":"Fight over");
        }
        return null;
    }
    internal void ResetAnimation()
    {
        Elapsed=0;GlobalEnd=0;NextReady.Clear();
    }
    internal bool ToggleMenu(LayoutPart control)
    {
        if(!Clean || control.MenuAction=="" || !CombatLayout.Walk(Roots).Any(p=>p.Menu && p.Id==control.MenuTarget))return false;
        if(control.MenuAction=="Close" || control.MenuAction=="Toggle" && OpenMenus.Contains(control.MenuTarget))
            OpenMenus.Remove(control.MenuTarget);
        else OpenMenus.Add(control.MenuTarget);
        Compose();return true;
    }

    // Mirrors the three combatStage lanes. These are sample events only.
    private void PaintFeedback(DrawingContext dc)
    {
        if(!Feedback.Enabled || !Preview.Animate || !Live || VisibleParts.FirstOrDefault(v=>v.Part.Id=="stage") is not {} stage)return;
        var b=stage.Box;
        dc.PushClip(new RectangleGeometry(b));
        (string Text,string Ink,bool Enemy,bool Crit)[] events=[
            ("−248","#FF7065",true,false),("+186","#75EE9A",false,false),("−612!","#FFDC58",true,true),
            ("Shield +95","#73DAFF",false,false),("Dodge","#73DAFF",true,false),("−122","#FF9471",false,false)];
        for(int i=0;i<events.Length;i++)
        {
            var evt=events[i];
            double t=(Elapsed*Feedback.Speed+events.Length*.82-i*.82)%(events.Length*.82)/(evt.Crit?1.25:1.05);
            if(t>=1)continue;
            int lane=i%3;
            var center=NumberCenter(b,evt.Enemy,false,lane,t,0);
            double x=center.X;
            var f=new FormattedText(evt.Text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI Bold"),(evt.Crit?Feedback.CriticalSize:Feedback.Size)*Preview.FontScale,Brush("#000000"),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double y=center.Y-f.Height/2;
            dc.PushOpacity(Math.Min(1,t*7)*Math.Min(1,(1-t)*6));
            dc.DrawText(f,new Point(x-f.Width/2+1,y+1));
            f.SetForegroundBrush(Brush(i switch{0=>Feedback.Damage,1=>Feedback.Healing,2=>Feedback.Critical,5=>Feedback.Incoming,_=>Feedback.Shield}));dc.DrawText(f,new Point(x-f.Width/2,y));
            dc.Pop();
        }
        dc.Pop();
    }
}

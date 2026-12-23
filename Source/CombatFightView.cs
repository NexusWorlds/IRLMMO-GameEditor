using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    internal CombatFight? Fight;
    internal bool ScrollNumbers=true;
    internal void SyncFight()
    {
        if(Fight is not {} f)return;
        Elapsed=f.Tick/20d;
        string state=f.Scene=="Retreated"?"Defeat":f.Running?f.Boss?"Boss":f.Caster!=null?"Casting":"Fighting":f.Scene;
        if(state!=Preview.State && !f.Running){OpenMenus.Clear();ResetScroll();}
        Preview=Preview with{State=state,Low=f.Me.Health<.25,Seconds=f.Countdown,Ready=false,Animate=true,
            Buffs=f.Me.Blessing>f.Tick,Debuffs=f.Selected.Curse>f.Tick};
        Compose();
    }
    private CombatFight.Unit? BoundUnit(Instance v)
    {
        if(Fight is not {} f)return null;
        var (party,i)=Actor(v);
        if(v.Part.Binding.Contains(".classPet."))return f.Pets.ElementAtOrDefault(i);
        return (party?f.Team:f.Foes).ElementAtOrDefault(i);
    }
    private bool VisibleInFight(LayoutPart p,int index)
    {
        var f=Fight!;
        if(p.Binding=="enemy.selected")return f.Running && f.Target==index;
        if(p.Binding=="encounter.mechanic")return f.Running && f.Eruption;
        if(p.Binding is "party.effects" or "enemy.effects" or "party.classPet.shield"){
            var u=p.Binding switch{"party.effects"=>f.Team.ElementAtOrDefault(index),"enemy.effects"=>f.Foes.ElementAtOrDefault(index),_=>f.Pets.ElementAtOrDefault(index)};
            if(u==null || !u.Alive || (p.Binding.EndsWith(".shield")?u.Shield==0:u.Blessing<=f.Tick && u.Curse<=f.Tick))return false;
            if(p.When=="Buffs")return true;
        }
        if(p.When=="Casting"){
            if(!f.Running)return false;
            if(p.Binding=="party.cast")return f.Team.ElementAtOrDefault(index)?.CastEnd>f.Tick;
            if(p.Binding=="enemy.cast")return f.Foes.ElementAtOrDefault(index)?.CastEnd>f.Tick;
            return f.Caster!=null;
        }
        if(p.Binding.StartsWith("report.fighters.") && p.Binding.Split('.') is [_,_,var s] && int.TryParse(s,out int n))
            return f.ReportUnit(n)!=null;
        return Preview.Shows(p.When,index);
    }
    private (double Ratio,string Label)? FightValue(string key)
    {
        var f=Fight!;
        double progress=(double)f.Value/f.Profile.Max;
        if(key=="class.engine")return (progress,f.Profile.Meter+" · "+f.Mechanic);
        if(key=="party.classMechanic")return (progress,f.Mechanic);
        if(key=="class.resource")return (f.Me.Mana/100d,f.Me.Mana+" / 100");
        if(key.StartsWith("class.") && key.EndsWith(".progress"))return (progress,f.Progress);
        if(key.StartsWith("class.") && key.Split('.') is [_,_,var field])return (progress,f.Detail(field));
        if(key.StartsWith("effect.")){
            var u=key.StartsWith("effect.self.")?f.Me:f.Selected;
            bool bad=key.Contains(".debuff.");
            int left=Math.Max(0,(bad?u.Curse:u.Blessing)-f.Tick);
            return (Math.Min(1,left/(bad?160d:200d)),key.Split('.')[^1] switch{
                "name"=>bad?"Burn":u.Effect,"stacks"=>"×"+(bad?u.Stack:1),_=>$"{left/20d:0.0}s"});
        }
        if(key=="cast.progress")return (f.Caster is {} c?1-(c.CastEnd-f.Tick)/(double)c.CastLength:0,"");
        return null;
    }
    private string? FightCaption(Instance v)
    {
        var f=Fight!;string key=v.Part.Binding;
        var cast=f.Caster;var actor=BoundUnit(v);
        if(key.StartsWith("report.") || key.StartsWith("honor.") || key.StartsWith("loot.summary."))return f.ReportText(key);
        if(key=="stage.status"){
            if(!f.Running)return f.Scene+"  ·  "+f.TimeStamp;
            if(f.RetreatAt>f.Tick)return $"Retreating · {(f.RetreatAt-f.Tick)/20d:0.0}s";
            if(f.ConfirmUntil>f.Tick)return "Press Retreat again to confirm";
            if(!f.Me.Alive)return "Down · Watching the party";
            return f.Gcd>0?$"{f.LastAction}  ·  {f.Gcd:0.0}s":$"Ready  ·  {f.Selected.Name}";
        }
        if(key=="party.classMechanic" && v.Index!=0)return actor?.Alive==true?actor.Mana+" / 100":"Down";
        if(key is "party.cast" or "enemy.cast")return actor?.Cast;
        if(key=="enemy.focus.name" && actor!=null)return f.Team[actor.Focus].Name;
        if(key=="cast.name")return cast?.Name+"  ·  "+cast?.Cast;
        if(key=="cast.hint" && cast!=null)return "Target  ·  "+(cast.Cast=="Eruption"?"Party":cast.Focus==0?"You":f.Team[cast.Focus].Name);
        if(key=="cast.remaining" && cast!=null)return $"{(cast.CastEnd-f.Tick)/20d:0.0}s";
        if(key=="raid.deadline")return f.Tick>=1800?"ENRAGED":"ENRAGE  "+CombatFight.Stamp(1800-f.Tick);
        if(key=="victory.bossName")return f.Foes[0].Name;
        if(key=="victory.participants")return string.Join("\n",f.Team.Select(a=>a.Name));
        if(key=="loot.score")return f.Roll.ToString();
        if(key=="server.rewards" && f.Scene=="Retreated")return "RETREATED\nYou left the practice fight.";
        if(v.Part.Id=="post_notice")return "Simulated rewards only. No changes to your character.";
        return null;
    }
    private void FightFeedback(DrawingContext dc)
    {
        var f=Fight!;
        if(!ScrollNumbers || !Feedback.Enabled || !f.Running)return;
        var stage=VisibleParts.FirstOrDefault(v=>v.Part.Id=="stage" || v.Part.Binding=="CombatActorLayoutPolicy")?.Box??new Rect(0,0,Width,Height);
        dc.PushClip(new RectangleGeometry(stage));
        foreach(var e in f.Floating.AsEnumerable().Reverse()){
            var unit=e.Victim!;
            string binding=unit.Pet?"party.classPet.sprite":unit.Foe?"enemy.visual":"party.appearance";
            var actor=VisibleParts.FirstOrDefault(v=>v.Part.Binding==binding && v.Index==unit.Index)
                ??VisibleParts.FirstOrDefault(v=>v.Part.Repeat==(unit.Foe?"enemy":"party") && v.Index==unit.Index);
            if(actor==null)continue;
            double t=(f.Tick-e.At)*Feedback.Speed/(e.Big?25d:21d);
            var text=new FormattedText(e.Float,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Bold"),
                (e.Big?Feedback.CriticalSize:Feedback.Size)*Preview.FontScale,Brush("#101318"),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var center=NumberCenter(stage,unit.Foe,unit.Pet,e.Lane,t,unit.Index);
            double x=center.X-text.Width/2,y=center.Y-text.Height/2;
            var r=new Rect(x,y,text.Width+3,text.Height+1);
            dc.PushOpacity(Math.Min(1,t*8)*Math.Clamp((1-t)*6,0,1));
            dc.DrawText(text,new Point(x+1,r.Y+1));dc.DrawText(text,new Point(x-1,r.Y-1));
            string ink=e.Big?Feedback.Critical:e.Color switch{
                CombatFight.Green=>Feedback.Healing,CombatFight.Blue=>Feedback.Shield,CombatFight.Red=>Feedback.Incoming,_=>Feedback.Damage};
            text.SetForegroundBrush(Brush(ink));dc.DrawText(text,new Point(x,r.Y));dc.Pop();
        }
        dc.Pop();
    }
    private void FightOverlay(DrawingContext dc,Instance v)
    {
        var f=Fight!;if(!f.Running)return;
        int slot=CombatBindings.Slot(v.Part.Binding);
        if(slot>=0 && v.Part.Binding=="action."+slot && v.Part.MenuAction=="" && v.Part.Kind=="Panel"){
            double left=f.Left(slot);
            if(left<=0)return;
            if(VisibleParts.Any(child=>child.Container==v && child.Part.Binding.EndsWith(".cooldown")))return;
            var b=v.Box;
            if(v.Style==null)dc.DrawRoundedRectangle(Brush("#AD070E13"),null,b,v.Part.Radius,v.Part.Radius);
            var timer=new FormattedText(left.ToString("0.0",CultureInfo.InvariantCulture),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI Bold"),Math.Min(15,b.Width*.32),Brush("#FFFFFF"),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(timer,new Point(b.Left+(b.Width-timer.Width)/2,b.Top+(b.Height-timer.Height)/2));
        }
        if(v.Style==null && v.Part.Binding=="party.participant" && f.Ally==v.Index && f.Team.Length>1)
            dc.DrawRoundedRectangle(null,new Pen(Brush("#8FF5DA"),1.6),v.Box,v.Part.Radius,v.Part.Radius);
    }
}

internal sealed partial class CombatFight
{
    internal Unit? ReportUnit(int n)=>n<0?null:n<2?Team.ElementAtOrDefault(n):Foes.ElementAtOrDefault(n-2);
    internal string? ReportText(string key)
    {
        string Top(Func<Unit,int> score)=>Team.Max(score)==0?"—":Team.MaxBy(score)!.Name;
        if(key.StartsWith("report.fighters.") && key.Split('.') is [_,_,var id,var field] && int.TryParse(id,out int n) && ReportUnit(n) is {} u){
            double seconds=Math.Max(.05,Seconds);
            return field switch{
                "name"=>u.Name,"kind"=>u.Foe?u.Index==0?"Boss":"Minion":u.Index==0?Profile.Name:"Assistant",
                "damage"=>$"{u.Damage/seconds:0} DPS · {u.Damage} damage","healing"=>$"{u.Healing/seconds:0} HPS · {u.Healing} healing",
                "shields"=>$"Shield granted {u.Granted} · Absorbed {u.Absorbed}","defense"=>$"Damage taken {u.Taken} · Interrupts {u.Interrupts}",
                "peak"=>$"Biggest hit {u.Peak} · Overhealing {u.Overheal}","absorption"=>$"Damage absorbed by targets {u.Blocked}",_=>null};
        }
        if(key.StartsWith("loot.summary.") && int.TryParse(key.Split('.')[^1],out int line) && line is >=2 and <=4)
            return Team.ElementAtOrDefault(line-2) is {} a?a.Name+"  ·  "+(Score(a.Index)==0?"Passed":Score(a.Index).ToString()):"";
        return key switch{
            "report.boss"=>Foes[0].Name,"report.duration"=>TimeStamp+" fight · Full encounter rates",
            "honor.damage.names"=>Top(a=>a.Damage),"honor.healer.names"=>Top(a=>a.Healing),
            "honor.taken.names"=>Top(a=>a.Taken),"honor.interrupts.names"=>Top(a=>a.Interrupts),
            "loot.summary.5"=>"Winner  ·  "+Winner,"loot.summary.7"=>"+1,240 "+Profile.Name+" XP",
            "loot.summary.9"=>Winner==Me.Name?"Loot  ·  Graveiron Sword × 1":"No personal drop",_=>null};
    }
}

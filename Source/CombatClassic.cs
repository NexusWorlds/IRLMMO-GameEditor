using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    // The same stock frames are packed in Android. Position edits remain offsets
    // from the visible rows, so hiding shields cannot leave a hole above a cast.
    private static readonly Dictionary<string,LayoutPart> Classic =
        JsonSerializer.Deserialize<LayoutPart[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Combat.actor-defaults.json")),CombatLayout.Json)!
            .ToDictionary(v=>v.Id);
    private bool Shield(bool party,int index)=>Fight is {} f ?
        (party?f.Team:f.Foes).ElementAtOrDefault(index)?.Shield>0 : !Preview.Training && Preview.Buffs;
    private bool Resource(int index)=>TutorialCourse is {} c ? c.Moves.Any(m=>m.Cost>0)||c.Id=="dark_knight" : !Preview.Training && (Fight!=null || index>0 || Class.Id is "mage" or "priest" or "warlock" or "necromancer" or "chloromancer" or "dark_knight");
    private bool Casting(bool party,int index)=>Fight is {} f ? f.Running && (party?f.Team:f.Foes).ElementAtOrDefault(index)?.CastEnd>f.Tick :
        Preview.Training?(!party || TutorialEvent is "first_cast" or "channeling"):Preview.Shows("Casting",index);
    private bool ActorVisible(LayoutPart part,int index)=>part.Id switch{
        "partyShield"=>Shield(true,index),"enemyShield"=>Shield(false,index),
        "partyEnergy"=>Resource(index),"enemyEnergy"=>!Preview.Training && part.Binding!="enemy.resource",
        "partyCast"=>Casting(true,index),"enemyCast"=>Casting(false,index),
        "partyCosmetic" or "focusName" or "now"=>!Preview.Training,
        "classBadge"=>index==0 && (Class.Id is "paladin" or "priest" || !Preview.Training&&Class.Id=="warrior"),
        "engine" when TutorialState!=null=>Class.Id is not ("paladin" or "priest"),
        "partyBuff" when TutorialState!=null=>false,
        "enemyBuff" when TutorialState is {} s && TutorialCourse is {} c=>s.EnemyEffect(c)!="",
        "partyPetShield" when TutorialState is {} s=>s.PledgeShield>0,
        _=>true
    };

    private void ActorFrame(LayoutPart p,int i,string band,ref Rect parent,ref Rect box,Instance? container)
    {
        if(Preview.Training && p.Id=="network"){box=new(parent.Right-76,parent.Top,76,18);return;}
        if(p.Id is "hint" or "attack" && parent.Width<355 && p.X==0){
            box.X=parent.X+35;box.Width=Math.Max(1,parent.Width-76);return;
        }
        if(container==null || container.Side=="")return;
        var row=container;
        while(row.Container!=null && row.Part.Repeat=="")row=row.Container;
        bool player=row.Side=="party";
        var area=row.Box;
        bool compact=player?area.Width<=140 || area.Height<150:area.Height<160;
        bool tiny=area.Height<134;
        bool stacked=area.Height<84;
        double name=compact && (!player || tiny)?15:19;
        double secondary=area.Height<96?4:7;
        double hpTop=name+(player?2:3), end=hpTop+12;
        double energy=end+(Shield(player,i)?secondary:0);
        double cast=energy+(player && Resource(i)?secondary:0);
        double bottom=cast+(Casting(player,i)?17:0)+(player?0:3);
        var frame=p.Frame(band);
        // The fixed template remains editable. Apply the same live stack offset
        // to the drag parent so moving an element by 1 dp stays a 1 dp edit.
        bool baseline=Classic.TryGetValue(p.Id,out var stock);
        if(baseline && frame!=stock!.BaseFrame && p.Id is not ("partyCast" or "enemyCast" or "partyEnergy"))return;
        double dy=0;
        switch(p.Id){
            case "partyCard":case "enemyCard":
                box.Height=bottom;
                if(compact){
                    box.Width=Math.Max(12,Math.Min(player?122:156,area.Width-(player?0:62)));
                    box.X=area.Right-box.Width-(player?0:18);box.Y=area.Top+(player?1:2);
                }
                break;
            case "partyName":case "enemyName":box.Height=name;break;
            case "partyHp":case "enemyHp":dy=hpTop-stock!.Y;break;
            case "partyShield":case "enemyShield":dy=end+(secondary==7?1:0)-stock!.Y;box.Height=secondary==7?6:4;break;
            case "partyEnergy":dy=energy+(secondary==7?1:0)-stock!.Y;box.Height=secondary==7?6:4;break;
            case "partyCast":case "enemyCast":dy=cast-stock!.Y;break;
            case "enemyActor" when compact || area.Height<196:
                double size=Math.Max(12,Math.Min(compact?104:126,area.Height-bottom-4));
                box=new(area.X+(area.Width-size)/2,area.Bottom-size,size,size);break;
            case "partyActor":
                double head=area.Top+(compact?1:18)+bottom+2;
                if(compact)box.X+=4;
                if(box.Top<head && !stacked){
                    box.Height=Math.Max(16,Math.Min(box.Height,area.Bottom-head-(tiny?0:8)));
                    box.Y=area.Bottom-box.Height-(tiny?0:8);
                }
                break;
            case "partyBuff" when p.X==0 && p.Y==0:
                box.Y=Math.Min(area.Bottom-box.Height,area.Top+(compact?1:18)+bottom+2);break;
            case "enemyBuff" when TutorialState!=null:
                box=new Rect(Math.Max(area.Left,area.Right-30),area.Top+2,28,28);break;
            case "partyClassPet":
                var foot=area.Bottom-(tiny?0:compact?18:area.Height<170?10:30);
                var limit=area.Top+(compact?1:18)+bottom+1;
                box.Height=Math.Max(1,Math.Min(box.Height,foot-limit));
                box.Y=foot-box.Height;
                if(!compact && area.Width>=164)box.X+=5;
                break;
            case "partyPetSprite":box.Height=Math.Max(1,Math.Min(box.Height,parent.Height-(tiny?19:25)));box.Y=parent.Bottom-(tiny?19:25)-box.Height;break;
            case "partyPetName" when tiny:box.Y+=3;box.Height=11;break;
            case "partyCosmetic" when compact:
                double width=Math.Max(1,Math.Min(34,area.Height-bottom-2));
                box=new(area.Left,area.Bottom-width-(tiny?0:14),width,width);break;
            case "focus" when compact: box=new(area.Left+5,area.Bottom-37,34,34);break;
            case "focus" when area.Width<170:box.X=area.Left+1;break;
            case "focusFace" when parent.Width==34:box.Width=box.Height=26;break;
            case "focusName" when parent.Width==34:box.Width=44;box.Y=parent.Y-10;break;
            case "target" when compact || area.Width<190:box.X=area.Left+7;if(compact)box.Y=area.Top;break;
        }
        if(dy!=0){parent.Y+=dy;box.Y+=dy;}
        if(stacked && box.Y<area.Top)box.Y=area.Top;
    }

    private string? TrainingCaption(Instance v)=>TutorialState is {} s && TutorialCourse is {} c ? v.Part.Id switch{
        "encounter"=>"INCOMING · YOU","network"=>"PRACTICE","attack"=>"Training Dummy · "+(s.Heavy(c)?"Heavy Tell":"Basic Strike"),
        "hint"=>"Target · "+(TutorialSlot>=0&&c.Moves[TutorialSlot].Id=="warlock_lifepledge"?"DEMON":"YOU"),"time"=>s.Heavy(c)?"2.4s":"1.1s","enemyCast"=>s.Heavy(c)?"Heavy Tell":"Basic Strike","enemyName"=>"Training Dummy · Lv 1",
        "partyNumber"=>$"HP {s.Health} / 100","enemyNumber"=>$"HP {s.Target} / {s.Max}","engine" or "classBadge"=>s.Mechanic(c), "partyCast" when TutorialSlot>=0=>c.Moves[TutorialSlot].Name,"status"=>s.Feedback,"action6"=>"Consu",_=>null
    }:v.Part.Id switch{
        "encounter"=>"INCOMING  ·  YOU","network"=>"PRACTICE","attack"=>"Training Dummy · Basic Strike",
        "hint"=>"Target · YOU","time"=>"1.1s","enemyCast"=>"Basic Strike","enemyName"=>"Training Dummy · Lv 1",
        "partyNumber"=>Preview.Low?"HP 14 / 100":"HP 100 / 100","enemyNumber"=>"HP 180 / 180",
        "engine" when Class.Id=="hunter" && Preview.ClassPets=>"Wolf 100% · Auto",
        "status"=>"Ready · Choose an action","action6"=>"Consu","action0" when Class.Id=="hunter"=>"Sign",
        "action5" when Class.Id=="hunter"=>"Loose",_=>null
    };

    private static string CastIcon(CombatFight.Unit? unit,string fallback)=>unit?.Cast switch{
        _ when !string.IsNullOrEmpty(unit?.CastIcon)=>unit.CastIcon,
        "Scorch" or "Eruption"=>"ability_mage_draw_cinder","Mend"=>"ability_priest_mend_green",
        "Strike" or "Bone Strike" or "Slash"=>"ability_warrior_measured_cut",_=>fallback
    };
    internal (string Icon,string Time,double Progress) CastInfo(Instance v)
    {
        var actor=BoundUnit(v);
        bool player=v.Part.Binding=="party.cast";
        string art=player?Equipped(5).Art:"ability_warrior_measured_cut";
        if(actor!=null && Fight is {} f){
            double left=Math.Max(0,actor.CastEnd-f.Tick);
            return (CastIcon(actor,art),$"{left/20:0.0}s",Math.Clamp(1-left/Math.Max(1,actor.CastLength),0,1));
        }
        if(TutorialState is {} lesson && TutorialCourse is {} course){
            bool heavy=lesson.Heavy(course); double seconds=player?TutorialEvent=="channeling"?3:0.85:heavy?2.4:1.1;
            string icon=player&&TutorialSlot>=0?Equipped(TutorialSlot).Art:heavy?"ability_warrior_break_step":"ability_warrior_measured_cut";
            return (icon,$"{seconds:0.0}s",0);
        }
        double duration=Preview.Training?2:player?1.8:3;
        double remain=Preview.Animate?duration-Elapsed%duration:Preview.Training?1.1:player?1.2:2.4;
        return (v.Part.Art.StartsWith("graphic_")?v.Part.Art:art,$"{remain:0.0}s",1-remain/duration);
    }
    private void DrawCast(DrawingContext dc,Instance v,LayerStyle style)
    {
        var b=v.Box;var info=CastInfo(v);
        dc.PushClip(new RectangleGeometry(b));
        var ink=Brush(v.Side=="party"?"#73DAFF":"#FFB85B");
        double edge=Math.Min(13,Math.Max(1,b.Height-2));
        if(Art.TryGetValue(info.Icon,out var icon))dc.DrawImage(icon,new Rect(b.X+2,b.Y+(b.Height-2-edge)/2,edge,edge));
        FormattedText Line(string text,Brush color)=>new(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface("Segoe UI Bold"),FontSizeFor(v),color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var clock=Line(info.Time,ink);var label=Line(Caption(v),Brush(style.Ink));
        label.MaxTextWidth=Math.Max(1,b.Width-edge-clock.Width-10);label.MaxLineCount=1;label.Trimming=TextTrimming.CharacterEllipsis;
        dc.DrawText(label,new(b.X+edge+5,b.Y+(b.Height-2-label.Height)/2));
        dc.DrawText(clock,new(b.Right-clock.Width-3,b.Y+(b.Height-2-clock.Height)/2));
        dc.DrawRectangle(ink,null,new Rect(b.X,b.Bottom-2,b.Width*info.Progress,2));
        dc.Pop();
    }

    internal Point NumberCenter(Rect stage,bool foe,bool pet,int lane,double t,int index)
    {
        if(Feedback.X==0 && Feedback.Y==0 && Feedback.Direction=="Up" && Feedback.Travel==84)
            return new(foe?stage.Right-167-lane*4:stage.Left+(pet?213:167)+lane*4,
                stage.Bottom-(foe?117:164)-lane*14-(84+lane*5)*t);
        var id=foe?"enemyActor":pet?"partyPetSprite":"partyActor";
        var art=VisibleParts.FirstOrDefault(v=>v.Part.Id==id && v.Index==index)?.Box??stage;
        return new Point(art.X+art.Width*.5,art.Y+art.Height*(foe||pet?.54:.5)-lane*14)+Feedback.Delta(t,foe,lane);
    }
}

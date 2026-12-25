using System.Windows;
using System.Windows.Input;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    internal Action<string>? Activate;
    private readonly Dictionary<string,double> scroll=[];
    internal void ResetScroll()=>scroll.Clear();
    private double Offset(Instance view)=>Math.Clamp(scroll.GetValueOrDefault(view.Part.Id),0,Math.Max(0,view.Extent-view.Box.Height));
    internal bool Scroll(Instance view,double delta)
    {
        double old=Offset(view);
        scroll[view.Part.Id]=old+delta;
        if(Offset(view)==old)return false;
        Compose();return true;
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var pt=e.GetPosition(this);
        var area=VisibleParts.LastOrDefault(v=>v.Extent>v.Box.Height && Contains(v,pt) && ActiveWindow(v));
        if(area==null || IsMouseCaptured)return;
        if(Scroll(area,-e.Delta*.58))Refresh?.Invoke();
        e.Handled=true;
    }
    internal void Reveal()
    {
        if(Current is not {} current)return;
        for(var parent=current.Container;parent!=null;parent=parent.Container)
        {
            if(parent.Extent<=parent.Box.Height)continue;
            if(!parent.Box.Contains(current.Box))Scroll(parent,current.Box.Top-parent.Box.Top-4);
            break;
        }
    }
    private static bool Contains(Instance v,Point pt)=>v.Box.Contains(pt) && (v.Clip==null || v.Clip.Value.Contains(pt));
    internal string? ActionAt(Point pt)
    {
        var hit=VisibleParts.LastOrDefault(v=>ActiveWindow(v) && Contains(v,pt));
        for(var v=hit;v!=null;v=v.Container)
        {
            if(v.Part.MenuAction!="")return "menu:"+v.Part.Id;
            string key=v.Part.Binding;
            if(Preview.World is {} hud && key is "hud.chat" or "hud.insideChat")return hud.ChatAction(v.Box,pt);
            if(Bag!=null){
                if(key.StartsWith("ui.") && SheetCatalog.Known(Preview.State))return key;
                if(key.StartsWith("account.do."))return key;
                if(Preview.World!=null && key.StartsWith("hud.") && (key.Split('.').Length==2 || key.StartsWith("hud.row.")))return key;
                if(Preview.Guild!=null && GuildPreview.Action(key))return key;
                if(Preview.Social!=null && SocialPreview.Action(key))return key;
                if(Preview.Npc!=null && NpcPreview.Action(key))return key;
                if(Preview.Book!=null && RecipePreview.Action(key))return key;
                if(Preview.Journal!=null && QuestPreview.Action(key))return key;
                if(Preview.Skills!=null && SkillBuild.Action(key))return key;
                if(key.StartsWith("ui.") || key.StartsWith("sheet.slot.") || key.StartsWith("sheet.switch.") || key is "sheet.prev" or "sheet.next" or "sheet.classes")return key;
                if(v.Part.Repeat is "slots" or "bags")return v.Part.Repeat+":"+v.Index;
                if(key is "inventory.close" or "sheet.close" or "inventory.refresh" or "inventory.back" or "inventory.return" or "inventory.sheet" or "item.close" or "item.discard" or "item.use")return key;
            }
            int slot=CombatBindings.Slot(key);
            if(slot>=0 && key=="action."+slot)return key;
            if(key is "loot.pass" or "loot.roll" or "victory.rewards" or "finishCombatPresentation" or "dungeon.return" ||
                Preview.Staff && key is "report.open" or "report.close")return key;
            if(Fight is {Running:true} && v.Part.Repeat!="")return v.Part.Repeat+":"+v.Index;
        }
        return null;
    }
    private int SampleSlot(int slot)=>Preview.Alternate && slot is 0 or 1?1-slot:slot;
    private (bool Party,int Index) Actor(Instance v)
    {
        var a=v.Part.Binding.Split('.');
        if(a[0]=="self")return (true,0);
        if(a[0]=="target")return (false,Fight?.Target??0);
        if(a[0] is "party" or "enemy")
            return (a[0]=="party",a.Length>=3 && int.TryParse(a[1],out int slot) && slot is >=0 and <5?slot:v.Index);
        return (v.Side=="party",v.Index);
    }
    internal double Ratio(Instance v)
    {
        if(Preview.World is {} world && v.Part.Binding=="hud.pet.health")return world.PetFraction;
        if(Bag!=null)return v.Part.Binding switch{"hud.player.health"=>4817d/6100,"skill.spent"=>1-(Preview.Skills?.Points??0)/(double)SkillBuild.Budget,"inventory.fill"=>(double)Bag.Used/Bag.Capacity,"sheet.xp"=>.642,"sheet.profession.0"=>.64,"sheet.profession.1"=>.32,"sheet.profession.2"=>.74,_=>1};
        if(Preview.Training && TutorialState is {} lesson){
            if(v.Part.Binding=="party.classPet.health")return 1;
            if(v.Part.Binding=="party.classPet.shield")return lesson.PledgeShield/100d;
            if(v.Part.Binding.Split('.')[^1] is "health" or "healthText")return v.Side=="party"?lesson.Health/100d:lesson.Target/(double)Math.Max(1,lesson.Max);
            if(v.Part.Binding.EndsWith(".resource")&&v.Side=="party")return (TutorialCourse?.Id=="dark_knight"?lesson.Stacks:lesson.Mana)/100d;
        }
        if(Preview.Training && v.Part.Binding.Split('.')[^1] is "health" or "healthText")return Preview.Low && v.Side=="party"?.14:1;
        if(Data(v.Part.Binding) is {} sample)return sample.Ratio;
        if(Fight is {} f && BoundUnit(v) is {} u)return v.Part.Binding.Split('.')[^1] switch{
            "health" or "healthText" or "healthPercent"=>u.Health,
            "shield" or "shieldText"=>(double)u.Shield/u.Max,
            "resource" or "resourceText"=>!u.Foe?u.Mana/100d:u.CastEnd>f.Tick?1-(u.CastEnd-f.Tick)/(double)u.CastLength:0,
            _=>0
        };
        if(PetFor(v.Part.Binding,v.Index) is {} pet)
            return v.Part.Binding.Contains(".shield")?Preview.Buffs?.20:0:pet.Percent/100.0;
        var (party,i)=Actor(v);
        return v.Part.Binding.Split('.')[^1] switch{
            "health" or "healthText" or "healthPercent"=>party?Preview.Low && i==0?.14:Hp[i]/100.0:Foe[i]/100.0,
            "shield" or "shieldText"=>Preview.Buffs?.32:0,
            "resource" or "resourceText"=>party?.64-i*.08:Preview.State is "Casting" or "Boss"?.67:0,
            _=>.64
        };
    }
    private bool Available(LayoutPart part,Instance? parent)
    {
        if(!ClassAndEffectVisible(part))return false;
        var key=part.Binding;
        if(CombatPets.IsPet(key) && PetFor(key,parent?.Index??0)==null)return false;
        if(key.StartsWith("report.") && !Preview.Staff)return false;
        if(key.StartsWith("party.") || key.StartsWith("enemy."))
        {
            var a=key.Split('.');
            if(a.Length>=3 && int.TryParse(a[1],out int n) && (n<0 || n>=(a[0]=="party"?Preview.Party:Preview.Enemies)))return false;
        }
        if(key.StartsWith("action.") && (key.EndsWith(".cooldown") || key.EndsWith(".recommended")))
        {
            int slot=CombatBindings.Slot(key);
            if(slot<0)slot=CombatBindings.Slot(parent?.Part.Binding??"");
            return key.EndsWith(".cooldown")?SecondsLeft(slot)>0:slot==0 && CanUse(slot);
        }
        return true;
    }

    internal string Caption(Instance v)
    {
        if(v.Part.Id=="guide_next"&&Roots.FirstOrDefault(n=>n.Id=="guideStory") is {} guide&&(guide.AutoAdvanceSeconds??5)>0)
            return (guide.Labels?.GetValueOrDefault("countdown")??"{action} ({seconds}s)").Replace("{action}",v.Part.Text).Replace("{seconds}",(guide.AutoAdvanceSeconds??5).ToString());
        if(Bag!=null)return v.Part.Text.Replace("{value}",Bag.Value(v.Part.Binding,v.Index)??"");
        if(Preview.Training && TrainingCaption(v) is {} sample)return sample;
        var (party,index)=Actor(v);
        var pet=PetFor(v.Part.Binding,v.Index);
        if(Fight!=null && FightCaption(v) is {} special)return special;
        int max=BoundUnit(v)?.Max??pet?.Max??(party?1250:4600);
        int slot=CombatBindings.Slot(v.Part.Binding);
        var result=Preview.State=="Victory"?"VICTORY REWARDS\n+1,240 Hunter XP     +76 Gold\nLoot: Creature essence × 2":"DEFEAT\nYour party has fallen.";
        string text=v.Part.Text;
        if(v.Part.Binding=="party.cast" && text=="Loose Arrow")return Equipped(5).Label;
        if(v.Part.Binding=="stage.status" && text.Contains("Loose Arrow"))
            text=text.Replace("Loose Arrow",Equipped(5).Id[(Class.Id.Length+1)..].Replace('_',' '));
        result=result.Replace("Hunter XP",Class.Name+" XP");
        if(Data(v.Part.Binding) is {} data)
        {
            if(v.Part.Binding is "class.engine" or "party.classMechanic" && text.StartsWith("FOCUS"))return data.Label;
            text=text.Replace("{value}",data.Label);
        }
        if(v.Part.Binding.EndsWith(".cooldown")){
            if(slot<0)slot=CombatBindings.Slot(v.Container?.Part.Binding??"");
            if(text=="3.2")text="{cooldown}";
        }
        if(text=="{ability}" && slot<0)return "Button";
        if(slot>=0 && v.Part.Binding.EndsWith(".label") && text==CombatBindings.Labels[slot])text="{ability}";
        return text.Replace("{name}",pet?.Name??(party?Names[index]:Opponents[index]))
            .Replace("{target}",(Fight?.Selected.Name??Opponents[0]).ToUpperInvariant()).Replace("{cast}","Bone Strike").Replace("{remaining}","2.4s")
            .Replace("{result}",result).Replace("{max}",max.ToString()).Replace("{score}","87")
            .Replace("{seconds}",Preview.State=="Roll result"?"—":Preview.Seconds+"s")
            .Replace("{ability}",slot<0?"":Equipped(slot).Label).Replace("{cooldown}",SecondsLeft(slot).ToString("0.0"))
            .Replace("{percent}",Math.Round(Ratio(v)*100).ToString()).Replace("{resource}",Math.Round(Ratio(v)*100).ToString())
            .Replace("{shield}",Math.Round(Ratio(v)*max).ToString()).Replace("{hp}",Math.Round(Ratio(v)*max).ToString());
    }

    internal string Picture(Instance v)
    {
        var p=v.Part;
        if(Bag!=null && !p.Art.StartsWith("graphic_") && Bag.Art(p.Binding,v.Index) is {} icon)return icon;
        if(TutorialState is {} lesson && TutorialCourse is {} course){
            if(p.Binding=="enemy.effects")return lesson.EnemyEffect(course);
            if(p.Binding=="enemy.focus.avatar"&&lesson.Heavy(course)&&TutorialSlot>=0&&course.Moves[TutorialSlot].Id=="warlock_lifepledge")return "friendly_alien_wizard";
        }
        if(p.Id=="incoming" && Fight?.Caster is {} caster)return CastIcon(caster,p.Art);
        if(Fight!=null && p.Binding=="enemy.focus.avatar" && BoundUnit(v) is {} enemy && p.Art.StartsWith("player"))return "player"+enemy.Focus;
        if(Fight is {} f && p.Binding is "party.effects" or "enemy.effects" && BoundUnit(v)?.Curse>f.Tick)return "ability_hunter_snareline";
        if(PetFor(p.Binding,v.Index) is {} pet && !p.Art.StartsWith("graphic_"))return pet.Art;
        if(p.Binding.StartsWith("effect."))return p.Binding.Contains(".debuff.")?"ability_hunter_snareline":"ability_priest_blessing_green";
        int slot=CombatBindings.Slot(p.Binding);
        if(slot>=0 && p.Art==CombatBindings.Icons[slot])return Equipped(slot).Art;
        var (_,i)=Actor(v);
        if(p.Binding.EndsWith(".appearance") && (p.Art=="" || p.Art.StartsWith("player")))return "player"+i;
        if(p.Binding.EndsWith(".visual") && p.Art is "" or "skeleton_warlord")
            return i==0?"skeleton_warlord":i%2==1?"skeleton_soldier":"wolf_gray";
        return p.Art;
    }
}

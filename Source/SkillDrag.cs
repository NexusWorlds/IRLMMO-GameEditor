using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    private SkillBuild.Ability? skillCandidate;
    private Point skillOrigin,skillPoint;
    private bool skillDragging;
    private int skillHover=-1;
    private string priorHint="";
    internal void BeginSkillDrag(string key,Point point){
        if(!Clean || Preview.State!="Abilities" || Preview.Skills is not {} build ||
           key.Split('.') is not ["skill","ability",var text] || !int.TryParse(text,out int index) ||
           build.List.ElementAtOrDefault(index) is not {} ability)return;
        skillCandidate=ability;skillOrigin=point;priorHint=build.DropHint;
    }
    private static int BarIndex(string? binding)=>binding?.Split('.') is ["skill","bar",var suffix] &&
        int.TryParse(suffix,out int index) && index is >=0 and <8?index:-1;
    internal bool Eligible(int index)=>skillDragging && skillCandidate is {} a && Preview.Skills is {} build && build.Reject(a,index)==null;
    internal bool MoveSkillDrag(Point pt){
        if(skillCandidate is not {} ability || Preview.Skills is not {} build)return false;
        if(!skillDragging && (pt-skillOrigin).Length*Scale<5)return false;
        bool started=!skillDragging;
        skillDragging=true;skillPoint=pt;
        int slot=BarIndex(ActionAt(pt));
        if(started || skillHover!=slot){
            skillHover=slot;
            build.DropHint=!build.Learned(ability)?"Locked  •  Learn this ability first":
                ability.Reserved?"Reserved class command":
                ability.Category is not ("combat" or "utility")?"This ability has no assignable slot":
                !Enumerable.Range(0,5).Any(Eligible)?"No matching slots available":
                Eligible(slot)?ability.Name+"  →  "+SkillBuild.Labels[slot]:
                slot>=0?"Unavailable  •  Choose a highlighted slot":
                ability.Name+"  •  Drop on a highlighted slot";
            Press(null);
        }
        Cursor=slot>=0 && !Eligible(slot)?Cursors.No:Cursors.Hand;
        InvalidateVisual();return true;
    }
    internal bool EndSkillDrag(Point pt){
        if(skillCandidate is not {} a || Preview.Skills is not {} build)return false;
        if(!skillDragging){ClearSkillDrag();return false;}
        int slot=BarIndex(ActionAt(pt));
        bool assigned=Eligible(slot) && build.Place(a,slot);
        var feedback=assigned?a.Name+"  •  "+SkillBuild.Labels[slot]:
            slot<0?"Cancelled  •  Loadout unchanged":"Unavailable  •  Loadout unchanged";
        ClearSkillDrag();build.DropHint=feedback;
        Compose();Refresh?.Invoke();return true;
    }
    internal void ClearSkillDrag(){
        if(skillCandidate==null)return;
        if(skillDragging && Preview.Skills is {} build)build.DropHint=priorHint;
        skillCandidate=null;skillDragging=false;skillHover=-1;Cursor=Cursors.Arrow;
        InvalidateVisual();
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e){
        if(e.Key==Key.Escape && (skillCandidate!=null || bankOrigin!=null)){
            CancelGesture();Press(null);e.Handled=true;return;
        }
        base.OnPreviewKeyDown(e);
    }
    private void PaintSkillDrag(DrawingContext dc){
        if(!skillDragging || skillCandidate is not {} a)return;
        foreach(var button in VisibleParts){
            int slot=BarIndex(button.Part.Binding);
            if(slot<0 || button.Part.Kind!="Panel")continue;
            var b=button.Box;
            if(!Eligible(slot)){
                dc.DrawRoundedRectangle(Brush("#9F06090C"),null,b,10,10);
                continue;
            }
            var hover=slot==skillHover;
            var tint=Brush(hover?"#FFE18C":"#65FFAE");
            dc.DrawRoundedRectangle(Brush(hover?"#48FFCB51":"#201DFF9B"),new Pen(tint,hover?3:2),b,10,10);
            dc.DrawEllipse(tint,null,new(b.Left+b.Width/2,b.Top+3),4,4);
        }
        double top=skillPoint.Y-61;
        if(skillHover>=0 && VisibleParts.FirstOrDefault(v=>v.Part.Binding=="skill.dropHint") is {} hint)
            top=Math.Min(top,hint.Box.Top-52);
        var ghost=new Rect(Math.Clamp(skillPoint.X-23,1,Math.Max(1,Width-47)),Math.Max(1,top),46,46);
        dc.DrawRoundedRectangle(Brush("#DA121C24"),null,ghost,9,9);
        if(Art.TryGetValue(a.Icon,out var icon)){
            dc.PushClip(new RectangleGeometry(ghost,9,9));dc.DrawImage(icon,ghost);dc.Pop();
        }
        dc.DrawRoundedRectangle(null,new Pen(Brush("#FFE29A"),2),ghost,9,9);
    }
}

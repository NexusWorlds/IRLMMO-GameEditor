using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal static class AccountPreview
{
    internal static readonly string[] Views=["Sign in","Create account","Lost password","Reset requested","Verify email",
        "Sign-in MFA","Reconnect MFA","Game home","First adventurer","Staff home","Connecting","Connection error","Game content update"];
    private static readonly Lazy<List<LayoutPart>> controls=new(()=>CombatLayout.Walk(CombatLayout.Open(
        System.IO.Path.Combine(AppContext.BaseDirectory,"Account.editor.json")).Nodes).ToList());
    internal static IEnumerable<CombatBindings.Choice> Choices(string kind){
        yield return new("","None · static");
        foreach(var p in controls.Value.Where(p=>p.Kind==kind && p.Binding!="").DistinctBy(p=>p.Binding))
            yield return new(p.Binding,"Account · "+p.Name,p.Text);
    }
    internal static string? Value(string key,string scene)=>key switch{
        "account.contentDetails"=>"Combat effects • 6.10 MB",
        "account.progress"=>"Restoring your session…","account.error"=>"Check your connection and try again.",
        "account.version"=>"Alpha 0.1.146   ·   Build 679",
        "account.welcome"=>"Welcome back, Rowan",
        "account.security"=>"Authenticator enabled    ·    "+(scene=="Staff home"?"Moderator":"Player"),
        "account.hero"=>scene=="First adventurer"?"No adventurer selected":"Rowan",
        "account.summary"=>scene=="First adventurer"?"Create an adventurer to enter the world.":"Hunter  •  Level 50\n2 of 6 character slots used",
        _=>null
    };
}

internal sealed partial class CombatCanvas
{
    private static Rect AccountField(DrawingContext dc,LayoutPart p,Rect b){
        bool eye=p.Binding is "account.field.password" or "account.field.newPassword" or "account.field.confirmation";
        if(eye){
            var pt=new Point(b.Right-24,b.Y+b.Height/2);
            var color=Brush("#BDCBE0");
            var shape=new StreamGeometry();
            using(var g=shape.Open()){
                g.BeginFigure(new(pt.X-11,pt.Y),false,true);
                g.QuadraticBezierTo(new(pt.X,pt.Y-14),new(pt.X+11,pt.Y),true,false);
                g.QuadraticBezierTo(new(pt.X,pt.Y+14),new(pt.X-11,pt.Y),true,false);
            }
            dc.DrawGeometry(null,new Pen(color,1.8),shape);
            dc.DrawEllipse(color,null,pt,3.4,3.4);
        }
        return new(b.X+14,b.Y,Math.Max(1,b.Width-(eye?62:28)),b.Height);
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private WrapPanel AccountTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=AccountPreview.Views;
            scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(scenes.SelectedIndex<0)return;
                canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;canvas.ResetScroll();
                canvas.Preview=canvas.Preview with{State=AccountPreview.Views[scenes.SelectedIndex]};
                Refresh(true);
                Status("Offline sample · "+canvas.Preview.State);
            };
            return Row(Label("View"),scenes,Label("Preview uses sample accounts only."));
        }
        private void AccountAction(string key){
            var next=key switch{
                "account.do.signIn"=>5,"account.do.create"=>1,"account.do.forgot"=>2,"account.do.verify"=>4,
                "account.do.download"=>10,"account.do.later"=>7,
                "account.do.register"=>4,"account.do.reset"=>3,"account.do.confirm"=>7,
                "account.do.logout" or "account.do.back" or "account.do.retry"=>0,
                "account.do.select" when scenes.SelectedIndex==8=>7,_=>-1
            };
            if(next>=0)scenes.SelectedIndex=next;
            else Status(key=="account.do.resend"?"Preview only · no email sent":"Preview only · game action "+key.Split('.').Last());
        }
    }
}

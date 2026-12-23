using System.Windows.Controls;
namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private NpcPreview Speaker=>canvas.Preview.Npc!;
        private bool switchingNpc;
        private WrapPanel NpcTools(){
            canvas.Activate=PreviewAction;
            scenes.ItemsSource=NpcPreview.Examples;scenes.SelectedIndex=0;
            scenes.SelectionChanged+=(_,_)=>{
                if(switchingNpc || scenes.SelectedIndex<0)return;
                Speaker.Feedback="";
                if(scenes.SelectedIndex is 6 or 7)Speaker.Vendor=Speaker.Shop=4;
                OpenNpc(scenes.SelectedIndex);
            };
            return Row(Label("View"),scenes,Btn("Reset sample","Restore the offline shop and quest examples.",()=>{
                canvas.Preview=canvas.Preview with{Npc=new NpcPreview()};OpenNpc(0);
            }),Options(["Text 100%","Text 115%","Text 130%"],0,"Font scale",i=>Sim(canvas.Preview with{FontScale=new[]{1,1.15,1.3}[i]})));
        }
        private void OpenNpc(int page,int index=0){
            canvas.CancelGesture();canvas.Others.Clear();canvas.Selected=null;
            Speaker.Open(page,index);
            canvas.Preview=canvas.Preview with{State=Speaker.Scene};
            switchingNpc=true;scenes.SelectedIndex=page;switchingNpc=false;
            canvas.ResetScroll();Refresh(true);
            Status("Offline preview · "+NpcPreview.Examples[page]);
        }
        private void NpcAction(string key){
            var n=Speaker;
            if(!n.Enabled(key))return;
            var i=RecipePreview.Index(key);
            n.Feedback="";
            switch(key.Split('.')[1]){
                case "exit":OpenNpc(0);return;
                case "back":OpenNpc(n.Page==16?3:n.Scene=="Trade review"?n.Shop:0);return;
                case "quest":OpenNpc(n.Page==20?22:14);return;
                case "active":OpenNpc(i==1?2:1);return;
                case "choice":
                    if(n.Page==19)OpenNpc(i==1?21:0);
                    else if(n.Page==22){OpenNpc(i==0?23:20);Status(i==0?"Quest reward preview - after turning in an ingot.":"Returned to the smith.");}
                    else if(n.Page==3)OpenNpc(i==0?15:16);
                    else if(n.Page==14){OpenNpc(0);Status(i==0?"Quest accepted in preview.":"Returned to the greeting.");}
                    else OpenNpc(1);
                    return;
                case "retry":OpenNpc(0);return;
                case "shop":OpenNpc(4);return;
                case "buy":OpenNpc(n.Vendor);return;
                case "trainer":OpenNpc(8);return;
                case "learn":n.Learned=true;n.Feedback="Iron Fittings learned.";break;
                case "sell":OpenNpc(5);return;
                case "row":OpenNpc(n.Selling?7:6,i);return;
                case "minus":n.Quantity--;break;
                case "plus":n.Quantity++;break;
                case "five":n.Quantity=Math.Min(n.Limit,n.Quantity+5);break;
                case "max":n.Quantity=n.Limit;break;
                case "confirm":
                    n.Trade();OpenNpc(n.Shop==16?3:n.Shop);return;
            }
            Refresh(false);
        }
    }
}

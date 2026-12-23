using System.Windows;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    private static void DrawChat(DrawingContext dc,WorldHudPreview hud,Rect b){
        const string gold="#FFE2A2",green="#91D799",pale="#EEE8D9";
        void caption(string text,double x,double y,double width,double height,double size=12,string ink=gold,bool left=false)=>
            HudText(dc,text,new Rect(b.Left+x,b.Top+y,Math.Max(1,width),height),size,ink,left);
        void button(string text,double x,double y,double width,double height,string ink=gold){
            dc.DrawRoundedRectangle(Brush("#383129"),new Pen(Brush("#816843"),1),new Rect(b.X+x,b.Y+y,width,height),7,7);
            caption(text,x,y,width,height,14,ink);
        }
        var w=b.Width;var h=b.Height;
        dc.PushClip(new RectangleGeometry(b));
        var messages=hud.Messages();
        if(hud.FilterOpen){DrawFilters(dc,hud,b);dc.Pop();return;}
        if(hud.ChatMode==1){
            if(messages.Length==0)caption("No visible messages",10,4,w-20,40,12,pale,true);
            else{
                var last=messages[^1];
                caption(last.tag,10,4,w-20,19,12,last.color,true);
                caption(last.body,10,22,w-20,20,13,pale,true);
            }
        }else if(hud.FullChat){
            dc.DrawRoundedRectangle(Brush("#111618"),new Pen(Brush("#C19A59"),1.5),b,12,12);
            caption("Chat",14,12,w-178,46,22,gold,true);
            button("Filter",w-154,12,78,46);
            button("▼",w-62,12,50,46);
            caption(hud.ChannelSummary,14,61,w-28,25,14,"#BBC6C8",true);
            int count=Math.Min(messages.Length,Math.Max(1,(int)((h-176)/67)));
            if(count==0)caption("Choose a channel in Filter.",20,90,w-40,32,15,pale,true);
            for(int j=0;j<count;j++){
                double top=88+j*67;
                var (tag,message,ink)=messages[messages.Length-count+j];
                if(j%2==0)dc.DrawRectangle(Brush("#202A2F"),null,new Rect(b.X+12,b.Y+top,w-24,66));
                caption(tag,20,top+6,w-40,22,15,ink,true);
                caption(message,20,top+29,w-40,26,17,pale,true);
            }
            caption((hud.Channels&4)!=0?"Sending to Guild":"Sending to Guild · hidden by filter",15,h-87,w-30,24,14,green,true);
            button("GUILD",12,h-60,76,48,green);
            caption("Message Guild",99,h-60,w-182,48,15,"#9CABB3",true);
            button("Send",w-76,h-60,64,48);
        }else{
            caption("▼",4,4,48,48,16);
            caption("Chat",52,13,w-150,20,11);
            double cx=b.X+52+(w-150)/2;
            dc.DrawRoundedRectangle(Brush("#BF9D60"),null,new Rect(cx-14,b.Y+36,28,3),1.5,1.5);
            caption("Filter",w-98,4,42,48,11);
            caption("▲",w-52,4,48,48,16);
            var shown=messages.TakeLast(Math.Max(1,(int)((h-94)/22))).ToArray();
            if(shown.Length==0)caption("No visible messages",10,52,w-20,21,11,pale,true);
            for(int i=0;i<shown.Length;i++)caption(shown[i].tag+"  "+shown[i].body,10,52+i*22,w-20,21,11,shown[i].color,true);
            caption("Say  ▾",4,h-40,49,36);
            caption("Message",56,h-40,w-141,36,11,"#BCB5A4",true);
            caption("Send",w-82,h-40,42,36);
            for(int n=0;n<3;n++){
                double len=6+6*n;
                dc.DrawLine(new Pen(Brush("#F6C774"),2),new Point(b.Right-10-len,b.Bottom-10),new Point(b.Right-10,b.Bottom-10-len));
            }
        }
        dc.Pop();
    }
}
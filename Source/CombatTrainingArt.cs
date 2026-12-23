using System.Windows;
using System.Windows.Media;
namespace IRLMMO.GameEditor;

internal sealed partial class CombatCanvas
{
    // Same 112 by 132 drawing space and bottom anchor as TrainingDummyView.
    private static void DrawTrainingDummy(DrawingContext dc,Rect b)
    {
        double scale=Math.Min(b.Width/112,b.Height/132);
        dc.PushTransform(new TranslateTransform(b.X+(b.Width-scale*112)/2,b.Bottom-scale*132));
        dc.PushTransform(new ScaleTransform(scale,scale));
        var edge=Brush("#392418");var wood=Brush("#9A562D");var straw=Brush("#FAC650");
        var linen=Brush("#E7B570");var red=Brush("#9F3529");var light=Brush("#FFEBA9");
        void Line(int x,int y,int u,int v,Brush color,double w)=>dc.DrawLine(new Pen(color,w){
            StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new(x,y),new(u,v));
        void Patch(int l,int t,int r,int bottom,int radius,Brush color)=>dc.DrawRoundedRectangle(color,new Pen(edge,2.7),
            new Rect(l,t,r-l,bottom-t),radius,radius);
        dc.DrawEllipse(Brush("#650E100A"),null,new(56,121),44,10);
        Patch(49,31,63,121,3,wood);Patch(19,114,93,124,4,wood);Line(24,117,86,117,linen,2);
        for(int side=0;side<2;side++){
            if(side==1)dc.PushTransform(new ScaleTransform(-1,1,56,64));
            Line(29,117,52,96,edge,10);Line(29,117,52,96,wood,6);
            for(int i=-2;i<=2;i++){Line(19,56,5+i*i,56+i*5,edge,4);Line(19,56,5+i*i,56+i*5,straw,2.3);}
            Patch(12,46,50,66,6,linen);Line(18,46,18,66,edge,4);Line(23,46,23,66,wood,3);Line(26,50,36,50,light,2);
            if(side==1)dc.Pop();
        }
        for(int i=-3;i<=3;i++)Line(56+i*5,85,56+i*7,96-(i&1)*4,straw,4);
        Patch(32,39,80,91,12,wood);Patch(35,39,77,86,11,linen);
        for(int i=-2;i<=2;i++)Line(56+i*4,14,56+i*7,3+(i&1)*4,straw,3);
        Patch(38,10,74,43,13,linen);Line(45,15,63,14,light,2.5);
        foreach(int x in new[]{48,64}){Line(x-3,22,x+3,28,edge,2.8);Line(x+3,22,x-3,28,edge,2.8);}
        Line(49,34,63,33,edge,1.7);for(int x=51;x<=61;x+=5)Line(x,32,x+1,35,edge,1.5);
        dc.DrawGeometry(red,new Pen(edge,2),Geometry.Parse("M65,41 L94,31 90,39 98,43 66,49 Z"));
        Patch(35,39,77,48,4,red);
        foreach(var (color,radius) in new[]{(edge,22d),(red,19.5),(light,14d),(red,9d),(straw,4d)})
            dc.DrawEllipse(color,null,new(56,68),radius,radius);
        dc.Pop();dc.Pop();
    }
}

using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.GameEditor;

/// <summary>HSV editing with an sRGB output. Preserve hue while crossing white or black.</summary>
public sealed class ColourPicker : FrameworkElement
{
    private double hue,saturation,value=1;
    private bool draggingHue,notifying;
    internal event Action<string>? Picked;
    internal string Hex {get;private set;}="#FFFFFF";
    public ColourPicker()
    {
        Height=112;
        Margin=new Thickness(3,4,3,4);
        Cursor=Cursors.Cross;
        Focusable=true;
        ToolTip="Drag the rainbow for hue. Drag across for saturation and up for brightness. Use arrow keys or Page Up and Page Down for hue.";
        System.Windows.Automation.AutomationProperties.SetName(this,"Colour, saturation and brightness");
    }

    internal void SetColour(string hex)
    {
        if(notifying || hex==Hex)return;
        var c=(Color)ColorConverter.ConvertFromString(hex);
        int high=Math.Max(c.R,Math.Max(c.G,c.B)),low=Math.Min(c.R,Math.Min(c.G,c.B)),d=high-low;
        value=high/255d;
        saturation=high==0?0:d/(double)high;
        if(d!=0){
            double h=high==c.R?(c.G-c.B)/(double)d:high==c.G?2+(c.B-c.R)/(double)d:4+(c.R-c.G)/(double)d;
            hue=(h<0?h+6:h)*60;
        }
        Hex=hex;
        InvalidateVisual();
    }

    private static Color Hsv(double h,double s,double v)
    {
        byte Component(int n){
            double k=(n+h/60)%6;
            return (byte)Math.Round(255*v*(1-s*Math.Clamp(Math.Min(k,4-k),0,1)));
        }
        return Color.FromRgb(Component(5),Component(3),Component(1));
    }
    internal void Choose(double h,double s,double v)
    {
        hue=Math.Clamp(h,0,360);saturation=Math.Clamp(s,0,1);value=Math.Clamp(v,0,1);
        var c=Hsv(hue,saturation,value);
        Hex=$"#{c.R:X2}{c.G:X2}{c.B:X2}";
        InvalidateVisual();
        notifying=true;
        try {Picked?.Invoke(Hex);} finally {notifying=false;}
    }

    private double FieldWidth=>Math.Max(1,ActualWidth-42);
    private double FieldHeight=>Math.Max(1,ActualHeight-10);
    private static readonly Brush Rainbow=HueBar();
    private static Brush HueBar(){
        var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
        for(int i=0;i<=6;i++)b.GradientStops.Add(new GradientStop(Hsv(i*60,1,1),i/6d));
        b.Freeze();return b;
    }
    protected override void OnRender(DrawingContext dc)
    {
        var rect=new Rect(5,5,FieldWidth,FieldHeight);
        var hueBar=new Rect(rect.Right+10,5,22,FieldHeight);
        var stroke=new Pen(IsKeyboardFocused?Brushes.DodgerBlue:Brushes.SlateGray,1);
        dc.DrawRectangle(new LinearGradientBrush(Colors.White,Hsv(hue,1,1),0),null,rect);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0,0,0,0),Colors.Black,90),stroke,rect);
        dc.DrawRectangle(Rainbow,stroke,hueBar);
        var point=new Point(5+saturation*FieldWidth,5+(1-value)*FieldHeight);
        dc.DrawEllipse(null,new Pen(Brushes.Black,3),point,4.5,4.5);
        dc.DrawEllipse(null,new Pen(Brushes.White,1.8),point,4.5,4.5);
        var mark=new Rect(hueBar.X-2,3+hue/360*FieldHeight,26,4);
        dc.DrawRectangle(null,new Pen(Brushes.Black,3),mark);
        dc.DrawRectangle(null,new Pen(Brushes.White,1.6),mark);
    }
    private void PickAt(Point p)
    {
        if(draggingHue)Choose(360*(p.Y-5)/FieldHeight,saturation,value);
        else Choose(hue,(p.X-5)/FieldWidth,1-(p.Y-5)/FieldHeight);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        Focus();
        var p=e.GetPosition(this);
        draggingHue=p.X>FieldWidth+10;
        CaptureMouse();PickAt(p);e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed){PickAt(e.GetPosition(this));e.Handled=true;}
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(IsMouseCaptured){PickAt(e.GetPosition(this));ReleaseMouseCapture();e.Handled=true;}
    }
    protected override void OnKeyDown(KeyEventArgs e){
        double step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?.1:.01;
        switch(e.Key){
            case Key.Left:Choose(hue,saturation-step,value);break;
            case Key.Right:Choose(hue,saturation+step,value);break;
            case Key.Up:Choose(hue,saturation,value+step);break;
            case Key.Down:Choose(hue,saturation,value-step);break;
            case Key.PageUp:Choose(hue-100*step,saturation,value);break;
            case Key.PageDown:Choose(hue+100*step,saturation,value);break;
            default:base.OnKeyDown(e);return;
        }
        e.Handled=true;
    }
}

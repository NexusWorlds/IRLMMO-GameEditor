using IRLMMO.Visuals;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal static class ArtFile
{
    internal static BitmapSource Icon(BitmapSource source,int size=128){
        int w=source.PixelWidth,h=source.PixelHeight,left=w,top=h,right=-1,bottom=-1;
        var bitmap=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        byte[] pixels=new byte[w*h*4];bitmap.CopyPixels(pixels,w*4,0);
        for(int i=0;i<w*h;i++)if(pixels[i*4+3]>12){
            int x=i%w,y=i/w;
            left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
        }
        if(right<0)throw new InvalidDataException("The frame is empty.");
        return GearDraft.Fit(new CroppedBitmap(bitmap,new Int32Rect(left,top,right-left+1,bottom-top+1)),size,size,0,0,88,0);
    }
    internal static void Write(BitmapSource source,string file){
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));
        using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write);
        encoder.Save(output);
    }
}

internal sealed class MaterialsWindow : Window
{
    readonly List<MaterialSwap> rules;
    internal MaterialSwap[] Result=>rules.ToArray();
    internal MaterialsWindow(BitmapSource source,IEnumerable<MaterialSwap> original){
        Title="Material colours";Width=865;Height=680;MinWidth=670;MinHeight=550;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;rules=original.ToList();
        var root=new DockPanel();Content=new Border{Padding=new Thickness(18),Background=new SolidColorBrush(Color.FromRgb(240,244,249)),Child=root};
        var bar=new StackPanel{Orientation=Orientation.Horizontal};
        DockPanel.SetDock(bar,Dock.Bottom);root.Children.Add(bar);
        Button Action(string text,Action run){
            var button=new Button{Content=text,Padding=new Thickness(9,6,9,6),Margin=new Thickness(3)};
            button.Click+=(_,_)=>{try{run();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Material colours");}};
            bar.Children.Add(button);return button;
        }
        var tools=new StackPanel{Width=286,Margin=new Thickness(14,0,0,0)};
        DockPanel.SetDock(tools,Dock.Right);root.Children.Add(tools);
        var picker=new ColourPicker();
        var list=new ListBox{Height=182,Margin=new Thickness(0,10,0,8)};
        var tolerance=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,6,0,8)};
        var caption=new TextBlock();
        var hint=new TextBlock{Text="Click a material in the original image. Choose its new colour, then adjust the range to include shadows and highlights. Up to eight colours.",TextWrapping=TextWrapping.Wrap};
        foreach(var control in new UIElement[]{hint,list,caption,tolerance,picker})tools.Children.Add(control);
        var pair=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Background=new SolidColorBrush(Color.FromRgb(27,47,66))};
        root.Children.Add(pair);
        var before=new Image{Source=source,Cursor=System.Windows.Input.Cursors.Cross};
        var after=new Image();
        pair.Children.Add(before);pair.Children.Add(after);
        var pixels=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        bool updating=false;
        void Refresh(){
            after.Source=MaterialSwap.Apply(source,rules);
            caption.Text="Colour range   "+tolerance.Value.ToString("0");
            picker.IsEnabled=tolerance.IsEnabled=list.SelectedIndex>=0;
        }
        StackPanel Row(MaterialSwap r){
            var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(1)};
            foreach(string hex in new[]{r.From,r.To}){
                row.Children.Add(new Border{Width=17,Height=17,Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))});
                row.Children.Add(new TextBlock{Text="  "+hex+"    "});
            }
            return row;
        }
        void Select(int i){
            updating=true;
            list.Items.Clear();foreach(var r in rules)list.Items.Add(Row(r));
            list.SelectedIndex=i;
            if(i>=0){tolerance.Value=rules[i].Tolerance;picker.SetColour(rules[i].To);}
            updating=false;Refresh();
        }
        void Edit(string? hex){
            int i=list.SelectedIndex;if(updating || i<0)return;
            rules[i]=rules[i] with{To=hex??rules[i].To,Tolerance=(int)tolerance.Value};
            updating=true;list.Items[i]=Row(rules[i]);list.SelectedIndex=i;updating=false;Refresh();
        }
        picker.Picked+=Edit;tolerance.ValueChanged+=(_,_)=>Edit(null);
        list.SelectionChanged+=(_,_)=>{if(!updating && list.SelectedIndex>=0)Select(list.SelectedIndex);};
        before.MouseLeftButtonDown+=(_,e)=>{
            var pt=e.GetPosition(before);
            double scale=Math.Min(before.ActualWidth/pixels.PixelWidth,before.ActualHeight/pixels.PixelHeight);
            int x=(int)Math.Floor((pt.X-before.ActualWidth/2)/scale+pixels.PixelWidth*.5);
            int y=(int)Math.Floor((pt.Y-before.ActualHeight/2)/scale+pixels.PixelHeight*.5);
            if(x<0||x>=pixels.PixelWidth||y<0||y>=pixels.PixelHeight)return;
            var p=new byte[4];pixels.CopyPixels(new Int32Rect(x,y,1,1),p,4,0);
            if(p[3]==0||p.Take(3).Max()<26){caption.Text="Protected outline or clear pixel";return;}
            var hex=$"#{p[2]:X2}{p[1]:X2}{p[0]:X2}";
            int i=rules.FindIndex(r=>r.From==hex);
            if(i<0){
                if(rules.Count>=8){caption.Text="Remove a colour before adding another.";return;}
                i=rules.Count;rules.Add(new(hex,hex,32));
            }
            Select(i);
        };
        Action("Remove colour",()=>{if(list.SelectedIndex>=0)rules.RemoveAt(list.SelectedIndex);Select(rules.Count-1);});
        Action("Clear",()=>{rules.Clear();Select(-1);});
        Action("Load palette",()=>{
            var dialog=new OpenFileDialog{Filter="Material palette|*.json"};
            if(dialog.ShowDialog(this)!=true)return;
            var next=MaterialSwap.Parse(JsonNode.Parse(File.ReadAllText(dialog.FileName)));
            rules.Clear();rules.AddRange(next);Select(rules.Count-1);
        });
        Action("Save palette",()=>{
            var dialog=new SaveFileDialog{Filter="Material palette|*.json",DefaultExt=".json"};
            if(dialog.ShowDialog(this)==true)File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(rules));
        });
        Action("Cancel",()=>DialogResult=false);Action("Apply colours",()=>DialogResult=true);
        Select(rules.Count-1);
    }
}

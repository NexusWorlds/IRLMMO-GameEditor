using Microsoft.Win32;
using IRLMMO.Visuals;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed class GearImportWindow : Window
{
    sealed class PartEdit(BitmapSource original)
    {
        internal BitmapSource Original {get;}=original;
        internal BitmapSource? Artwork;
        internal BitmapSource Source=>Artwork??Original;
        internal string? FileName;
        internal MaterialSwap[] Palette=[];
        internal double X,Y,Scale=100,Angle;
        internal bool Edited(MaterialSwap[]? shared)=>Artwork!=null || (shared??Palette).Length>0 || X!=0 || Y!=0 || Scale!=100 || Angle!=0;
        internal void ResetAlignment(){X=Y=Angle=0;Scale=100;}
    }
    internal GearDraft Draft {get;}
    internal ListBox PartPicker {get;}
    internal Action<string> ImportPart {get;}
    internal Action Prepare {get;}
    internal string Saved {get;private set;}="";
    internal GearImportWindow(string android,AvatarLayer layer){
        var avatarArt=AvatarLayer.Load(android);
        var draft=Draft=new GearDraft(android,layer);
        PartEdit[] edits;
        try{edits=draft.Parts.Select(p=>new PartEdit(avatarArt.Part(layer.Skin,p))).ToArray();}
        catch{draft.Dispose();throw;}
        int active=0;
        bool restoring=false;
        MaterialSwap[]? shared=null;
        Title="Custom equipment  /  "+layer.Name;Width=770;Height=820;MinWidth=530;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new StackPanel{Margin=new Thickness(22)};
        Content=new ScrollViewer{Content=body,Background=Brushes.White,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        T Add<T>(T child) where T:FrameworkElement{child.Margin=new Thickness(0,4,0,4);body.Children.Add(child);return child;}
        var title=Add(new TextBlock{Text="New "+layer.Label+"   /   style "+draft.Style,FontWeight=FontWeights.Bold,FontSize=20});
        var label=Add(new TextBox{MaxLength=48,Padding=new Thickness(6),ToolTip="Name in the asset library"});
        var parts=PartPicker=Add(new ListBox{MaxHeight=144,ToolTip="Switch parts to edit each one. Preview and Save include all edited parts."});
        ScrollViewer.SetHorizontalScrollBarVisibility(parts,ScrollBarVisibility.Disabled);
        var names=draft.Parts;
        var rows=names.Select(name=>{
            var row=new DockPanel();
            var thumb=new Image{Width=46,Height=30,Margin=new Thickness(0,0,10,0)};
            var text=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            row.Children.Add(thumb);row.Children.Add(text);parts.Items.Add(row);
            return (thumb,text);
        }).ToArray();
        parts.SelectedIndex=0;
        var summary=Add(new TextBlock{TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold});
        var open=Add(new Button{Content="Choose PNG or WebP art",Padding=new Thickness(7)});
        var options=Add(new System.Windows.Controls.Primitives.UniformGrid{Columns=3});
        var duplicate=new Button{Content="Restore this part",Padding=new Thickness(6),ToolTip="Discard edits to the selected part only. A shared palette still applies."};
        var swap=new Button{Content="Pick material colours",Padding=new Thickness(6)};
        var page=new ComboBox{ItemsSource=new[]{"Auto / page 1","Start on page 2","Start on page 3","Start on page 4"},SelectedIndex=0};
        options.Children.Add(duplicate);options.Children.Add(swap);options.Children.Add(page);
        var all=Add(new CheckBox{Content="Share this part’s palette across all parts",Visibility=edits.Length>1?Visibility.Visible:Visibility.Collapsed,
            ToolTip="Uncheck to restore the individual palettes."});
        var panel=Add(new Grid{Height=222,Background=new SolidColorBrush(Color.FromRgb(42,52,67)),ClipToBounds=true});
        var reference=new Image{Opacity=.45,IsHitTestVisible=false};panel.Children.Add(reference);
        var art=new Image{IsHitTestVisible=false};panel.Children.Add(art);
        var overlay=Add(new CheckBox{Content="Show original part underneath   /   drag to align, edges crop to the original size",IsChecked=true});
        overlay.Click+=(_,_)=>reference.Opacity=overlay.IsChecked==true?.45:0;
        var pin=Add(new CheckBox{Content="Place attachment point   /   click the artwork where it should meet the template centre"});
        var marker=new TextBlock{Text="+",FontSize=25,FontWeight=FontWeights.Bold,Foreground=Brushes.Gold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed,IsHitTestVisible=false};
        panel.Children.Add(marker);
        pin.Click+=(_,_)=>marker.Visibility=pin.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        Slider SliderRow(string name,double min,double max,double start){
            var row=Add(new DockPanel());
            var text=new TextBlock{Width=130};
            var slider=new Slider{Minimum=min,Maximum=max,Value=start,IsSnapToTickEnabled=true,TickFrequency=1};
            void Update()=>text.Text=name+"   "+slider.Value.ToString("0");
            Update();slider.ValueChanged+=(_,_)=>Update();
            row.Children.Add(text);row.Children.Add(slider);return slider;
        }
        var x=SliderRow("Across",-300,300,0);var y=SliderRow("Up",-300,300,0);
        var size=SliderRow("Scale %",1,400,100);var angle=SliderRow("Rotation °",-180,180,0);
        BitmapSource Render(int index){
            var part=edits[index];
            var (w,h)=draft.Size(index);
            return MaterialSwap.Apply(GearDraft.Fit(part.Source,w,h,part.X,part.Y,part.Scale,part.Angle),shared??part.Palette);
        }
        void Refresh(int i){
            var part=edits[i];
            rows[i].thumb.Source=Render(i);
            rows[i].text.Text=names[i]+(part.Edited(shared)?"   •   Edited":"   •   Original")+(part.FileName==null?"":"   /   "+part.FileName);
        }
        void Draw(){
            if(restoring)return;
            var part=edits[active];
            part.X=x.Value;part.Y=y.Value;part.Scale=size.Value;part.Angle=angle.Value;
            Refresh(active);
            art.Source=rows[active].thumb.Source;
            summary.Text=edits.Count(p=>p.Edited(shared))+" of "+edits.Length+" edited   /   Save creates one style. Unedited parts keep their original art.";
        }
        void ShowPart(){
            if(parts.SelectedIndex<0)return;
            active=parts.SelectedIndex;
            var part=edits[active];
            var (w,h)=draft.Size(active);
            title.Text=layer.Label+"   /   style "+draft.Style+"   /   "+w+" × "+h;
            reference.Source=part.Original;
            title.Text+=draft.Mesh(active)?"   /   inherited mesh":"   /   rigid";
            restoring=true;
            try{x.Value=part.X;y.Value=part.Y;angle.Value=part.Angle;size.Value=part.Scale;}
            finally{restoring=false;}
            Draw();
        }
        void RefreshPalette(){
            for(int i=0;i<edits.Length;i++)if(i!=active)Refresh(i);
            Draw();
        }
        label.Text=layer.Name+" variation";
        bool suggestName=true;
        label.TextChanged+=(_,_)=>suggestName=false;
        duplicate.Click+=(_,_)=>{edits[active]=new PartEdit(edits[active].Original);ShowPart();};
        all.Click+=(_,_)=>{shared=all.IsChecked==true?edits[active].Palette:null;RefreshPalette();};
        swap.Click+=(_,_)=>{
            var part=edits[active];
            var editor=new MaterialsWindow(part.Source,shared??part.Palette){Owner=this};
            if(editor.ShowDialog()!=true)return;
            if(shared!=null)shared=editor.Result;else part.Palette=editor.Result;
            RefreshPalette();
        };
        ShowPart();
        for(int i=1;i<edits.Length;i++)Refresh(i);
        parts.SelectionChanged+=(_,_)=>ShowPart();
        foreach(var control in new[]{x,y,size,angle})control.ValueChanged+=(_,_)=>Draw();
        Point from=default;double dx=0,dy=0;
        panel.MouseLeftButtonDown+=(_,e)=>{
            from=e.GetPosition(panel);dx=x.Value;dy=y.Value;
            if(pin.IsChecked==true && art.Source is BitmapSource frame){
                double ratio=Math.Min(panel.ActualWidth/frame.Width,panel.ActualHeight/frame.Height);
                x.Value=Math.Round(dx+(panel.ActualWidth/2-from.X)/ratio);
                y.Value=Math.Round(dy+(from.Y-panel.ActualHeight/2)/ratio);
            }else panel.CaptureMouse();
        };
        panel.MouseLeftButtonUp+=(_,_)=>panel.ReleaseMouseCapture();
        panel.MouseMove+=(_,e)=>{
            if(!panel.IsMouseCaptured||art.Source is not BitmapSource frame)return;
            var ratio=Math.Min(panel.ActualWidth/frame.Width,panel.ActualHeight/frame.Height);
            var delta=e.GetPosition(panel)-from;
            x.Value=Math.Round(dx+delta.X/ratio);y.Value=Math.Round(dy-delta.Y/ratio);
        };
        var actions=Add(new System.Windows.Controls.Primitives.UniformGrid{Rows=1});
        Button Action(string text){var b=new Button{Content=text,Padding=new Thickness(6)};actions.Children.Add(b);return b;}
        Action("Reset alignment").Click+=(_,_)=>{edits[active].ResetAlignment();ShowPart();};
        var preview=Action("Preview on avatar");var save=Action("Save new style");
        var status=Add(new TextBlock{Text="This creates a new local style. Rebuild both avatar packs before assigning it to live equipment.",TextWrapping=TextWrapping.Wrap});
        ImportPart=file=>{
            edits[active]=new PartEdit(edits[active].Original){Artwork=GearDraft.Read(file),FileName=Path.GetFileName(file)};
            if(suggestName){label.Text=Path.GetFileNameWithoutExtension(file);suggestName=false;}
            ShowPart();status.Text="Switch parts to continue editing or preview the whole style.";
        };
        open.Click+=(_,_)=>{
            var dialog=new OpenFileDialog{Filter="Artwork|*.png;*.webp"};
            if(dialog.ShowDialog(this)!=true)return;
            try{ImportPart(dialog.FileName);}catch(Exception ex){status.Text=ex.Message;}
        };
        Prepare=()=>{
            draft.FirstPage=page.SelectedIndex;
            var replacements=Enumerable.Range(0,edits.Length).Where(i=>edits[i].Edited(shared)).ToDictionary(i=>i,Render);
            if(replacements.Count==0)replacements.Add(active,Render(active));
            draft.Prepare(label.Text,replacements);
        };
        bool busy=false;
        async Task Process(bool commit){
            if(busy)return;
            if(commit && MessageBox.Show(this,"Add this style to the Android source atlas and update its reviewed pack hash? A local backup will be saved.","Save new style",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            busy=true;body.IsEnabled=false;status.Text="Checking the avatar pack…";
            try{
                Prepare();
                await Task.Run(draft.Animate);
                AvatarPreview.Invalidate();
                var avatar=AvatarPreview.Load(draft.Stage);
                var custom=AvatarLayer.Catalogue(avatar).Single(l=>l.Skin==draft.Skin);
                using(var motion=new GearMotion(android,custom,draft.Pack))await motion.Frame("Idle",false,null);
                if(commit){
                    var backup=await Task.Run(draft.Save);
                    Saved=custom.Name+" ("+custom.Key+" "+custom.Style+"). Icon in "+draft.IconFile+". Backup in "+backup;
                    busy=false;DialogResult=true;
                }else{
                    new EquipmentStudio(android,avatar,custom,custom.Name,null,previewOnly:true){Owner=this,PreviewPack=draft.Pack}.ShowDialog();
                    status.Text="Preview only. Your source files are unchanged.";
                }
            }catch(Exception ex){status.Text=ex.Message;}
            finally{busy=false;body.IsEnabled=true;}
        }
        save.Click+=async(_,_)=>await Process(true);preview.Click+=async(_,_)=>await Process(false);
        Closing+=(_,e)=>e.Cancel=busy;
        Closed+=(_,_)=>{AvatarPreview.Invalidate();draft.Dispose();};
    }
}

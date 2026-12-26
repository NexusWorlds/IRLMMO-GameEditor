using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;
internal partial class SeasonWorkspace
{
    readonly HashSet<TextBox> invalidFestival=[];
    int festivalStage;
    void StyleFestival(ProjectRules? project){
        var panel=FestivalFields.Children;
        panel.Clear();FestivalSample.Children.Clear();invalidFestival.Clear();
        void Label(string s,int size=14)=>panel.Add(new TextBlock{Text=s,TextWrapping=TextWrapping.Wrap,FontSize=size,Margin=new Thickness(2,9,3,3)});
        if(project==null){Label("Sync or add a community project to edit its invitation.",17);return;}
        var f=project.Festival;
        Label("Festival invitation",21);
        Label("Use the same edition to keep all progress. The preview uses sample values. Set dates on Schedule and Celebration (Vancouver) on Community project. For layout, open Projects and Progress in the UI Editor.");
        var phases=new[]{"Opening","10%","25%","50%","75%","100% • awaiting lighting","Celebration"};
        var select=new ComboBox{ItemsSource=phases,SelectedIndex=festivalStage,Padding=new Thickness(6),Margin=new Thickness(0,4,0,6)};
        var sample=new StackPanel();FestivalSample.Children.Add(select);FestivalSample.Children.Add(sample);
        void Preview(){
            sample.Children.Clear();
            int i=festivalStage;
            static Brush B(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            var gold=B(f.Gold);var stack=new StackPanel{Margin=new Thickness(10)};
            sample.Children.Add(new Border{Background=B(f.Background),BorderBrush=gold,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(18),Child=stack});
            TextBlock Text(string s,Brush ink,int size=14)=>new(){Text=s,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,Foreground=ink,FontSize=size,FontWeight=size>15?FontWeights.Bold:FontWeights.Normal,Margin=new Thickness(3,4,3,4)};
            stack.Children.Add(Text(f.Heading,gold,20));
            var art=new DrawingGroup();
            using(var dc=art.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,300,142));
                void Sprite(string name,double x,double y,double w,double h){
                    if(name=="tree"){ProjectDesigner.Tree(dc,x,y,w,new[]{0,10,25,50,75,75,100}[i]);return;}
                    using var file=typeof(ProjectDesigner).Assembly.GetManifestResourceStream("tree."+name+".png")!;
                    BitmapSource image=BitmapDecoder.Create(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                    if(name=="star")image=new CroppedBitmap(image,new Int32Rect(92,0,92,76));
                    dc.DrawImage(image,new Rect(x,y,w,h));
                }
                Sprite(f.Trim,0,0,92,46);Sprite(f.Trim,208,0,92,46);
                Sprite(f.Pictures[i],96,1,108,108);
                for(int k=0;k<f.Snow;k++)dc.DrawEllipse(Brushes.White,null,new Point(k*73%300,k*43%140),1.3,1.3);
            }
            stack.Children.Add(new Image{Source=new DrawingImage(art),Height=142});
            stack.Children.Add(Text(f.Headlines[i],gold,17));stack.Children.Add(Text(f.Stories[i],Brushes.White));
            stack.Children.Add(Text("Community Spirit   •   "+new[]{0,10,25,50,75,100,100}[i]+"%",Brushes.LightCyan));
            stack.Children.Add(new Border{Background=B(f.Ribbon),CornerRadius=new CornerRadius(9),Child=Text(string.Join("    ",f.Navigation),Brushes.White)});
            stack.Children.Add(Text(f.Guide,gold));
            stack.Children.Add(new Border{Background=B(f.Paper),CornerRadius=new CornerRadius(9),Child=Text(f.Invitation+"\n"+string.Join("\n",f.Dates),Brushes.SaddleBrown)});
            stack.Children.Add(Text("Celebration preview",gold,16));
            var parcel=new DrawingGroup();
            using(var dc=parcel.Open()){
                using var src=typeof(ProjectDesigner).Assembly.GetManifestResourceStream("tree."+f.Parcel+".png")!;
                BitmapSource image=BitmapDecoder.Create(src,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                if(f.Parcel=="star")image=new CroppedBitmap(image,new Int32Rect(92,0,92,76));
                dc.DrawImage(image,new Rect(0,0,80,80));
            }
            stack.Children.Add(new Image{Source=new DrawingImage(parcel),Height=f.GiftScale*.65,RenderTransform=new TranslateTransform(f.GiftOffset*2,0)});
            stack.Children.Add(Text(f.GiftTag.Replace("{name}","Rowan")+"\n"+f.GiftNote,gold));
        }
        select.SelectionChanged+=(_,_)=>{festivalStage=select.SelectedIndex;Preview();};
        void Field(string title,string value,Func<string,bool> change,int max=65){
            Label(title);
            var box=new TextBox{Text=value,MaxLength=max,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(5)};
            box.TextChanged+=(_,_)=>{
                dirty=true;
                if(!string.IsNullOrWhiteSpace(box.Text)&&change(box.Text)){invalidFestival.Remove(box);box.Background=WebsiteTheme.Field;Preview();}
                else{box.Background=WebsiteTheme.Solid(0x672C3C);invalidFestival.Add(box);}
            };
            panel.Add(box);
        }
        void Choice(string title,string value,Action<string> set,string[] choices){
            Label(title);
            var box=new ComboBox{ItemsSource=choices,SelectedItem=value,Padding=new Thickness(4)};
            box.SelectionChanged+=(_,_)=>{if(box.SelectedItem is string s){set(s);dirty=true;Preview();}};
            panel.Add(box);
        }
        void Words(string title,string start,Action<string> set,int max=65)=>Field(title,start,s=>{set(s);return true;},max);
        void Number(string title,int value,Action<int> set,int min,int max)=>Field($"{title} ({min} to {max})",value.ToString(),s=>{if(!int.TryParse(s,out int n)||n<min||n>max)return false;set(n);return true;});
        void Tint(string title,string color,Action<string> set)=>Field(title+"  #RRGGBB",color,s=>{if(!System.Text.RegularExpressions.Regex.IsMatch(s,"^#[0-9a-fA-F]{6}$"))return false;set(s);return true;},7);
        Words("Heading",f.Heading,s=>f.Heading=s);
        for(int n=0;n<7;n++){
            int i=n;
            Label(phases[i],17);
            Words("Headline",f.Headlines[i],s=>{f.Headlines[i]=s;select.SelectedIndex=i;},56);
            Words("Story",f.Stories[i],s=>{f.Stories[i]=s;select.SelectedIndex=i;},300);
            Choice("Picture",f.Pictures[i],s=>{f.Pictures[i]=s;select.SelectedIndex=i;},FestivalStyle.Art);
        }
        Label("Invitation and standings",18);
        Words("Invitation",f.Invitation,s=>f.Invitation=s);
        for(int n=0;n<4;n++){int i=n;Words(new[]{"Opening","Lighting","Celebration","Closing"}[i],f.Dates[i],s=>f.Dates[i]=s,30);}
        Words("Activity guide",f.Guide,s=>f.Guide=s);
        Words("Player banner",f.Players,s=>f.Players=s);
        Words("Guild banner",f.Guilds,s=>f.Guilds=s);
        for(int n=0;n<3;n++){
            int i=n;
            Words(new[]{"Festival","Donate","Standings"}[i]+" button",f.Navigation[i],s=>f.Navigation[i]=s,16);
            Choice("Icon",f.Symbols[i],s=>f.Symbols[i]=s,FestivalStyle.Icons);
        }
        Label("Artwork and colors",18);
        var art=FestivalStyle.Art.Skip(1).ToArray();
        Choice("Corner decoration",f.Trim,s=>f.Trim=s,art);
        Tint("Background",f.Background,s=>f.Background=s);Tint("Gold details",f.Gold,s=>f.Gold=s);
        Tint("Ribbon",f.Ribbon,s=>f.Ribbon=s);Tint("Invitation paper",f.Paper,s=>f.Paper=s);
        Number("Snowflakes",f.Snow,n=>f.Snow=n,0,60);
        Label("Personal present",18);
        Choice("Present artwork",f.Parcel,s=>f.Parcel=s,art);
        Words("Tag including {name}",f.GiftTag,s=>f.GiftTag=s);
        Words("Message",f.GiftNote,s=>f.GiftNote=s);
        Number("Size %",f.GiftScale,n=>f.GiftScale=n,65,150);Number("Horizontal offset %",f.GiftOffset,n=>f.GiftOffset=n,-30,30);
        Number("Sparkles",f.Sparkles,n=>f.Sparkles=n,0,48);Number("Reveal time in ms",f.RevealMs,n=>f.RevealMs=n,600,4000);
        Preview();
    }
}

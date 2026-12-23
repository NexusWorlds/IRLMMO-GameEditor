using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

internal sealed record LayerStyle(string Fill,string Stroke,string Ink,double Line,double Radius,double Opacity)
{
    internal static LayerStyle From(LayoutPart p)=>new(p.Fill,p.Stroke,p.Ink,p.Line,p.Radius,p.Opacity);
    internal void Apply(LayoutPart p)=>(p.Fill,p.Stroke,p.Ink,p.Line,p.Radius,p.Opacity)=(Fill,Stroke,Ink,Line,Radius,Opacity);
    internal bool Valid=>Line is >=0 and <=100 && Radius is >=0 and <=4096 && Opacity is >=0 and <=1 &&
        new[]{Fill,Stroke,Ink}.All(s=>s!=null && Regex.IsMatch(s,@"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"));
}

internal sealed class StyleLibrary(string file)
{
    internal static readonly Dictionary<string,LayerStyle> Defaults=new(StringComparer.OrdinalIgnoreCase){
        ["Game window"]=new("#161D1F","#B2914C","#FFE4A4",2,18,1),
        ["Trophy card"]=new("#31262B","#694D38","#FFD775",1,10,1),
        ["Confirm button"]=new("#47754A","#DAB55C","#FFFFFF",1,10,1),
        ["Health bar"]=new("#121618","#141A1B","#48E081",0,3,1),
        ["Resource bar"]=new("#121618","#141A1B","#61B9FF",0,3,1),
        ["Gold text"]=new("#00000000","#FFFFFF","#FFD775",0,0,1)
    };
    internal Dictionary<string,LayerStyle> Custom {get;private set;}=new(StringComparer.OrdinalIgnoreCase);
    internal void Load()
    {
        if(!File.Exists(file))return;
        var entries=JsonSerializer.Deserialize<Dictionary<string,LayerStyle>>(File.ReadAllText(file),CombatLayout.Json);
        if(entries==null || entries.Any(x=>!ValidName(x.Key) || x.Value==null || !x.Value.Valid))
            throw new InvalidDataException("Check your appearance presets in "+file);
        Custom=new(entries,StringComparer.OrdinalIgnoreCase);
    }
    private static bool ValidName(string name)=>!string.IsNullOrWhiteSpace(name) && name.Length<=60 && !Defaults.ContainsKey(name);
    internal void Store(string name,LayerStyle? style)
    {
        name=name.Trim();
        if(!ValidName(name) || style is {Valid:false})throw new InvalidDataException("Choose a unique name of up to 60 characters. Built-in names are reserved.");
        var next=new Dictionary<string,LayerStyle>(Custom,StringComparer.OrdinalIgnoreCase);
        if(style==null)next.Remove(name);else next[name]=style;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(next,CombatLayout.Json));
            File.Move(temp,file,true);Custom=next;
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

public partial class MainWindow
{
    private sealed partial class CombatDesigner
    {
        private readonly StyleLibrary styles=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "IRLMMO","GameEditor","appearance-presets.json"));
        private bool stylesLoaded;
        private void PresetPicker(LayoutPart p)
        {
            if(!stylesLoaded)
            {
                try {styles.Load();stylesLoaded=true;}
                catch(Exception e){fields.Children.Add(Label("Cannot load presets. "+e.Message));return;}
            }
            var options=styles.Custom.OrderBy(pair=>pair.Key).Concat(StyleLibrary.Defaults).ToList();
            var box=new ComboBox{Margin=new(2),Padding=new(4,3,4,3),MaxDropDownHeight=282,
                ToolTip="Choose a preset to apply its colours, border, corner radius and opacity. Undo with Ctrl+Z."};
            box.Items.Add("Apply appearance preset…");
            foreach(var (name,style) in options)
            {
                var chip=new Border{Width=30,Height=17,CornerRadius=new(Math.Min(style.Radius,6)),BorderBrush=CombatCanvas.Brush(style.Stroke),
                    Background=CombatCanvas.Brush(style.Fill),BorderThickness=new(Math.Min(style.Line,3)),VerticalAlignment=VerticalAlignment.Center,
                    Child=new Border{Background=CombatCanvas.Brush(style.Ink),Margin=new(6,4,6,4)}};
                box.Items.Add(Row(chip,Label(name)));
            }
            box.SelectedIndex=0;
            box.SelectionChanged+=(_,_)=>{
                if(box.SelectedIndex<1)return;
                var preset=options[box.SelectedIndex-1];
                if(preset.Value!=LayerStyle.From(p))Edit(()=>preset.Value.Apply(p));
            };
            fields.Children.Add(box);
            fields.Children.Add(Row(Btn("Save preset…","Save this style for other layers and layouts.",()=>ManageStyles(p,false)),
                Btn("Manage…","Replace or delete a saved preset.",()=>ManageStyles(p,true))));
        }
        private void ManageStyles(LayoutPart p,bool manage)
        {
            var body=new StackPanel{Margin=new(16)};
            var dialog=new Window{Title=manage?"Manage appearance presets":"Save appearance preset",Owner=owner,Content=body,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=355,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize};
            body.Children.Add(Label("From "+p.Name,true));
            body.Children.Add(Label("Copies fill, border and text or bar colours, border width, corner radius and opacity. Existing layers keep their own styles."));
            var name=new TextBox{MaxLength=60,Margin=new(3)};
            var saved=new ComboBox{ItemsSource=styles.Custom.Keys.Order().ToList(),SelectedIndex=0,Margin=new(3)};
            void SavePreset(bool remove)
            {
                string key=manage?saved.SelectedItem as string??"":name.Text.Trim();
                if(key==""){MessageBox.Show(dialog,"Choose a preset name.");return;}
                if(styles.Custom.ContainsKey(key) && MessageBox.Show(dialog,(remove?"Delete ":"Replace ")+key+"?",
                    "Appearance presets",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                try {styles.Store(key,remove?null:LayerStyle.From(p));dialog.DialogResult=true;}
                catch(Exception e){MessageBox.Show(dialog,e.Message);}
            }
            if(manage)
            {
                if(styles.Custom.Count==0){status.Text="Use Save preset to create your first custom style.";return;}
                body.Children.Add(saved);
                body.Children.Add(Row(Btn("Replace with current","Update the saved style from this layer.",()=>SavePreset(false)),
                    Btn("Delete","Delete the preset only.",()=>SavePreset(true))));
            }
            else
            {
                body.Children.Add(Label("Preset name"));body.Children.Add(name);
                var save=Btn("Save preset","Store the current layer's appearance.",()=>SavePreset(false));
                save.IsDefault=true;body.Children.Add(save);dialog.Loaded+=(_,_)=>name.Focus();
            }
            if(dialog.ShowDialog()==true)Properties();
        }
    }
}

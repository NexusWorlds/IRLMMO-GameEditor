using IRLMMO.Visuals;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal sealed class ActorStage(ImageSource artwork) : FrameworkElement
{
    internal ActorPainter? Particles;
    internal bool Behind;
    internal double Side=>Math.Min(ActualWidth,ActualHeight)*.72;
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(22,39,58)),null,new Rect(RenderSize),8,8);
        double r=artwork.Width/Math.Max(1,artwork.Height),w=Side*Math.Min(1,r),h=Side/Math.Max(1,r);
        if(w<=0 || h<=0)return;
        var box=new Rect((ActualWidth-w)/2,(ActualHeight-h)/2,w,h);
        Particles?.Layer(dc,box,Environment.TickCount64,true);
        dc.DrawImage(artwork,box);
        Particles?.Layer(dc,box,Environment.TickCount64,false);
    }
}

internal sealed class ActorStudio : Window
{
    internal readonly EffectControls Controls=new(false);
    internal readonly ActorStage Stage;
    internal ActorEffect? Selection=>Controls.Value;
    internal ActorStudio(string name,ImageSource image,ActorEffect? original,bool shared,string? file=null)
    {
        Title="Animated effects";Width=880;Height=690;MinWidth=710;MinHeight=530;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background = WebsiteTheme.Card;FontSize=14;
        var root=new DockPanel{Margin=new Thickness(18)};
        Content=root;
        void Dock(UIElement e,System.Windows.Controls.Dock dock){DockPanel.SetDock(e,dock);root.Children.Add(e);}
        Dock(new TextBlock{Text=name,FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,6)},System.Windows.Controls.Dock.Top);
        Dock(new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,13),Text=shared?
            "Shared artwork. This change affects every actor using this visual key. Rebuild both clients to distribute it.":
            "This effect belongs to this NPC. Save the record as a draft until server support is installed."},System.Windows.Controls.Dock.Top);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        Dock(footer,System.Windows.Controls.Dock.Bottom);
        var panel=new StackPanel{Margin=new Thickness(12,0,0,0)};
        Dock(new ScrollViewer{Width=328,Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},System.Windows.Controls.Dock.Right);
        var frame=new DockPanel();
        var label=new TextBlock{Text="Animated effect on a still image. Final placement depends on the actor frame.",FontSize=12,
            TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)};
        DockPanel.SetDock(label,System.Windows.Controls.Dock.Bottom);frame.Children.Add(label);
        Stage=new ActorStage(image){ClipToBounds=true,Cursor=System.Windows.Input.Cursors.SizeAll};
        frame.Children.Add(Stage);root.Children.Add(frame);
        Button ActionButton(string text)=>new(){Content=text,Padding=new Thickness(12,6,12,6),Margin=new Thickness(3)};
        var reset=ActionButton("Remove effect");
        var close=ActionButton("Cancel");close.IsCancel=true;
        var apply=ActionButton(shared?"Update artwork…":"Apply to NPC");apply.Click+=(_,_)=>DialogResult=true;
        footer.Children.Add(reset);footer.Children.Add(close);footer.Children.Add(apply);
        var presets=new GearPresets(file??GearPresets.Location);
        var names=new ComboBox{Margin=new Thickness(4),Padding=new Thickness(5)};
        var nameBox=new TextBox{Margin=new Thickness(4),Padding=new Thickness(5),MaxLength=48,ToolTip="New effect preset name"};
        var save=ActionButton("Save copy");
        var row=new DockPanel();DockPanel.SetDock(save,System.Windows.Controls.Dock.Right);row.Children.Add(save);row.Children.Add(nameBox);
        panel.Children.Add(new TextBlock{Text="Saved effects",FontWeight=FontWeights.SemiBold});
        panel.Children.Add(names);panel.Children.Add(row);panel.Children.Add(Controls);
        var values=SeasonalLibrary.ForActors(presets);
        names.ItemsSource=values.Keys.ToArray();
        reset.Click+=(_,_)=>Select(null);
        names.SelectionChanged+=(_,_)=>{if(names.SelectedItem is string key)Select(values[key]);};
        save.Click+=(_,_)=>{
            if(Selection==null)return;
            try {
                var key=nameBox.Text.Trim();presets.Change(key,EquipmentProfile.Plain with{Effect=Selection});
                values[key]=Selection;names.ItemsSource=values.Keys.ToArray();names.SelectedItem=key;nameBox.Clear();
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Save effect");}
        };
        void ShowEffect(ActorEffect? value){
            Stage.Particles=value==null?null:new(value);Stage.Behind=value?.Behind==true;Stage.InvalidateVisual();
            save.IsEnabled=value!=null && Controls.Valid;
            if(names.SelectedItem is string key && values[key]!=value)names.SelectedIndex=-1;
        }
        void Select(ActorEffect? p){Controls.Set(p);ShowEffect(Controls.Value);}
        Controls.Validation+=ok=>{apply.IsEnabled=ok;save.IsEnabled=ok && Selection!=null;};
        Controls.Edited+=ShowEffect;
        Controls.DragOn(Stage,()=>Stage.Side/200,()=>false);
        Select(original);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        timer.Tick+=(_,_)=>{if(Selection!=null && IsVisible && WindowState!=WindowState.Minimized)Stage.InvalidateVisual();};
        Loaded+=(_,_)=>timer.Start();Closed+=(_,_)=>timer.Stop();
    }
}

internal sealed class CreatureEffectEdit(string path,string key,string? backupPath=null)
{
    private readonly byte[] original=File.ReadAllBytes(path);
    private JsonObject Entry(JsonNode data)=>data["entries"]!.AsArray().OfType<JsonObject>().Concat((data["variants"] as JsonArray??new JsonArray()).OfType<JsonObject>())
        .Single(row=>row["visualAssetKey"]?.GetValue<string>()==key);
    internal ActorEffect? Current=>ActorEffect.Read(Entry(JsonNode.Parse(original)!)["actorEffect"]);
    internal void Save(ActorEffect? effect)
    {
        var doc=JsonNode.Parse(original)!;
        var row=Entry(doc);
        if(effect==null)row.Remove("actorEffect");
        else {
            if(!Publishing.EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(effect)))throw new InvalidDataException("Invalid effect.");
            row["actorEffect"]=JsonSerializer.SerializeToNode(effect);
        }
        Commit(doc);
    }
    internal void Duplicate(string id,string label,MaterialSwap[] swaps,int size,ActorEffect? fx){
        var doc=JsonNode.Parse(original)!;
        var parent=Entry(doc);
        var source=parent["variantOf"]?.ToString()??key;
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[a-z0-9_]{1,48}$") || label.Trim().Length is <1 or >64 || size is <50 or >175)
            throw new InvalidDataException("Use a display name and a short ID containing lowercase letters, numbers or underscores.");
        string next=source.Split('.')[0]+".custom."+id;
        var variants=(doc["variants"]??=new JsonArray()).AsArray();
        if(variants.Concat(doc["entries"]!.AsArray()).Any(r=>r?["visualAssetKey"]?.ToString()==next))throw new InvalidDataException("That visual key is taken.");
        var materials=JsonSerializer.SerializeToNode(swaps);
        MaterialSwap.Parse(materials);
        if(fx!=null && !Publishing.EquipmentArt.ValidEffect(JsonSerializer.SerializeToElement(fx)))throw new InvalidDataException("Invalid effect.");
        variants.Add(new JsonObject{["variantOf"]=source,["visualAssetKey"]=next,["displayName"]=label.Trim(),
            ["sizePercent"]=size,["materials"]=materials,["actorEffect"]=JsonSerializer.SerializeToNode(fx)});
        Commit(doc);
    }
    void Commit(JsonNode doc){
        if(!File.ReadAllBytes(path).SequenceEqual(original))throw new IOException("Catalogue changed. Reopen the artwork before saving.");
        var backup=backupPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","GameEditor","visual-backups");
        backup=Path.GetFullPath(backup);
        Directory.CreateDirectory(backup);
        var token=Guid.NewGuid().ToString("N");
        string tmp=path+"."+token+".tmp";
        try {
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(doc,new JsonSerializerOptions{WriteIndented=true}));
            File.WriteAllBytes(Path.Combine(backup,"creature_visual_catalog-"+token+".json"),original);
            if(!File.ReadAllBytes(path).SequenceEqual(original))throw new IOException("Catalogue changed. Reopen the artwork before saving.");
            File.Replace(tmp,path,null);
        } finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
}

public partial class MainWindow
{
    private void CreatureEffects(AuditRow row)
    {
        if(row.Value is not AuditVisual v || (v.Renderer=="sprite_sheet"?v.Preview():row.Picture) is not {} image)
            throw new InvalidDataException("Choose an actor with a local preview image.");
        var edit=new CreatureEffectEdit(Path.Combine(v.Root,"creatures","creature_visual_catalog.json"),v.VisualAssetKey);
        var win=new ActorStudio(row.Name+"   /   "+v.VisualAssetKey,image,edit.Current,true){Owner=this};
        if(win.ShowDialog()!=true || win.Selection==edit.Current)return;
        if(MessageBox.Show(this,"Change the shared Android catalogue for "+v.VisualAssetKey+"? Every use of this artwork will change in the next synced builds.",
            "Update shared artwork",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        edit.Save(win.Selection);
        Status.Text="Saved "+v.VisualAssetKey+". Sync Windows and rebuild both clients to distribute the catalogue.";
    }

    private void AddNpcEffect(StackPanel panel,Npc npc,Image image)
    {
        var look=npc.Appearance;
        var button=Button("Animated effects",()=>RunFileAction(()=>{
            if(image.Source==null)throw new InvalidDataException("Choose the Android project to preview this NPC.");
            var current=look.AdditionalFields?.TryGetValue("actorEffect",out var fx)==true?
                ActorEffect.Read(JsonNode.Parse(fx.GetRawText())):null;
            var win=new ActorStudio(npc.Name,image.Source,current,false){Owner=this};
            if(win.ShowDialog()!=true)return;
            if(win.Selection==null)look.AdditionalFields?.Remove("actorEffect");
            else (look.AdditionalFields??=new())["actorEffect"]=JsonSerializer.SerializeToElement(win.Selection);
            Status.Text="NPC effect changed. Save the record to keep the draft.";
        }));
        panel.Children.Add(button);
    }
}

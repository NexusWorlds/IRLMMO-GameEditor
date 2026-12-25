using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal partial class SeasonWorkspace : UserControl
{
    readonly string? android;
    readonly string drafts;
    readonly Func<ContentSnapshot> snapshot;
    SeasonDefinition doc = Festival();
    string? file;
    bool dirty;
    string Key => SeasonDefinition.Keys[Math.Max(0,Keys.SelectedIndex)];

    internal SeasonWorkspace(string? android, string drafts, Func<ContentSnapshot> snapshot)
    {
        InitializeComponent();
        this.android = android;
        this.drafts = Path.Combine(drafts,"SeasonalEvents");
        this.snapshot = snapshot;
        foreach (var box in new[]{EventName, EventId,StartTime,EndTime}) box.TextChanged += (_,_) => dirty=true;
        foreach (var box in new[]{EnabledFlag,Staff,World,Home,Guild}) box.Click += (_,_) => dirty=true;
        foreach (var date in new[]{Start,End}) {
            date.SelectedDateChanged += (_,_) => dirty=true;
            date.DateValidationError += (_,_) => Status.Text="Choose a valid calendar date.";
        }
        Snow.ValueChanged += (_,_) => dirty=true;
        Kind.ItemsSource=SeasonDefinition.Kinds.Where(k=>k!="Dungeon").ToArray();
        InitSeasonMaps();
        Kind.SelectedIndex=0;
        BuildSeasonGuide();
        ShowEvent(doc,null);
        foreach (var box in new[]{EventId,StartTime,EndTime}) box.TextChanged+=(_,_)=>UpdateGuildStatus();
        foreach (var box in new[]{EnabledFlag,Staff}) box.Click+=(_,_)=>UpdateGuildStatus();
        foreach (var date in new[]{Start,End}) date.SelectedDateChanged+=(_,_)=>UpdateGuildStatus();
        initialPreset=true;
        UpdateSeasonHeader();
        Loaded+=OnSeasonLoaded;
        Tabs.SelectionChanged+=(_,args)=>{if(args.OriginalSource==Tabs&&Tabs.SelectedIndex==2)UpdateGuildStatus();};
        EventName.TextChanged+=(_,_)=>UpdateSeasonHeader();
    }

    internal Dictionary<string,SeasonDefinition>? LocalEvents {get;init;}
    internal Action? WorkspaceChanged {get;init;}
    string? savedId;
    bool publishingSeason;
    void OpenLocal(string id){
        ShowEvent(Copy(LocalEvents![id]),null);
        savedId=id;
        newSeason=doc.ServerRevision==null;
        RememberId?.Invoke(id);
        UpdateSeasonHeader();
        Status.Text="Pending workspace changes. Publish to update the server.";
    }
    internal void SaveToWorkspace(){
        if(!dirty||loadingSeason||LocalEvents==null)return;
        Collect();
        if(savedId!=doc.Id&&savedId!=null)LocalEvents.Remove(savedId);
        if(Publications.TryGetValue(doc.Id,out var read)&&WorkspaceState.Hash(read.Event)==WorkspaceState.Hash(doc))
            LocalEvents.Remove(doc.Id);
        else LocalEvents[doc.Id]=Copy(doc);
        savedId=doc.Id;
        RememberId?.Invoke(doc.Id);
        WorkspaceChanged?.Invoke();
        dirty=false;
    }
    internal bool CanLeave(){
        if(loadingSeason||publishingSeason)return false;
        if(!dirty)return true;
        try{SaveToWorkspace();if(!dirty)return true;}
        catch(Exception ex){Status.Text=ex.Message;}
        if(MessageBox.Show("These seasonal fields could not be saved. Discard incomplete changes?\n"+Status.Text,
            "Seasonal Events",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        dirty=false;
        return true;
    }

    void Try(Action action)
    {
        try { action(); }
        catch (Exception e) { Status.Text=e.Message; }
    }

    internal void ShowEvent(SeasonDefinition value,string? path)
    {
        savedId=null;
        initialPreset=false;
        ProjectMeter.Visibility=Visibility.Collapsed;
        ServerHeading.Text="Local copy";
        ServerNote.Text="Reload from server to load the published event. Refresh progress keeps your edits.";
        guildSnapshot=null;
        doc=value;
        ShowFestivalQuests();
        newSeason=false;
        ShowProject();
        ShowGuildProject();
        file=path;
        EventName.Text=doc.Title;
        EventId.Text=doc.Id;
        EnabledFlag.IsChecked=doc.Enabled;
        Staff.IsChecked=doc.StaffOnly;
        Start.SelectedDate=VancouverClock.Display(doc.StartsUtc)?.Date;
        End.SelectedDate=VancouverClock.Display(doc.EndsUtc)?.Date;
        StartTime.Text=VancouverClock.Display(doc.StartsUtc)?.ToString("HH:mm") ?? "00:00";
        EndTime.Text=VancouverClock.Display(doc.EndsUtc)?.ToString("HH:mm") ?? "00:00";
        Snow.Value=doc.Snow;
        World.IsChecked=doc.World;
        Home.IsChecked=doc.Home;
        Guild.IsChecked=doc.Guild;
        ShowNonMapLinks();
        Tabs.SelectedIndex=0;
        Status.Text=$"{doc.Status(DateTime.UtcNow)}  ·  {path ?? "Local draft"}";
        RefreshArt(0);
        dirty=false;
        UpdateSeasonHeader();
        GuildScroll.ScrollToTop();
        UpdateGuildStatus();
    }

    static DateTime? Date(DatePicker date,TextBox time,DateTime? original)
    {
        if(date.SelectedDate is not DateTime day) return null;
        if(!TimeOnly.TryParseExact(time.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var clock))
            throw new InvalidDataException("Enter a time such as 08:30 or 17:00.");
        try{return VancouverClock.ToUtc(day.Date+clock.ToTimeSpan(),original);}
        catch(ArgumentException ex){throw new InvalidDataException(ex.Message,ex);}
    }

    void Collect()
    {
        if(doc.ServerRevision!=null&&EventId.Text.Trim()!=doc.Id)throw new InvalidDataException("Start a new event to use another event ID.");
        CollectFestivalQuests();
        CheckProjectFields();
        CheckGuildProject();
        doc.Title=EventName.Text.Trim();
        doc.Id=EventId.Text.Trim();
        doc.Enabled=EnabledFlag.IsChecked==true;
        doc.StaffOnly=Staff.IsChecked==true;
        doc.StartsUtc=Date(Start,StartTime,doc.StartsUtc);
        doc.EndsUtc=Date(End,EndTime,doc.EndsUtc);
        doc.Snow=(int)Snow.Value;
        doc.World=World.IsChecked==true;
        doc.Home=Home.IsChecked==true;
        doc.Guild=Guild.IsChecked==true;
        if(doc.Id=="frostlight" && doc.QuestBook==null)SeasonalQuests.Prepare(doc,snapshot());
        doc.Validate();
    }
    void CheckTime(object sender,RoutedEventArgs e) => Try(() => {
        Collect();
        Status.Text=$"Draft at {VancouverClock.Local(DateTimeOffset.UtcNow):yyyy-MM-dd HH:mm} Vancouver  ·  {doc.Status(DateTime.UtcNow)}";
    });
    void NewEvent(object sender,RoutedEventArgs e)
    {
        if(!CanLeave()) return;
        Try(()=>StartPreset(Preset.SelectedIndex,DateTime.UtcNow));
    }
    void Export(object sender,RoutedEventArgs e) => Try(() => {
        Collect();
        var picker=new SaveFileDialog{FileName=doc.Id+".season.zip",Filter="Server import|*.zip"};
        if(picker.ShowDialog()==true) Status.Text=doc.Export(picker.FileName)+"  ·  Local export only";
    });
    void ChooseKind(object sender,SelectionChangedEventArgs e)
    {
        var data=snapshot();
        IEnumerable<ContentRecord> records=Kind.SelectedItem switch {
            "Quest"=>data.Quests, "NPC" or "Vendor"=>data.Npcs,"Reward item"=>data.Items,
            "World boss"=>data.Enemies, _=>[]
        };
        Target.ItemsSource=records.Select(r=>r.Id+"  ·  "+r.CatalogueName).Order().ToArray();
        Target.Text="";
    }
    void Link(object sender,RoutedEventArgs e) => Try(() => {
        var link=new SeasonLink((string)Kind.SelectedItem,Target.Text.Split("  ·  ")[0].Trim());
        if(!System.Text.RegularExpressions.Regex.IsMatch(link.Id,@"\A[A-Za-z0-9_.:-]{1,128}\z"))
            throw new InvalidDataException("Choose a record or enter a stable content ID.");
        if(doc.Links.Contains(link)) return;
        doc.Links.Add(link);
        ShowNonMapLinks();
        dirty=true;
        Status.Text=$"{doc.Links.Count} links  ·  Server validation required";
    });
    void Unlink(object sender,RoutedEventArgs e)
    {
        if(Links.SelectedItem is not SeasonLink link) return;
        doc.Links.Remove(link);
        ShowNonMapLinks();
        dirty=true;
        Status.Text=$"{doc.Links.Count} links";
    }
    internal BitmapSource BaseImage(string key)
    {
        if(android==null) throw new InvalidDataException("Select the Android project in Asset Library to preview base images.");
        var dir=Path.Combine(android,"app","src","main","res","drawable-nodpi");
        return SeasonDefinition.Read(File.ReadAllBytes(Path.Combine(dir,key+(key.StartsWith("guild_")?".png":".webp"))));
    }
    void RefreshArt(int index)
    {
        Keys.ItemsSource=SeasonDefinition.Keys.Select(key=>(doc.Art.ContainsKey(key)?"✓  ":"    ")+
            CultureInfo.InvariantCulture.TextInfo.ToTitleCase(key.Replace("village_building_","").Replace("_v1","").Replace('_',' '))).ToArray();
        Keys.SelectedIndex=index;
        Keys.ScrollIntoView(Keys.SelectedItem);
    }
    void PreviewArt(object sender,SelectionChangedEventArgs e)
    {
        if(Keys.SelectedIndex<0) return;
        KeyName.Text=Key;
        Original.Source=Alternate.Source=null;
        ArtLabel.Text="Original in use";
        Try(()=>Original.Source=BaseImage(Key));
        if(doc.Art.TryGetValue(Key,out var bytes)) {
            Alternate.Source=SeasonDefinition.Read(bytes,true);
            ArtLabel.Text=$"Seasonal  ·  {bytes.Length/1024:N0} KB";
        } else Alternate.Source=Original.Source;
    }
    void SetArt(byte[]? data)
    {
        if(data==null) doc.Art.Remove(Key);
        else doc.Art[Key]=data;
        dirty=true;
        RefreshArt(Keys.SelectedIndex);
        Status.Text=$"{doc.Art.Count} seasonal replacements  ·  Save draft to keep your changes";
    }
    void Import(object sender,RoutedEventArgs e) => Try(() => {
        var picker=new OpenFileDialog{Filter="PNG image|*.png"};
        if(picker.ShowDialog()!=true) return;
        if(new FileInfo(picker.FileName).Length>8388608) throw new InvalidDataException("Use a PNG up to 8 MiB.");
        var data=File.ReadAllBytes(picker.FileName);
        var img=SeasonDefinition.Read(data,true);
        if(Original.Source is BitmapSource source && Math.Abs(img.PixelWidth*(double)source.PixelHeight/img.PixelHeight/source.PixelWidth-1)>.02)
            throw new InvalidDataException($"Match the proportions of the original {source.PixelWidth} × {source.PixelHeight} image.");
        SetArt(data);
    });
    void Dust(object sender,RoutedEventArgs e) => Try(()=>SetArt(SeasonDefinition.Winter(BaseImage(Key),!Key.StartsWith("village_"))));
    internal void Fill(object sender,RoutedEventArgs e) => Try(() => {
        var missing=SeasonDefinition.Keys.Where(k=>!doc.Art.ContainsKey(k)).ToDictionary(k=>k,k=>SeasonDefinition.Winter(BaseImage(k),!k.StartsWith("village_")));
        foreach(var entry in missing) doc.Art.Add(entry.Key,entry.Value);
        dirty|=missing.Count>0;
        RefreshArt(Keys.SelectedIndex);
        Status.Text=$"Added snow to {missing.Count} assets  ·  {doc.Art.Count} total  ·  Review before exporting";
    });
    void RemoveArt(object sender,RoutedEventArgs e) => SetArt(null);
}

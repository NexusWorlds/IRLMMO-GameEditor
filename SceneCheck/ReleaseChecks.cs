using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using IRLMMO.GameEditor;

internal partial class SceneCheck
{
    static void CheckReleases(MainWindow window,Grid page)
    {
        static IEnumerable<FrameworkElement> Children(FrameworkElement parent){
            yield return parent;
            foreach(var item in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>())
                foreach(var element in Children(item))yield return element;
        }
        Button Get(string label)=>Children(page).OfType<Button>().First(b=>Equals(label,b.Content));
        void Click(string label)=>Get(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Get("Review server changes").ToolTip!=null && Get("Review client packs").ToolTip!=null &&
            Get("Review manual work").ToolTip!=null,"Distinct delivery routes");
        var installed=new LocalPackSelection("0.0.114",7,DateTimeOffset.UtcNow);
        var verified=new ReleaseObservation("test",installed.At,7,"705",installed.Build,"Downloads verified");
        Check(!installed.Compare(verified).Warning && installed.Compare(null).Warning &&
            installed.Compare(verified with {State="Status checked"}).Warning &&
            installed.Compare(verified with {Windows="0.0.113"}).Warning &&
            installed.Compare(verified with {Revision=6}).Warning && installed.Compare(verified with {Revision=8}).Warning &&
            (installed with {Revision=0}).Compare(verified).Warning,"Only a verified build and revision can match a local selection");
        string selection=Path.GetTempFileName();
        try{
            File.WriteAllText(selection,System.Text.Json.JsonSerializer.Serialize(installed));
            Check(LocalPackSelection.Read(selection)==installed,"Read local Windows launch");
            File.WriteAllText(selection,"{");
            Check(LocalPackSelection.Read(selection)==null,"Ignore incomplete local status");
        }finally{File.Delete(selection);}
        Shot(page,1060,920,"release-overview.png");
        Click("Prepare content");
        Check(Get("Generate release").IsEnabled==false,"Signing requires preview");
        foreach(var label in new[]{"Prepare preview","Generate release","Cancel task","Build setup","Transfer & verify","Add UI exports…"}){
            var button=Get(label);
            Check(button.ToolTip!=null&&ToolTipService.GetShowOnDisabled(button),"Missing help for "+label);
        }
        var sidebar=(ListBox)window.FindName("Navigation");
        var menu = (Border)((DockPanel)sidebar.Parent).Parent;
        Shot(menu,219,705,"release-navigation.png");
        Shot(menu,219,486,"release-navigation-short.png");
        var markers = sidebar.Items.OfType<ListBoxItem>().ToDictionary(r => r.Content.ToString()!,
            r => MainWindow.GetDeliveryColors(r)!);
        Check(markers["NPCs"].SequenceEqual(markers["Achievements"].Concat(markers["UI Editor"])) &&
            markers["NPCs"].Length == 2 && markers["Release Centre"].Distinct().Count() == 3 &&
            markers["Storyboard"].Length == 0 && markers["Content Audit"].Length == 0, "Sidebar destinations");
        var sections = sidebar.Items.OfType<ListBoxItem>().ToArray();
        Check(sections.Length == 18 && sections.All(r => r.ToolTip is StackPanel) &&
            markers.ContainsKey("Furniture & Decorations") && markers.ContainsKey("Seasonal Events"),"Section guides");
        var toggle=(System.Windows.Controls.Primitives.ToggleButton)window.FindName("GuideToggle");
        toggle.IsChecked=true;
        var guide=(StackPanel)window.FindName("GuideText");
        Check(guide.Children.Count==3 && guide.Visibility==Visibility.Visible,"Release guide expanded");
        toggle.IsChecked=false;
        CheckWorldPublish(window,page,Click,Get);
        Click("Build setup");
        Shot(page,1060,800,"release-setup.png");
        Click("Transfer & verify");
        foreach(var action in new[]{"Choose Feed ZIP","Upload & validate","Verify downloads","Live status","Discard staged"})
            Check(Get(action).ToolTip!=null,"Pack action help "+action);
        Shot(page,1060,900,"release-transfer.png");
        Click("Pack sources");
        var lookup=Children(page).OfType<ListBox>().First();
        Check(lookup.Items.Count>=3 && lookup.Items.Cast<object>().All(x=>!x.ToString()!.Contains("Server data / migration")),"Client pack list isolated");
        Click("Dungeon releases");
        Check(lookup.Items.Count>=1 && lookup.Items.Cast<object>().All(x=>x.ToString()!.Contains("Dungeon")),"Map routes isolated");
        Click("Individual exports");
        var list=Children(page).OfType<ListBox>().First();
        list.SelectedIndex=0;
        Shot(page,1060,800,"release-world.png");
        Click("Prepare content");
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var android=typeof(MainWindow).GetField("androidDirectory",flags)!.GetValue(window) as string;
        if(android==null)return;
        var root=ReleaseProjects.Open(android);
        foreach(var name in new[]{"Finder.editor.json","RadialMenu.editor.json","Tutorials.json","Combat.layout.json","Character.editor.json"})
            Check(root.LayoutName(Path.Combine(AppContext.BaseDirectory,name))==name,"Export mapping "+name);
        try{root.LayoutName(Path.Combine(AppContext.BaseDirectory,"starter-content.json"));throw new Exception("Accepted world records");}
        catch(InvalidDataException){}
        var bundle=Environment.GetEnvironmentVariable("IRLMMO_TEST_BUNDLE");
        if(!string.IsNullOrWhiteSpace(bundle)){
            using var zip=ZipFile.OpenRead(bundle);
            var version=ReleaseProjects.BundleVersion(zip);
            var dir=Directory.CreateTempSubdirectory("irl-aab-");
            try{
                var copy=new ReleaseProjects(dir.FullName,version,"0.0.1");
                Directory.CreateDirectory(Path.GetDirectoryName(copy.AndroidBase)!);
                copy.ImportBundle(bundle);copy.ImportBundle(bundle);
                Check(File.Exists(copy.Documents)&&File.Exists(copy.AndroidBase),"Play archive");
                Check(PackSet.Read("Android",copy.AndroidBase,copy.Documents)?.Count==13,"Full Android baseline");
                File.WriteAllText(copy.Documents,"broken");
                Check(PackSet.Read("Android",copy.AndroidBase,copy.Documents)==null,"Refuse a stale layout archive");
                var portal=new Uri("https://example.invalid/test/");
                ReleaseObservation.Remember(portal,"Downloads verified",new FeedResult("private-message",Ticket:"secret",Android:version,Windows:copy.Windows,Revision:12));
                Check(ReleaseObservation.Last("feed",portal.AbsoluteUri)?.Revision==12 && ReleaseObservation.Last("feed","https://example.invalid/other/")==null,"Portal-scoped verification");
                var record=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"cache","release-feed.json"));
                Check(!record.Contains("secret")&&!record.Contains("private-message"),"Keep credentials and response text out of the dashboard");
                File.Delete(Path.Combine(AppContext.BaseDirectory,"cache","release-feed.json"));
                try{(copy with {Android="0"}).ImportBundle(bundle);throw new Exception("Wrong Play version accepted");}
                catch(InvalidDataException){}
                Console.WriteLine("PASS verified Android "+version+" AAB and rejected version mismatch");
            }finally{dir.Delete(true);}
        }
        if(!Environment.GetCommandLineArgs().Contains("--release-preview"))return;
        window.OfferLayout(Path.Combine(AppContext.BaseDirectory,"Finder.editor.json"));Click("Prepare content");
        Console.WriteLine("Starting isolated preview.");
        window.Dispatcher.BeginInvoke(new Action(()=>Click("Prepare preview")));
        var centre=typeof(MainWindow).GetField("releaseCentre",flags)!.GetValue(window)!;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        var frame=new DispatcherFrame();
        var limit=DateTime.UtcNow.AddMinutes(9);
        timer.Tick+=(_,_)=>{
            if(centre.GetType().GetField("running",flags)!.GetValue(centre)==null||DateTime.UtcNow>limit)frame.Continue=false;
        };
        timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
        Shot(page,1060,940,"release-review.png");
        var job=centre.GetType().GetField("job",flags)!.GetValue(centre) as ReleaseJob;
        var output=(List<string>)centre.GetType().GetField("output",flags)!.GetValue(centre)!;
        File.WriteAllLines("preview.log",output);
        Check(job?.Preview?.Files.Length==26,"Inspect preview.log and release-review.png");
        Check(Get("Generate release").IsEnabled==job!.Preview!.Ready,"Ready state");
        Console.WriteLine("PASS previewed 26 packs through WPF");
        job.Dispose();
    }
}

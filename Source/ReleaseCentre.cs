using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    ReleaseCentre? releaseCentre;
    internal void OfferLayout(string file) {
        try{StageLayout(file);}catch(Exception ex){MessageBox.Show(this,ex.Message,"Layout saved but not staged");}
    }
    void StageLayout(string file)=>(releaseCentre??=new(this)).Stage(file);

    static T ExplainRelease<T>(T control,string title,string info) where T:FrameworkElement
    {
        var tip=new StackPanel{MaxWidth=365};
        tip.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
        tip.Children.Add(new TextBlock{Text=info,Margin=new(0,5,0,0),TextWrapping=TextWrapping.Wrap});
        control.ToolTip=tip;
        AutomationProperties.SetHelpText(control,info);
        ToolTipService.SetInitialShowDelay(control,350);
        ToolTipService.SetShowDuration(control,30000);
        ToolTipService.SetShowOnDisabled(control,true);
        return control;
    }

    sealed partial class ReleaseCentre(MainWindow owner)
    {
        readonly Dictionary<string,string> layouts=new(StringComparer.OrdinalIgnoreCase);
        readonly List<string> output=[];
        readonly Dictionary<int,Button> tabs=[];
        FrameworkElement routeFilter=null!;
        Action<int> showRoutes=null!;
        StackPanel body=null!;
        ScrollViewer page=null!;
        ListBox routes=null!;
        ReleaseProjects? projects;
        CancellationTokenSource? running;
        ReleaseJob? job;
        string notes="",message="",phase="",lastFolder="";
        int index;
        TextBox? log;
        TextBlock? progress;
        bool closed;
        bool Busy=>running!=null;
        string Destination=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"IRLMMO","Releases");
        static readonly string[] headings=["Prepare content","Build setup","Transfer & verify","Publish world","Release overview","Individual exports","Dungeon releases","Pack sources"];
        public void Close(){
            closed=true;
            if(Busy)running!.Cancel();else Discard();
        }
        void Discard(){
            var old=job;job=null;
            if(old!=null)_=Task.Run(old.Dispose);
        }
        public void Stage(string file){
            if(Busy)throw new InvalidOperationException("Wait for the pack build to finish.");
            Include(ReleaseProjects.Open(owner.androidDirectory),[file]);
            KeepLayouts();
        }
        void Include(ReleaseProjects root,string[] files){
            var updates=files.Select(path=>(name:root.LayoutName(path),path)).ToArray();
            if(updates.Select(x=>x.name).Distinct().Count()!=files.Length)
                throw new InvalidDataException("Select one export per screen. Two of these files describe the same screen.");
            foreach(var update in updates)layouts[update.name]=update.path;
            Discard();message="";output.Clear();
        }
        Button ActionButton(string name,string help,Action action,bool primary=false,bool enabled=true){
            var b=owner.Button(name,()=>{
                try{action();}catch(Exception ex){MessageBox.Show(owner,ex.Message,"Release Centre",MessageBoxButton.OK,MessageBoxImage.Warning);}
            });
            b.IsEnabled=enabled;b.Margin=new(0,3,7,3);
            if(primary)b.Style=(Style)owner.FindResource("Primary");
            return ExplainRelease(b,name,help);
        }
        public StackPanel Attach(StackPanel content,ScrollViewer view,ListBox list,FrameworkElement filter,Action<int> choose){
            RestoreLayouts();
            routeFilter=filter;showRoutes=choose;
            body=content;page=view;routes=list;tabs.Clear();
            var box=new StackPanel();
            var advanced=new StackPanel();
            var more=new Expander{Header="Advanced release tools",Content=advanced,Margin=new Thickness(0,12,0,0)};
            string[] help=[
                "Build an offline preview from saved artwork and layouts. Check both sets of downloads before signing a local ZIP. No connection to the game server is needed.",
                "Check which app builds this workspace targets. Record the exact Play bundle and learn how Windows records its bundled packs. Do this once per app version.",
                "Upload a signed Feed ZIP to the portal. Review both versions before publishing and verify both download routes.",
                "Review world changes against a current server snapshot, publish selected records with a staff code or inspect the last 25 releases.",
                "See what goes directly to the server, what goes in client packs and what needs manual integration.",
                "Review server integration, structural changes and app builds. Includes backup exports.",
                "Pick a map and use Send to Test for a new or updated dungeon. Dungeon codes and releases are separate.",
                "Look up UI, tutorial and radial menu exports and compare the runtime files."];
            foreach(int tab in new[]{4,3,6,0,1,7,2,5}){
                if(tab==3)advanced.Children.Add(Text("DIRECT TO SERVER",12,true,"#91EDAE"));
                if(tab==0)advanced.Children.Add(Text("CLIENT PACKS   /   .irlpak",12,true,"#A3CEFF"));
                if(tab==5)advanced.Children.Add(Text("MANUAL   /   CODE & DATA",12,true,"#FFCF85"));
                var button=ActionButton(headings[tab],help[tab],()=>Select(tab));
                button.HorizontalContentAlignment=HorizontalAlignment.Left;
                button.Margin=new(0,2,0,2);tabs.Add(tab,button);(tab==4?box:advanced).Children.Add(button);
            }
            box.Children.Add(more);
            return box;
        }
        public void Route(){
            log=null;progress=null;
            page.ScrollToTop();
        }
        public void Select(int tab=4){
            routes.SelectedIndex=-1;index=tab;
            foreach(var pair in tabs)pair.Value.Style=(Style)owner.FindResource(pair.Key==index?(object)"Primary":typeof(Button));
            bool lookup=index is 5 or 6 or 7;
            routes.Visibility=routeFilter.Visibility=lookup?Visibility.Visible:Visibility.Collapsed;
            Draw();page.ScrollToTop();
        }
        static TextBlock Text(string text,double size=14,bool bold=false,string color="#E6EDF9")=>
            new(){Text=text,FontSize=size,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,4),
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
        void Title(string name,string help){
            body.Children.Add(ExplainRelease(Text(name,21,true),name,help));
            body.Children.Add(owner.Hint(help));
        }
        void Step(string name,string help){
            var title=Text(name,16,true);title.Margin=new(0,14,0,2);
            body.Children.Add(ExplainRelease(title,name,help));body.Children.Add(owner.Hint(help));
        }
        void Callout(string name,string help,bool warning=false){
            var stack=new StackPanel();
            stack.Children.Add(Text(name,14,true,warning?"#FFDC90":"#8FE7D9"));
            stack.Children.Add(Text(help,13));
            body.Children.Add(ExplainRelease(new Border{Margin=new(0,7,0,2),CornerRadius=new(6),Padding=new(12,3,12,5),
                Background=warning?WebsiteTheme.Control:WebsiteTheme.Card,Child=stack},name,help));
        }
        void Bar(params Button[] entries)=>body.Children.Add(Buttons(entries));
        void Draw(){
            if(index<0||closed)return;
            body.Children.Clear();log=null;progress=null;
            if(index is 5 or 6 or 7){showRoutes(index);return;}
            if(index==4){Overview();return;}
            if(index==3){WorldPage();return;}
            if(index==2){Transfer();return;}
            try{projects=ReleaseProjects.Open(owner.androidDirectory);}
            catch(Exception ex){Callout("Project folders unavailable",ex.Message+" Keep the Android, Desktop and GameEditor project folders together on this build PC.",true);Bar(ActionButton("Check again","Read the project paths and version files again.",Draw));return;}
            var p=projects;
            if(index==1){Setup(p);return;}
            Title("Prepare client packs","CLIENT PACKS   /   Build and sign one Feed ZIP. Open Transfer & verify to stage, review and publish it for both clients.");
            bool play=PackSet.Read("Android",p.AndroidBase,p.Documents)!=null,win=PackSet.Read("Windows",p.WindowsBase)!=null;
            bool baselines=play&&win;
            var missing=new List<string>();
            if(!play)missing.Add("Android "+p.Android);
            if(!win)missing.Add("Windows "+p.Windows);
            Callout($"Android {p.Android}     /     Windows {p.Windows}",baselines?
                "Both baselines found. Confirm these exact app builds are distributed before you publish.":
                "Preview available. Signing needs the original pack lists for "+string.Join(" and ",missing)+". Open Build setup for instructions.",!baselines);
            if(!baselines)Bar(ActionButton("Open build setup","Learn how to record each build once. Missing baselines never fall back to an older version.",()=>Select(1)));
            if(message!="")Callout("Check this before continuing",message,true);
            Step("1    Choose saved content","Use project artwork, audio and layouts. Each publication replaces earlier overrides. To keep a previous screen, add its JSON from that release’s UI exports folder.");
            foreach(var (name,path) in layouts){
                var row=new DockPanel();
                var remove=ActionButton("Remove","Use the project copy again. This removes the selection and discards the preview. The saved JSON file stays on disk.",()=>{
                    File.Delete(Path.Combine(owner.LayoutFolder,name));layouts.Remove(name);Discard();message="";output.Clear();Draw();},enabled:!Busy);
                DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var platform=File.Exists(Path.Combine(p.Runtime,name))?"both platforms":"Windows only";
                row.Children.Add(ExplainRelease(Text($"{name}  ·  {platform}   ←   {Path.GetFileName(path)}",13,true),"Selected export",path));
                body.Children.Add(row);
            }
            Bar(ActionButton("Add UI exports…","Select one or more saved layout JSON files, a radial menu or Tutorials.json. The screen inside the file determines its destination. These choices last for this editor session.",()=>{
                var dlg=new OpenFileDialog{Filter="Saved UI exports|*.json",Multiselect=true,Title="Choose UI or tutorial exports"};
                if(Directory.Exists(Destination))dlg.InitialDirectory=Destination;
                if(dlg.ShowDialog(owner)==true){Include(p,dlg.FileNames);Draw();}
            },enabled:!Busy),ActionButton("UI Editor","Save a screen in the designer and return here. Saved screens appear in this session. Unsaved changes cannot be packaged.",()=>owner.NavigateTo(10),enabled:!Busy),
            ActionButton("Tutorial Editor","Use Export Android for the runtime tutorial file. A course draft alone cannot be released.",()=>owner.NavigateTo(13),enabled:!Busy));
            body.Children.Add(owner.Hint("World records, combat rules, NPC dialogue and loot stay out of client packs. Use Publish world for supported changes. Use Send to Test for a dungeon."));
            Step("2    Preview and check downloads","Preview runs both pack builders and checks shared artwork and UI bindings in a temporary copy. It may take several minutes. Run it again after changing any source file.");
            var preview=job?.Preview;
            Bar(ActionButton(preview==null?"Prepare preview":"Refresh preview","Rebuild a fresh snapshot from saved files and compare it with each original app. There is no signing, upload or change to source checksums.",()=>Run(false),true,!Busy),
                ActionButton("Cancel task","Stop the current build and discard its temporary files. No earlier release or source file will be removed.",()=>running?.Cancel(),enabled:Busy));
            if(Busy){
                progress=Text(phase,14,true);body.Children.Add(progress);
                body.Children.Add(new ProgressBar{IsIndeterminate=true,Height=5});
            }
            if(preview!=null){
                if(preview.DownloadIssue is {} issue)Callout("Client update needed",issue,true);
                bool restore=preview.Ready && new[]{"Android","Windows"}.Any(os=>!preview.Files.Any(f=>f.Platform==os&&f.Changed));
                Callout(preview.Summary("Android"),preview.Summary("Windows"),restore);
                if(restore)body.Children.Add(Text("One platform has no changes from its original build. Publishing replaces any earlier overrides on that platform with bundled content.",13,true,"#FFCE87"));
                if(job!.Changes.Length!=0)body.Children.Add(Text("Review changed source checksums for "+string.Join(", ",job.Changes)+". This preview leaves the checked-in values alone.",13,true,"#FFCE87"));
                var rows=new StackPanel();
                foreach(var f in preview.Files.OrderByDescending(f=>f.Changed).ThenBy(f=>f.Name)){
                    rows.Children.Add(ExplainRelease(Text($"{f.Platform,-9}   {f.Name,-21}   {f.Bytes/1e6,7:N2} MB    {f.State}",13,f.Changed),
                        f.Name,"Candidate SHA-256\n"+f.Hash+"\nBundled SHA-256\n"+(f.Baseline??"Missing. See Build setup.")));
                }
                foreach(TextBlock row in rows.Children)row.FontFamily=new FontFamily("Consolas");
                body.Children.Add(ExplainRelease(new Expander{Header="Inspect all packs and sizes",Content=rows,Margin=new(0,8,0,5)},"Pack details",
                    "Update means different from the original app. Bundled means that the signed catalog uses the original. Sizes are whole packs before client caching. Hover a row for its exact hashes."));
                if(preview.CanSign&&!preview.Ready)
                {
                    Callout("Both builds match their bundled packs","No changed files. Only generate a restore if you intend to remove all earlier overrides for both platforms.",true);
                    Bar(ActionButton("Generate bundled restore","Sign a newer revision with no overrides. Publishing it restores the original packs on Android and Windows.",()=>Run(true),enabled:!Busy&&baselines));
                }
            }
            if(Busy||output.Count>0){
                log=new TextBox{Text=string.Join("\n",output),IsReadOnly=true,Height=154,FontFamily=new("Consolas"),FontSize=12,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};
                log.Loaded+=(_,_)=>log?.ScrollToEnd();
                body.Children.Add(ExplainRelease(new Expander{Header="Build details",Content=log,IsExpanded=message!="",Margin=new(0,6,0,0)},
                    "Build details","Expand to copy diagnostic lines. If a layout or artwork check fails, correct the named file and preview again."));
            }
            Step("3    Generate release","Sign the reviewed snapshot with the build PC’s existing keys. The editor verifies the ZIP and creates a Feed folder, transfer instructions and local release notes.");
            var note=new TextBox{Text=notes,MinHeight=48,MaxHeight=112,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsEnabled=!Busy};
            note.TextChanged+=(_,_)=>notes=note.Text;
            body.Children.Add(owner.Labeled("Optional notes for the person publishing",ExplainRelease(note,"Release notes","The changed pack list is added automatically. Add what to test or which server update must go first. This text stays outside the signed ZIP.")));
            Bar(ActionButton("Generate release","Requires both original baselines, a changed pack and a successful preview. Check the confirmation for restores. This never publishes or sends keys.",()=>Run(true),true,!Busy&&baselines&&preview?.Ready==true),
                ActionButton("Transfer guide","Send the signed ZIP to the Staff Portal, validate, approve publication and test downloads.",()=>Select(2)));
        }
        void Setup(ReleaseProjects p){
            Title("Build setup","A baseline is the list of packs shipped inside one app build. It tells the editor which downloads can be skipped. Record it once per build on this PC.");
            bool play=PackSet.Read("Android",p.AndroidBase,p.Documents)!=null,win=PackSet.Read("Windows",p.WindowsBase)!=null;
            Callout($"Android {p.Android}    •    "+(play?"Baseline found":"Needs Play bundle"),
                "Check-Play-Release.cmd records the baseline automatically after successful checks. For manual recovery choose the exact signed .aab supplied to Google Play for this version. The editor checks the application ID and version, records 13 pack hashes and archives the original documents. Keep the AAB on the build PC.",!play);
            Bar(ActionButton("Read Play bundle…","Record the bundled hashes and restore a missing documents archive. A different baseline cannot be overwritten. This does not upload the AAB or contact Google Play.",async ()=>{
                var dlg=new OpenFileDialog{Title="Select the original Play bundle for Android "+p.Android,Filter="Android App Bundle|*.aab"};
                if(dlg.ShowDialog(owner)!=true||MessageBox.Show(owner,$"Record the original Android {p.Android} packs from this file?\n\n{dlg.FileName}\n\nContinue only if this is the exact release bundle for this build.", "Record Android baseline",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                using var token=new CancellationTokenSource();
                running=token;phase="Reading Play bundle…";Draw();
                try{await Task.Run(()=>p.ImportBundle(dlg.FileName));Discard();output.Clear();message="";StatusMessage("Android baseline verified. Prepare a fresh preview.");}
                catch(Exception ex){MessageBox.Show(owner,ex.Message,"Cannot record Play bundle",MessageBoxButton.OK,MessageBoxImage.Warning);}
                finally{running=null;Draw();}
            },enabled:!Busy),ActionButton("Open Android config","Inspect the recorded build files. Never edit hashes to force a match.",()=>Open(Path.GetDirectoryName(p.AndroidBase)!)));
            Callout($"Windows {p.Windows}    •    "+(win?"Baseline found":"Needs app release"),
                "Build-Desktop -Test saves a local preview only. The Windows release builder records this baseline automatically after its checks. If missing, prepare this exact app version with New-WindowsUpdate.ps1. If it already shipped, restore its original baseline from the build archive.",!win);
            Bar(ActionButton("Copy build command","Copy a PowerShell 7 command for preparing the separate Windows app bundle. This starts no build and publishes nothing.",()=>{
                Clipboard.SetText("& '"+Path.Combine(p.Desktop,"New-WindowsUpdate.ps1").Replace("'","''")+"'");StatusMessage("Copied. Run in PowerShell 7 on the build PC for a new Windows app release.");
            }),ActionButton("Open Windows project","Find New-WindowsUpdate.ps1. Run that separate workflow only to prepare a new Windows app. Opening this folder does not start it.",()=>Open(p.Desktop)),
                ActionButton("Check again","Re-read the Android and Windows project versions and check for both original pack lists.",Draw));
            Step("Local build tools","Use PowerShell 7, JDK 17 or later, Node.js and FFmpeg. Build Android once for the runtime dependencies. Keep the original signing keys on the build PC under the Windows account that created them.");
            body.Children.Add(owner.Hint("Use the current project versions only. A missing Android documents pack, unknown screen, new control binding or failed compatibility check may require an app build. Never rename a baseline from another version."));
            Step("Where the files live","These paths identify the expected originals. Copy a path if you need to check a backup.");
            body.Children.Add(ExplainRelease(new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Text=string.Join("\n",p.AndroidBase,p.Documents,p.WindowsBase)},
                "Expected build records","The Android hash file and original filtered documents must match. Windows records its original pack list during the app release build."));
            Bar(ActionButton("Back to preview","Return to the content steps. After recording a baseline, run Prepare preview again.",()=>Select(0),true));
        }
        static void Open(string path)=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        void StatusMessage(string text){if(!closed)owner.Status.Text=text;}
        async void Run(bool sign){
            if(Busy||projects==null)return;
            var p=projects;
            if(sign){
                if(job?.Preview is not {CanSign:true} result)return;
                var warning=result.Summary("Android")+"\n"+result.Summary("Windows");
                if(job.Changes.Length>0)warning+="\n\nReview changed asset groups\n"+string.Join(", ",job.Changes);
                if(MessageBox.Show(owner,$"Sign this reviewed snapshot for Android {p.Android} and Windows {p.Windows}?\n\n{warning}\n\n{result.Notes()}\n\nPublishing replaces both platforms’ previous content. This step only creates a local folder.","Generate release",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            }
            using var token=new CancellationTokenSource();running=token;
            phase=sign?"Verifying snapshot and signing…":"Preparing isolated workspace…";
            message="";output.Clear();
            try{
                if(!sign){Discard();job=new ReleaseJob();}
                Draw();
                var reporter=new Progress<string>(line=>{
                    if(closed||running!=token)return;
                    output.Add(line);
                    if(line.Contains(" / 5 ")||line.StartsWith("Signing")||line.StartsWith("Checking both")){
                        phase=line;StatusMessage(line);if(progress!=null)progress.Text=line;
                    }
                    if(log!=null){log.AppendText(line+"\n");log.ScrollToEnd();}
                });
                await job!.Run(p,layouts,sign,reporter,token.Token);
                token.Token.ThrowIfCancellationRequested();
                if(sign){
                    var path=Destination;var current=job;
                    lastFolder=await Task.Run(()=>current.Deliver(path,notes));
                    transferFile="";feedMessage="";
                    notes="";Discard();StatusMessage("Verified local release created. Nothing published.");
                    if(!closed)Select(2);
                }else StatusMessage("Preview ready. Review downloads and build setup before signing.");
            }catch(OperationCanceledException){Discard();message="Task cancelled. Earlier releases are unchanged.";}
            catch(Exception ex){Discard();message=ex.Message;StatusMessage("Release preparation stopped. Open Build details.");}
            finally{
                running=null;
                if(closed)Discard();else{Draw();if(message!="")page.ScrollToTop();}
            }
        }
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.Activities;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    QueueBook QueueChoices()=>State.QueueChoices(dungeonProject);
    void SaveQueues(QueueBook book){
        State.Queues=book;
        draftDirty=true;
        PersistDraftQuietly();
        Status.Text="Arena settings saved to the working draft. Publish through Arena queues.";
    }

    FrameworkElement ArenaServicePanel(Npc npc){
        var panel=new StackPanel();
        var queue=new ComboBox{Name="NpcQueue",DisplayMemberPath="Title",SelectedValuePath="Id"};
        bool loading=false;
        void Refresh(){
            loading=true;
            var book=QueueChoices();
            queue.ItemsSource=new[]{new QueueDefinition("","None",null,[])}.Concat(book.Queues).ToArray();
            queue.SelectedValue=book.Services.GetValueOrDefault(npc.Id)??"";
            loading=false;
        }
        Refresh();
        queue.SelectionChanged+=(_,_)=>{
            if(loading||queue.SelectedValue is not string id)return;
            var book=QueueChoices();
            var services=new Dictionary<string,string>(book.Services);
            if(id=="")services.Remove(npc.Id);else services[npc.Id]=id;
            SaveQueues(book with{Services=services});
        };
        panel.Children.Add(DungeonFinderPanel(npc));
        panel.Children.Add(new Separator{Margin=new Thickness(0,14,0,8)});
        panel.Children.Add(Labeled("Arena queue",queue));
        panel.Children.Add(Hint("Available at interactable placements of this NPC in authored maps. Seasonal queues appear only on maps in that event while it is open. Other services stay available."));
        panel.Children.Add(Button("Manage arena queues…",()=>{ManageQueues();Refresh();}));
        panel.Children.Add(Hint("Publish new NPCs and upload their host maps first. Upload the host again when an arena needs additional tilesets. Publish the queue catalogue to activate service changes."));
        return Page(panel);
    }

    FrameworkElement DungeonFinderPanel(Npc npc)
    {
        var panel=new StackPanel();
        var hosts=WorkspaceState.Hosts(dungeonProject,npc.Id).ToArray();
        var mixed=hosts.Select(x=>x.FinderService).Distinct().Count()>1;
        var saved=State.FinderFor(dungeonProject,npc.Id);
        var maps=dungeonProject.Dungeons.Where(m=>m.Kind==MapKind.Dungeon).OrderBy(m=>m.Name).ToArray();
        var picker=new ComboBox{Name="NpcDungeon",ItemsSource=new[]{"No dungeon service"}.Concat(maps.Select(m=>m.Name)).ToArray()};
        var title=new TextBox{Name="DungeonServiceTitle",MaxLength=60,Text=saved?.Title??""};
        var intro=new TextBox{Name="DungeonServiceIntroduction",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=96,MaxLength=600,Text=saved?.Introduction??""};
        var level=new TextBox{Name="DungeonServiceLevel",MaxLength=2,Text=(saved?.MinimumLevel??1).ToString()};
        int current=Array.FindIndex(maps,m=>m.Id==saved?.DungeonId);
        picker.SelectedIndex=mixed ? -1 : saved==null ? 0 : current<0 ? -1 : current+1;
        string previous=current<0?"":maps[current].Name;
        var note=Hint(mixed?"Existing placements have different services. Choose a destination to replace them all.":
            picker.SelectedIndex<0?"The assigned dungeon is missing. Choose a replacement or remove the service.":"");
        void Toggle(){
            bool enabled=picker.SelectedIndex>0;
            title.IsEnabled=intro.IsEnabled=level.IsEnabled=enabled;
            if(enabled){
                string name=maps[picker.SelectedIndex-1].Name;
                if(string.IsNullOrWhiteSpace(title.Text)||title.Text==previous)title.Text=name[..Math.Min(60,name.Length)];
                previous=name;
            }
        }
        Toggle();
        picker.SelectionChanged+=(_,_)=>Toggle();
        panel.Children.Add(Labeled("Dungeon Finder",picker));
        panel.Children.Add(Hint("Offers one dungeon through the regular group finder. The opening greeting is on Profile."));
        panel.Children.Add(Labeled("Service title",title));
        panel.Children.Add(Labeled("Introduction before Find a group",intro));
        panel.Children.Add(Labeled("Minimum level (1 to 50)",level));
        panel.Children.Add(Button("Apply dungeon service",()=>{
            if(picker.SelectedIndex<0){note.Text="Choose a dungeon or No dungeon service.";return;}
            DungeonFinderService? next=null;
            if(picker.SelectedIndex>0){
                if(!int.TryParse(level.Text,out var min)||min is <1 or >50||string.IsNullOrWhiteSpace(title.Text)||
                   string.IsNullOrWhiteSpace(intro.Text)||intro.Text.Length>600||title.Text.Length>60){
                    note.Text="Enter a title, introduction and level from 1 to 50.";return;
                }
                next=new(maps[picker.SelectedIndex-1].Id,title.Text.Trim(),intro.Text.Trim(),min);
            }
            State.SetFinder(dungeonProject,npc.Id,next);
            draftDirty=true;
            PersistDraftQuietly();
            RefreshFooter();
            Status.Text=note.Text=hosts.Length==0?"Saved for future interactive placements.":
                "Saved to the draft. Use Save & Export for the affected maps.";
        }));
        panel.Children.Add(note);
        var names=dungeonProject.Dungeons.Where(m=>m.Objects.Any(hosts.Contains)).Select(m=>m.Name).ToArray();
        panel.Children.Add(Hint(names.Length==0?"This service will appear when the NPC is placed on an Event or Adventure Zone map.":
            "Applies to all interactive placements on "+string.Join(", ",names)+". The dungeon's normal availability and party rules apply."));
        return panel;
    }

    void ManageQueues(string? arenaId=null){
        var dialog=QueueDialog(arenaId);
        dialog.Owner=this;
        dialog.ShowDialog();
    }

    Window QueueDialog(string? arenaId){
        var dialog=new Window{Title="Arena queues",Width=730,Height=780,MaxHeight=SystemParameters.WorkArea.Height,MinWidth=560,MinHeight=490,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=System.Windows.Media.Brushes.White,Foreground=Foreground};
        var body=new StackPanel{Margin=new Thickness(18)};
        foreach(var type in new[]{typeof(TextBox),typeof(ComboBox),typeof(Button),typeof(TextBlock)})
            body.Resources[type]=FindResource(type);
        dialog.Content=new ScrollViewer{Background=dialog.Background,Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var book=QueueChoices();
        var picker=new ComboBox{DisplayMemberPath="Title"};
        var name=new TextBox{Name="ServiceName",MaxLength=48};
        var calendar=new ComboBox{DisplayMemberPath="Value",SelectedValuePath="Key"};
        var maps=new StackPanel();
        var roster=Hint("");
        var note=Hint("");
        var options=new Dictionary<string,string>{{"","Year-round exhibition (no tokens)"},{"frostlight","Frostlight Festival"}};
        foreach(var e in State.Seasons.Values)options[e.Info.Id]=e.Info.Title??e.Info.Id;
        foreach(var e in State.Edits.Values)options[e.Id]=e.Title;
        foreach(var q in book.Queues)if(q.Season!=null)options.TryAdd(q.Season,q.Season);
        calendar.ItemsSource=options;
        var checks=new Dictionary<string,CheckBox>();
        bool loading=false,dirty=false;
        QueueDefinition? selected=null;
        void LoadQueue(QueueDefinition? q){
            loading=true;
            selected=q;
            name.Text=q?.Title??"";
            calendar.SelectedValue=q?.Season??"";
            checks.Clear();maps.Children.Clear();
            foreach(var m in dungeonProject.Dungeons.Where(m=>m.Arena!=null).OrderBy(m=>m.Name)){
                var check=new CheckBox{Content=$"{m.Name}   /   {m.Arena!.TeamSize} per team   /   "+string.Join(", ",m.Arena.Modes??ArenaRules.QueueModes),
                    IsChecked=q==null?m.Id==arenaId:q.Maps.Contains(m.Id),Margin=new Thickness(4,5,4,5),ToolTip=m.Id};
                check.Click+=(_,_)=>dirty=true;
                maps.Children.Add(check);checks.Add(m.Id,check);
            }
            var assigned=book.Services.Where(p=>p.Value==q?.Id).Select(p=>p.Key).ToArray();
            roster.Text="NPC services   /   "+(assigned.Length>0?string.Join(", ",assigned):"Assign a marshal in NPC Editor → Arena");
            note.Text=checks.Count==0?"Create an Arena in Map Editor first.":"";
            loading=dirty=false;
        }
        void SelectQueue(string? id){
            loading=true;
            picker.ItemsSource=book.Queues;
            picker.SelectedItem=book.Queues.FirstOrDefault(q=>q.Id==id);
            LoadQueue(picker.SelectedItem as QueueDefinition);
        }
        bool CanLeave()=>!dirty||MessageBox.Show(dialog,"Discard unsaved changes to this queue?","Arena queues",MessageBoxButton.YesNo)==MessageBoxResult.Yes;
        picker.SelectionChanged+=(_,_)=>{
            if(loading)return;
            if(CanLeave())LoadQueue(picker.SelectedItem as QueueDefinition);
            else{loading=true;picker.SelectedItem=selected;loading=false;}
        };
        dialog.Closing+=(_,e)=>e.Cancel=!dialog.IsEnabled||!CanLeave();
        name.TextChanged+=(_,_)=>{if(!loading)dirty=true;};
        calendar.SelectionChanged+=(_,_)=>{if(!loading)dirty=true;};
        body.Children.Add(Label("Snowball Fight"));
        body.Children.Add(Hint("Queues match separately. Each mode rotates through its compatible maps. Use equal team sizes. Only Frostlight queues grant Frostlight rewards."));
        body.Children.Add(Labeled("Queue",picker));
        var add=Button("+ New queue",()=>{if(CanLeave())SelectQueue(null);});
        add.HorizontalAlignment=HorizontalAlignment.Left;add.Margin=new Thickness(0,6,0,4);body.Children.Add(add);
        body.Children.Add(Labeled("Service name shown to players",name));
        body.Children.Add(Labeled("Availability",calendar));
        body.Children.Add(Label("Arena maps"));
        body.Children.Add(maps);
        body.Children.Add(roster);
        var actions=new WrapPanel{Margin=new Thickness(0,10,0,12)};
        actions.Children.Add(Button("Save queue",()=>{
            var ids=checks.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToArray();
            var season=calendar.SelectedValue as string;
            var q=new QueueDefinition(selected?.Id??"queue_"+Guid.NewGuid().ToString("N"),name.Text.Trim(),string.IsNullOrWhiteSpace(season)?null:season,ids);
            if(q.Title==""||book.Queues.Any(x=>x.Id!=q.Id&&string.Equals(x.Title,q.Title,StringComparison.OrdinalIgnoreCase))){
                note.Text="Choose a unique service name.";return;
            }
            try{WorkspaceState.CompileQueues(dungeonProject,new([q],[]),"").Validate();}
            catch(Exception ex){note.Text=ex.Message;return;}
            book=book with{Queues=book.Queues.Where(x=>x.Id!=q.Id).Append(q).ToArray()};
            SaveQueues(book);SelectQueue(q.Id);note.Text="Saved to draft.";
        }));
        actions.Children.Add(Button("Remove queue",()=>{
            if(selected==null||MessageBox.Show(dialog,"Remove "+selected.Title+" and its NPC services from the draft? Arena maps are kept locally.","Remove queue",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            book=new(book.Queues.Where(x=>x!=selected).ToArray(),book.Services.Where(x=>x.Value!=selected.Id).ToDictionary());
            SaveQueues(book);SelectQueue(book.Queues.FirstOrDefault()?.Id);
        }));
        body.Children.Add(actions);
        body.Children.Add(Hint("Publish replaces all queues, assigned arena layouts and NPC services. It does not publish host maps, NPC records or event calendars. Upload those first. Existing matches may finish. Waiting players must rejoin."));
        var site=new TextBox{Text=editorPortalAddress};
        var code=new PasswordBox{MaxLength=64,Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,0,0,10)};
        if(dungeonPortal==site.Text)code.Password=dungeonKey;
        site.TextChanged+=(_,_)=>code.Clear();
        body.Children.Add(Labeled("Staff portal",site));
        body.Children.Add(Labeled("Dungeon upload code",code));
        var publish=Button("Review and publish all queues…",async ()=>{
            if(dirty){note.Text="Save this queue first.";return;}
            try{
                var bundle=WorkspaceState.CompileQueues(dungeonProject,book,State.QueueRevision);
                var archive=bundle.Pack();
                var review=string.Join("\n",book.Queues.Select(q=>q.Title+" / "+(q.Season??"Exhibition")+" / "+
                    string.Join(", ",bundle.Arenas.Where(a=>q.Maps.Contains(a.MapId)).Select(a=>a.Title))+" / NPCs: "+
                    string.Join(", ",book.Services.Where(p=>p.Value==q.Id).Select(p=>p.Key))));
                if(MessageBox.Show(dialog,(review==""?"Disable every arena queue?":review+"\n\nReplace all live queues and services?")+
                    "\nRequires Server 771 and updated clients.","Publish arena queues",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                var portal=ServerSnapshotClient.PortalAddress(site.Text);
                dialog.IsEnabled=false;
                note.Text="Publishing arena queues…";
                var baselines=bundle.Arenas.ToDictionary(a=>a.MapId!,a=>MapBaseline.Create(dungeonProject.Dungeons.Single(m=>m.Id==a.MapId),"Queue",""));
                string revision="";
                var receipt=await DungeonUpload.Send(portal,code.Password.Trim(),"arena_queues",archive,confirmed:(_,hash)=>revision=hash);
                foreach(var pair in baselines)State.Maps[pair.Key]=pair.Value with{Revision=revision};
                foreach(var pair in State.Maps.Where(p=>p.Value.Stage=="Queue"&&!baselines.ContainsKey(p.Key)).ToArray())
                    State.Maps[pair.Key]=pair.Value with{Stage="Local only",Revision=""};
                State.QueueRevision=revision;State.PublishedQueues=book;State.Queues=null;
                dungeonPortal=site.Text;dungeonKey=code.Password.Trim();
                draftDirty=true;PersistDraftQuietly();note.Text=receipt;
            }catch(Exception ex){note.Text=ex.Message;}
            finally{dialog.IsEnabled=true;}
        });
        publish.Style=(Style)FindResource("Primary");
        body.Children.Add(publish);
        body.Children.Add(note);
        SelectQueue((arenaId==null?book.Queues.FirstOrDefault():book.Queues.FirstOrDefault(q=>q.Maps.Contains(arenaId)))?.Id);
        return dialog;
    }
}

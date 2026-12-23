using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using IRLMMO.GameEditor;
using IRLMMO.Activities;

internal partial class SceneCheck
{
    static void CheckSingleWorkspace(string root)
    {
        var folder=Path.Combine(root,"Docs","Frostlight","737");
        var storage=new EditorStorage(AppContext.BaseDirectory);
        var temp=Directory.CreateTempSubdirectory("WorkspaceCheck").FullName;
        var list=Directory.GetFiles(folder,"*.zip").Select((file,i)=>new DungeonReleaseInfo(
            Path.GetFileNameWithoutExtension(file),Path.GetFileNameWithoutExtension(file),
            new[]{"Test","Pre-Release","Published"}[i],Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))),[],0,0)).ToArray();
        var portal=new Uri("https://portal.invalid/");
        var key=new string('B',64);
        using var http=new PullPortal(folder,list);
        var cache=Path.Combine(root,"App","cache","server-snapshot.json");
        var legacy=File.ReadAllText(Path.Combine(root,"App","drafts","last-used.txt")).Trim();
        var original=ContentFiles.OpenDraft(legacy);
        var world=ContentFiles.OpenSnapshot(cache);
        world.AdditionalFields!["workspaceRead"]=JsonSerializer.SerializeToElement(key);
        Check(WorkspaceSync.TakeGrant(world)==key&&!world.AdditionalFields.ContainsKey("workspaceRead"),"Grant removed");
        var progress=new Progress<string>(Console.WriteLine);
        var (catalogue,snapshot)=Task.Run(()=>WorkspaceSync.Download(portal,key,world,new(),temp,progress,http)).GetAwaiter().GetResult();
        var state=catalogue.Workspace!;
        int expected=state.Maps.Count;
        Check(state.Maps.Count==catalogue.Dungeons.Count && state.Maps.Count>=3,"All release stages");
        Check(!state.Changes(catalogue).Any(),"Zero changes on sync");
        var source=original.Dungeons!.Dungeons.Single(m=>m.Arena!=null);
        var rules=DungeonFiles.CompileArena(source,original.Dungeons);
        var arena=WorkspaceState.RestoreArena(rules,catalogue);
        Check(arena.Objects.Any(o=>o.ArenaRole=="pile") && arena.Objects.Count(o=>o.ArenaRole=="spawnA")==rules.TeamSize,"Editable arena markers");
        var saved=Path.Combine(temp,"saved.json");
        ContentFiles.SaveDraft(saved,snapshot,ContentFiles.Copy(snapshot),dungeons:catalogue);
        var restored=ContentFiles.OpenDraft(saved);
        Check(restored.Dungeons!.Workspace!.Maps.Count==expected&&!restored.Dungeons.Workspace.Changes(restored.Dungeons).Any(),"Restart clean");
        Check(!ContentFiles.Compare(restored.Baseline,restored.Working).Any(),"Linked definitions included in baseline");
        var edited=restored.Dungeons.Dungeons.First();
        edited.Name="Locally edited";
        var updated=Task.Run(()=>WorkspaceSync.Download(portal,key,ContentFiles.OpenSnapshot(cache),restored.Dungeons,temp,progress,http)).GetAwaiter().GetResult();
        Check(updated.Project.Dungeons.Any(x=>x.Name==edited.Name)&&updated.Project.Workspace!.Changes(updated.Project).Count()==1,"Local map retained on refresh");
        Check(state.Maps[edited.Id].Restore().Name!=edited.Name,"Independent server baseline");
        http.Status=System.Net.HttpStatusCode.Forbidden;
        try{Task.Run(()=>WorkspaceSync.Download(portal,key,ContentFiles.OpenSnapshot(cache),catalogue,temp,progress,http)).GetAwaiter().GetResult();
            throw new Exception("Permission bypass");}catch(UnauthorizedAccessException){}
        Check(state.Maps.Count==expected,"Failed sync remains intact");
        Console.WriteLine("PASS complete sync, season arena, cache, access, offline reopen and pending map");
        if(!File.Exists(Path.Combine(AppContext.BaseDirectory,"workspace-test-only")))return;
        Directory.CreateDirectory(storage.DraftsDirectory);
        storage.RememberDraft(legacy);
        storage.CacheSnapshot(File.ReadAllBytes(cache));
        var timer=Stopwatch.StartNew();
        var editor=new MainWindow();
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        object? Call(string method,params object?[] args)=>typeof(MainWindow).GetMethod(method,flags)!.Invoke(editor,args);
        var doc=ContentFiles.OpenDraft(storage.WorkspacePath);
        Check(doc.Dungeons!.Dungeons.Count==original.Dungeons!.Dungeons.Count,"All previous maps accessible");
        Check((int)Call("PendingCount")! ==0,"Migration is clean");
        Console.WriteLine($"PASS migration {doc.Dungeons.Dungeons.Count} maps, 0 changes, {timer.ElapsedMilliseconds} ms");
        timer.Restart();
        Call("NavigateTo",6,null,null);
        var owner=typeof(MainWindow).GetField("openDungeonRecord",flags)!.GetValue(editor) as Delegate;
        var picker=(ComboBox)owner!.Target!.GetType().GetField("maps",flags)!.GetValue(owner.Target)!;
        Console.WriteLine($"Map workspace constructed in {timer.ElapsedMilliseconds} ms");
        for(int i=0;i<picker.Items.Count;i++){
            timer.Restart();
            picker.SelectedIndex=i;
            Console.WriteLine($"Select {picker.Text} {((DungeonDefinition)picker.SelectedItem).Kind} {timer.ElapsedMilliseconds} ms");
        }
        Check((int)Call("PendingCount")! ==0,"Viewing each map causes no edits");
        var queueBook=new QueueBook([new("a","Ice Cup",null,[rules.MapId!])],new(){["custom.npc"]="a"});
        var export=new QueueBundle("",queueBook,[rules]).Pack();
        var serverDoc=ContentFiles.OpenSnapshot(cache);
        serverDoc.AdditionalFields!["arenaCatalogue"]=JsonSerializer.SerializeToElement(new QueueDownload(Convert.ToHexStringLower(SHA256.HashData(export)),export),JsonSerializerOptions.Web);
        var managed=Task.Run(()=>WorkspaceSync.Download(portal,key,serverDoc,new(),temp,progress,new PullPortal(folder,list))).GetAwaiter().GetResult();
        var synced=managed.Project.Workspace!;
        Check(!synced.Changes(managed.Project).Any()&&synced.PublishedQueues!.Services["custom.npc"]=="a"&&
            !managed.Baseline.AdditionalFields!.ContainsKey("arenaCatalogue"),"clean queue sync");
        synced.Queues=queueBook with{Services=[]};
        Check(synced.Changes(managed.Project).Single().Contains("NPC"),"service edit pending");
        Console.WriteLine("PASS clean queue sync and pending NPC assignment");
        var fromLegacy=Task.Run(()=>WorkspaceSync.Download(portal,key,ContentFiles.OpenSnapshot(cache),doc.Dungeons,temp,progress,new PullPortal(folder,list))).GetAwaiter().GetResult();
        Check(fromLegacy.Project.Dungeons.Count==original.Dungeons.Dungeons.Count,"Unattached legacy arena and local sources retained");
        Call("UseServerSnapshot",fromLegacy.Baseline,null,fromLegacy.Project);
        Check((int)Call("PendingCount")! ==0,"Clean refresh after migration");
        Call("PersistDraft");
        Check(ContentFiles.OpenDraft(storage.WorkspacePath).Dungeons!.Workspace!.Maps.Count==original.Dungeons.Dungeons.Count,"Unified workspace file");
        var host=(ContentControl)editor.FindName("EditorHost");
        var display=(FrameworkElement)host.Content;
        display.Measure(new Size(1500,860));
        display.Arrange(new Rect(0,0,1500,860));
        display.UpdateLayout();
        Shot(display,1500,860,Path.Combine(AppContext.BaseDirectory,"map-check.png"));
        Console.WriteLine("Render "+AppContext.BaseDirectory);
        var incoming=fromLegacy.Project.Dungeons.Single(m=>m.Id==list[0].Id);
        incoming.Name="Pending map";
        Check((int)Call("PendingCount")! ==1,"Map pending");
        var release=File.ReadAllBytes(Path.Combine(folder,incoming.Id+".zip"));
        Call("AcceptMapUpload",incoming.Id,release,list[0].Stage,list[0].Revision);
        Check((int)Call("PendingCount")! ==1,"Later edits survive earlier receipt");
        incoming.Name=fromLegacy.Project.Workspace!.Maps[incoming.Id].Restore().Name;
        Check((int)Call("PendingCount")! ==0,"Receipt clears matching map edits");
        Call("NavigateTo",16,null,null);
        var page=(SeasonWorkspace)host.Content;
        Check(page.OpenLatest(),"Open synced event");
        var name=(TextBox)page.FindName("EventName");
        name.Text="Pending festival title";
        Call("PersistDraft");
        var savedSeason=ContentFiles.OpenDraft(storage.WorkspacePath).Dungeons!.Workspace!;
        Check(savedSeason.Edits["frostlight"].Title==name.Text,"Season autosaved");
        Check(savedSeason.Seasons["frostlight"].Event!.Title!=name.Text,"Season baseline isolated");
        Call("NavigateTo",6,null,null);
        Call("NavigateTo",16,null,null);
        var reopened=(SeasonWorkspace)host.Content;
        Check(reopened.OpenLatest()&&reopened.CurrentSeason.Title==name.Text,"Season edits survive navigation");
        Check(((TextBlock)editor.FindName("EditorVersion")).Text=="Editor v"+typeof(MainWindow).Assembly.GetName().Version!.ToString(3),"Status bar identifies the running editor after sync");
        Console.WriteLine("PASS editor navigation, full sync, receipt and seasonal autosave");
        static IEnumerable<FrameworkElement> Fields(DependencyObject parent){
            foreach(var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkElement>()){
                yield return child;
                foreach(var nested in Fields(child))yield return nested;
            }
        }
        var dialog=(Window)Call("QueueDialog",rules.MapId)!;
        var ui=(FrameworkElement)dialog.Content;
        Button Action(string label)=>Fields(ui).OfType<Button>().Single(b=>b.Content?.ToString()==label);
        Action("+ New queue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Fields(ui).OfType<TextBox>().Single(x=>x.Name=="ServiceName").Text="Ice Cup";
        Check(Fields(ui).OfType<CheckBox>().Any(c=>c.IsChecked==true),"preselect current arena");
        Action("Save queue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var service=(FrameworkElement)Call("ArenaServicePanel",new Npc{Id="custom.npc"})!;
        var npcPicker=Fields(service).OfType<ComboBox>().Single(c=>c.Name=="NpcQueue");
        npcPicker.SelectedItem=npcPicker.Items.OfType<QueueDefinition>().Single(q=>q.Title=="Ice Cup");
        Call("PersistDraft");
        var savedBook=ContentFiles.OpenDraft(storage.WorkspacePath).Dungeons!.Workspace!.Queues!;
        Check(savedBook.Services["custom.npc"]==savedBook.Queues.Single(q=>q.Title=="Ice Cup").Id,"NPC service survived reopening");
        ui.Measure(new Size(720,680));ui.Arrange(new Rect(0,0,720,680));ui.UpdateLayout();
        Shot(ui,720,680,Path.Combine(AppContext.BaseDirectory,"queue-check.png"));
        Console.WriteLine("PASS queue dialog, map selection, NPC service and persistence");
    }
}

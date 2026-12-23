using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Reflection;
using IRLMMO.GameEditor;
using IRLMMO.Authoring;
using IRLMMO.Publishing;

internal partial class SceneCheck
{
    static void CheckQuickWindow(bool rehearsal=false){
        Check(File.Exists(Path.Combine(AppContext.BaseDirectory,"workspace-test-only")),"requires isolated application directory");
        var owner=new MainWindow();
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(owner.Dispatcher));
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var type=typeof(MainWindow);
        object? Invoke(string method,params object[] args)=>type.GetMethod(method,flags)!.Invoke(owner,args);
        Invoke("NavigateTo",15,null!,null!);
        var state=type.GetField("releaseCentre",flags)!.GetValue(owner)!;
        Check(state!=null,"release screen");
        Check((int)Invoke("PendingCount")! ==0,"no initial pending changes");
        var status=new List<string>();
        var prepare=state!.GetType().GetMethod("PrepareChanges")!;
        var output=Path.Combine(AppContext.BaseDirectory,"Rehearsal");
        state.GetType().GetProperty("FeedDestination",flags)!.SetValue(state,output);
        void Prepare(){
            status.Clear();
            var pending=(Task)prepare.Invoke(state,[status])!;
            var loop=new System.Windows.Threading.DispatcherFrame();
            var dispatcher=owner.Dispatcher;
            _=pending.ContinueWith(_=>dispatcher.InvokeAsync(()=>loop.Continue=false));
            System.Windows.Threading.Dispatcher.PushFrame(loop);
            pending.GetAwaiter().GetResult();
            Console.WriteLine(string.Join(Environment.NewLine,status));
        }
        Prepare();
        Check(status.Count==1&&status[0].Contains("match"),"no pack on clean workspace");
        if(rehearsal){
            var projects=ReleaseProjects.Open((string)type.GetField("androidDirectory",flags)!.GetValue(owner)!);
            string file=Path.Combine(AppContext.BaseDirectory,"Change.json");
            var json=File.ReadAllText(Path.Combine(projects.Editor,"Projects.editor.json"));
            File.WriteAllText(file,json.Replace("The Frostlight Festival","Rehearsal Festival"));
            state.GetType().GetMethod("Stage")!.Invoke(state,[file]);
            Prepare();
            Check(status.Single().Contains("publish with Release Manager"),"one signed transfer");
            Prepare();
            Check(status.Single().Contains("No new pack changes"),"repeated save");
            Check(Directory.GetFiles(output,"Both-*.zip",SearchOption.AllDirectories).Length==1,"no duplicate feed");
        }
        var root=(FrameworkElement)owner.Content;
        Shot(root,1390,880,Path.Combine(Environment.CurrentDirectory,"overview.png"));
        Console.WriteLine("PASS empty workspace and release screen");
    }
    static void CheckQuickRelease(){
        var work=Directory.CreateTempSubdirectory("SaveExport").FullName;
        var now=new DateTimeOffset(2026,12,24,6,59,59,TimeSpan.Zero);
        var reset=now.AddSeconds(1);
        Check(VancouverClock.Day(now)=="20261223"&&VancouverClock.Day(reset)=="20261224","Vancouver calendar");
        Check(VancouverClock.Midnight(now,1)==reset&&VancouverClock.Midnight(reset)==reset,"local midnight");
        Check(VancouverClock.Local(new DateTimeOffset(2026,7,1,8,0,0,TimeSpan.Zero)).Hour==1,"summer");
        var old=new DateTimeOffset(2025,12,25,8,0,0,TimeSpan.Zero);
        Check(VancouverClock.Local(old).Hour==0,"historic winter");
        Check(VancouverClock.ToUtc(new DateTime(2026,12,24))==reset.UtcDateTime,"schedule");
        var doc=new SeasonWorkspace(null,work,()=>new());
        doc.StartPreset(0,now.UtcDateTime);
        Check(doc.CurrentSeason.StartsUtc==reset.AddDays(-1).UtcDateTime,"local preset");
        Check(doc.CurrentSeason.Project!.CelebrationUtc==reset.AddDays(1),"Vancouver celebration");
        var original=doc.CurrentSeason;
        original.StartsUtc=now.UtcDateTime;
        doc.ShowEvent(original,null);
        Check(((TextBox)doc.FindName("StartTime")).Text=="23:59","schedule rendered");
        typeof(SeasonWorkspace).GetMethod("Collect",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(doc,null);
        Check(doc.CurrentSeason.StartsUtc==now.UtcDateTime,"preserve exact instant");
        var daily=new DungeonPrize{ZoneChestSeconds=0};
        Check(daily.ChestReadyAt(now.ToUnixTimeMilliseconds())==reset.ToUnixTimeMilliseconds(),"legacy daily");
        daily.ZoneChestPolicy="once";
        Check(daily.ChestReadyAt(0)==long.MaxValue,"permanent");
        Check(new DungeonPrize().ChestReadyAt(1)==1800001,"default duration");
        Console.WriteLine("PASS Vancouver schedule, celebration, calendar boundary, legacy, timed and permanent policies");

        var edits=new WorldEdit[]{new("item","test","price",JsonSerializer.SerializeToElement(1),JsonSerializer.SerializeToElement(2))};
        var ticket="checked";
        foreach(var scenario in new[]{"success","changed","stale","empty","bad-receipt","unavailable"}){
            int writes=0;
            Task<byte[]> Send(WorldRequest req){
                if(req.Action=="preview"){
                    var preview=new WorldPreview(scenario=="empty"?"":ticket,scenario=="stale"?"old":req.Revision,
                        scenario=="changed"?[]:edits,req.Note);
                    return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(preview));
                }
                writes++;Check(req.Action=="publish"&&req.Ticket==ticket,"ticketed publish");
                if(scenario=="unavailable")throw new IOException("offline");
                return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(new WorldHistory(8,"",Guid.Empty,now,scenario=="bad-receipt"?2:1,null)));
            }
            try{
                var receipt=QuickRelease.Publish("base",edits,Send).GetAwaiter().GetResult();
                Check(scenario=="success"&&receipt.Number==8,"successful receipt only");
            }catch(InvalidDataException){Check(scenario!="success","unexpected release error");}
            Check(writes==(scenario is "changed" or "stale" or "empty"?0:1),"no write before validation");
        }
        var data=new ContentSnapshot();
        data.Items.Add(new Item{Id="remove",Name="Test"});
        var blocked=QuickRelease.Manual(data,new ContentSnapshot(),new());
        Check(blocked.Length==1&&blocked[0].Id=="remove","manual deletion");
        var manual=Path.Combine(work,"manual.zip");
        QuickRelease.Bundle(manual,new(){["Manual.changes.json"]=JsonSerializer.SerializeToUtf8Bytes(blocked)});
        using(var zip=ZipFile.OpenRead(manual))Check(zip.Entries.Count==1&&zip.Entries[0].Length>2,"handoff");
        Console.WriteLine("PASS direct preview, rejected previews, mismatched receipt, failed response and manual ZIP");

        using var job=new ReleaseJob();
        var rows=new List<ReleasePack>();
        foreach(var platform in new[]{"Android","Windows"}){
            foreach(var name in "avatar combat-vfx crafting enemies interface interiors inventory music pets sounds world media.index extra".Split(' ')){
                string file=name=="media.index"?name:(name=="extra"?platform=="Windows"?"layouts":"documents":name)+".irlpak";
                rows.Add(new(platform,file,256,new string('A',64),new string('A',64)));
            }
        }
        var preview=new ReleasePreview("770","0.0.179",rows.ToArray());
        Check(preview.CanSign&&!preview.Ready,"unchanged feed");
        preview.Files[0]=preview.Files[0] with{Hash=new string('B',64)};
        Check(preview.Ready,"modified pack");
        var enemy=Array.FindIndex(preview.Files,f=>f.Platform=="Android"&&f.Name=="enemies.irlpak");
        var bundled=preview.Files[enemy];
        preview.Files[enemy]=bundled with {Bytes=42233226};
        Check(preview.Ready&&preview.DownloadIssue==null,"current bundled enemy pack");
        Check(!(preview with {Android="769"}).CanSign,"old Android rejects larger enemy pack");
        preview.Files[enemy]=bundled with{Bytes=48L*1048576+1};
        Check(!preview.CanSign,"above archive limit");
        var desktop=Array.FindIndex(preview.Files,f=>f.Platform=="Windows"&&f.Name=="enemies.irlpak");
        preview.Files[enemy]=bundled;
        var originalDesktop=preview.Files[desktop];
        preview.Files[desktop]=originalDesktop with{Bytes=48L*1048576,Hash=new string('B',64)};
        Check(preview.Ready&&!(preview with{Windows="0.0.178"}).CanSign,"Windows replacement limit");
        preview.Files[desktop]=originalDesktop;
        preview.Files[enemy]=bundled;
        typeof(ReleaseJob).GetProperty("Preview")!.SetValue(job,preview);
        var candidate=Path.Combine(job.Folder,"Both-test.zip");
        QuickRelease.Bundle(candidate,new(){["sample"]=[1,2,3]});
        var receiptFile=PackReceipt.Deliver(job,Path.Combine(work,"_Patches"),"inputs");
        Check(receiptFile.Matches("inputs")&&!receiptFile.Matches("new")&&receiptFile.Zip!.EndsWith(@"Feed\Both-test.zip"),"delivery and no duplicate");
        var copied=receiptFile.RetryCopy(Path.Combine(work,"Connected"));
        Check(copied.Matches("inputs")&&copied==receiptFile.RetryCopy(Path.Combine(work,"Connected")),"outbox retry and identical copy");
        File.AppendAllText(receiptFile.Zip!,"changed");
        Check(!receiptFile.Matches("inputs"),"modified ZIP");
        var android=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../IRLMMO.Android"));
        var aab=Path.Combine(android,"app","release","app-release.aab");
        if(File.Exists(aab)){
            using var bundle=ZipFile.OpenRead(aab);
            Console.WriteLine("Local AAB "+ReleaseProjects.BundleVersion(bundle));
        }
        Console.WriteLine("PASS unchanged and changed previews, temporary feed delivery, hash mismatch and repeat saves");
    }
}

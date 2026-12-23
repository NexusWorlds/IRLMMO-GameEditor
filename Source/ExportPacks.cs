using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace IRLMMO.GameEditor;

internal sealed record PackReceipt(string Source,string? Zip,string? Digest)
{
    internal static string HashFile(string path){
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
    internal bool Matches(string source) => Source==source && (Zip==null || File.Exists(Zip)&&HashFile(Zip)==Digest);

    // A source fingerprint only skips repeat work. The build's signed manifest and
    // the original app baselines remain authoritative for actual pack changes.
    internal static string Fingerprint(string android,IReadOnlyDictionary<string,string> layouts){
        string root=Directory.GetParent(android)!.FullName;
        var files=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string folder in new[]{"main/assets","main/res","main/res-catalogue","debug/assets/ui"}){
            var path=Path.Combine(android,"app","src",folder);
            if(Directory.Exists(path))
                files.UnionWith(Directory.EnumerateFiles(path,"*",new EnumerationOptions{
                    RecurseSubdirectories=true,IgnoreInaccessible=false,AttributesToSkip=FileAttributes.ReparsePoint}));
        }
        var editor=Path.Combine(root,"IRLMMO.GameEditor","Source");
        if(Directory.Exists(editor))files.UnionWith(Directory.EnumerateFiles(editor,"*.json"));
        foreach(var f in new[]{Path.Combine(android,"config","inventory-pending.txt"),Path.Combine(android,"app","build.gradle.kts"),Path.Combine(root,"IRLMMO.Desktop","Client","IRLMMO.Desktop.csproj")})
            if(File.Exists(f))files.Add(f);
        var rows=files.Select(f=>{var i=new FileInfo(f);return $"{f}|{i.Length}|{i.LastWriteTimeUtc.Ticks}";});
        return WorkspaceState.Hash(rows.Concat(layouts.OrderBy(p=>p.Key).Select(p=>p.Key+"|"+HashFile(p.Value))).ToArray());
    }

    internal PackReceipt RetryCopy(string root){
        if(Zip==null||Digest==null||!Matches(Source))throw new InvalidDataException("The pending feed is missing or damaged.");
        var name=Path.GetFileNameWithoutExtension(Zip);
        var folder=Path.Combine(root,name);
        var target=Path.Combine(folder,"Feed",Path.GetFileName(Zip));
        if(!File.Exists(target)){
            var temp=Path.Combine(root,".preparing-"+Guid.NewGuid().ToString("N"));
            var feed=Directory.CreateDirectory(Path.Combine(temp,"Feed")).FullName;
            try{
                var copy=Path.Combine(feed,Path.GetFileName(Zip));
                File.Copy(Zip,copy);
                if(HashFile(copy)!=Digest)throw new IOException("Transfer copy failed verification.");
                Directory.Move(temp,folder);
            }catch{Directory.Delete(temp,true);throw;}
        }
        if(HashFile(target)!=Digest)throw new IOException("A different ZIP exists at the destination.");
        return this with{Zip=target};
    }

    internal static PackReceipt Deliver(ReleaseJob job,string root,string source){
        if(job.Preview?.Ready!=true)throw new InvalidDataException("No confirmed pack changes to deliver.");
        var path=job.Deliver(root,"Editor Save & Export");
        var zip=Directory.GetFiles(Path.Combine(path,"Feed"),"Both-*.zip").Single();
        return new(source,zip,HashFile(zip));
    }
}

public partial class MainWindow
{
    const string PatchRoot=@"Z:\_Patches";
    internal sealed class PackBuildRequired(string message):InvalidOperationException(message);
    string ExportFolder=>Directory.CreateDirectory(Path.Combine(storage.DraftsDirectory,"Release")).FullName;
    string LayoutFolder=>Directory.CreateDirectory(Path.Combine(ExportFolder,"Layouts")).FullName;
    Task<string>? initialInputs;

    void WatchPackInputs(string android){
        initialInputs=Task.Run(()=>PackReceipt.Fingerprint(android,new Dictionary<string,string>()));
    }

    sealed partial class ReleaseCentre
    {
        internal string FeedDestination { get; set; }=PatchRoot;
        public bool Working=>Busy;
        public void RefreshOverview(){if(index==4 && body!=null)Draw();}
        public void RestoreLayouts(){
            foreach(var f in Directory.GetFiles(owner.LayoutFolder,"*.json"))
                layouts.TryAdd(Path.GetFileName(f),f);
        }
        public void KeepLayouts(){
            RestoreLayouts();
            foreach(var pair in layouts.ToArray()){
                string to=Path.Combine(owner.LayoutFolder,pair.Key);
                if(!string.Equals(to,pair.Value,StringComparison.OrdinalIgnoreCase))
                    ContentFiles.WriteAtomic(to,tmp=>File.Copy(pair.Value,tmp));
                layouts[pair.Key]=to;
            }
        }

        public async Task<PackReceipt?> PrepareChanges(List<string> results){
            KeepLayouts();
            if(owner.androidDirectory is not {} android){
                if(layouts.Count>0)throw new InvalidOperationException("Locate the Android project to build saved layouts.");
                results.Add("Packs unchecked. Android project unavailable.");return null;
            }
            var receiptFile=Path.Combine(owner.ExportFolder,"last-pack.json");
            PackReceipt? prior=File.Exists(receiptFile)?JsonSerializer.Deserialize<PackReceipt>(File.ReadAllBytes(receiptFile)):null;
            var outbox=Path.Combine(owner.ExportFolder,"Outbox");
            string Pending(string zip,string reason)=>$"Packs updated locally. Could not copy to {FeedDestination}. {reason}\nSave & Export again after reconnecting, or publish this ZIP with Release Manager.\n{zip}";
            var chosen=new Dictionary<string,string>(layouts);
            var furniture=Path.Combine(owner.ExportFolder,"Furniture");
            var catalogue=Path.Combine(furniture,"catalog.json");
            var source=await Task.Run(()=>{
                var inputs=new Dictionary<string,string>(chosen);
                if(File.Exists(catalogue))
                    foreach(var file in Directory.GetFiles(furniture,"*.json"))inputs.Add("furniture/"+Path.GetFileName(file),file);
                return PackReceipt.Fingerprint(android,inputs);
            });
            var p=ReleaseProjects.Open(android);
            await Task.Run(p.RecoverBaselines);
            bool ready=PackSet.Read("Android",p.AndroidBase,p.Documents)!=null&&PackSet.Read("Windows",p.WindowsBase)!=null;
            if(ready)source=WorkspaceState.Hash(new[]{source,p.Android,p.Windows,PackReceipt.HashFile(p.AndroidBase),PackReceipt.HashFile(p.WindowsBase)});
            if(prior==null && !ready && chosen.Count==0 && !File.Exists(catalogue) && owner.initialInputs!=null){
                // Remember the first observed inputs even across a restart while waiting for build setup.
                prior=new(await owner.initialInputs,"",null);
                ContentFiles.WriteAtomic(receiptFile,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(prior)));
            }
            if(ready && prior!=null && await Task.Run(()=>prior.Matches(source))){
                if(prior.Zip!=null&&prior.Zip.StartsWith(outbox+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)){
                    PackReceipt copied;
                    try{copied=await Task.Run(()=>prior.RetryCopy(FeedDestination));}
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                        results.Add(Pending(prior.Zip,ex.Message));return prior;
                    }
                    ContentFiles.WriteAtomic(receiptFile,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(copied)));
                    results.Add("Packs copied. Please publish with Release Manager.\n"+copied.Zip);
                    return copied;
                }
                results.Add(prior.Zip==null?"Packs match the bundled versions.":"No new pack changes. Last feed\n"+prior.Zip);
                return prior;
            }
            if(!ready){
                string missing=string.Join(" and ",new[]{
                    PackSet.Read("Android",p.AndroidBase,p.Documents)==null?"Android "+p.Android:"",
                    PackSet.Read("Windows",p.WindowsBase)==null?"Windows "+p.Windows:""}.Where(x=>x!=""));
                string why="Pack comparison needs the original "+missing+" build files. See Releases > Advanced release tools > Build setup.";
                if(prior?.Zip==""&&prior.Source==source){
                    results.Add("No new pack inputs detected. "+why);
                    return null;
                }
                throw new PackBuildRequired(why);
            }
            var detail=new Queue<string>();
            var reporter=new Progress<string>(line=>{
                if(detail.Count>=6)detail.Dequeue();detail.Enqueue(line);
                if(owner.exporting)_=owner.Dispatcher.InvokeAsync(()=>owner.Status.Text=line);
            });
            using var current=new ReleaseJob();
            PackReceipt next;
            try{
                if(File.Exists(catalogue)){
                    var target=Directory.CreateDirectory(Path.Combine(current.Folder,"Furniture")).FullName;
                    foreach(var f in Directory.GetFiles(furniture,"*.json"))File.Copy(f,Path.Combine(target,Path.GetFileName(f)));
                }
                await current.Run(p,chosen,false,reporter,CancellationToken.None);
                if(current.Preview?.Complete!=true)throw new InvalidDataException("The pack preview is incomplete.");
                if(current.Preview.Files.Any(f=>f.Changed)&&current.Preview.DownloadIssue is {} issue)
                    throw new PackBuildRequired(issue);
                if(!current.Preview.Ready){
                    if(!string.IsNullOrEmpty(prior?.Zip))
                        throw new InvalidOperationException("All packs now match the app builds. Restore bundled content in Release Manager if the previous feed is live.");
                    results.Add("Packs match the original app builds.");
                    next=new(source,null,null);
                }else{
                    await owner.Dispatcher.InvokeAsync(()=>owner.Status.Text="Signing the Android and Windows feed...");
                    await current.Run(p,chosen,true,reporter,CancellationToken.None);
                    try{
                        next=await Task.Run(()=>PackReceipt.Deliver(current,FeedDestination,source));
                        results.Add("Packs updated. Please publish with Release Manager.\n"+next.Zip);
                    }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                        next=await Task.Run(()=>PackReceipt.Deliver(current,outbox,source));
                        results.Add(Pending(next.Zip!,ex.Message));
                    }
                }
            }catch(PackBuildRequired){throw;}
            catch(Exception ex){
                if(detail.Any(line=>line.Contains("outside the client size limit")||line.Contains("inventory changed:")||
                    line.Contains("Android document set changed")||line.Contains("UI check failed")))
                    throw new PackBuildRequired("Client build or integration required. "+ex.Message);
                throw new InvalidOperationException(ex.Message+"\n"+string.Join("\n",detail),ex);
            }
            ContentFiles.WriteAtomic(receiptFile,tmp=>File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(next)));
            return next;
        }
    }
}

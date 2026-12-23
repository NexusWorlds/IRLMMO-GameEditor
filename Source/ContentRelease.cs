using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace IRLMMO.GameEditor;

internal record ReleasePack(string Platform,string Name,long Bytes,string Hash,string? Baseline)
{
    public bool Changed => Baseline!=null && Baseline!=Hash;
    public string State => Baseline==null?"No baseline":Changed?"Update":"Bundled";
}
internal record ReleasePreview(string Android,string Windows,ReleasePack[] Files)
{
    public string? DownloadIssue {
        get {
            // Android validates all manifest entries, even when a bundled pack has no parts.
            var android=Files.Where(f=>f.Platform=="Android").ToArray();
            foreach(var file in android){
                var limit=file.Name switch {
                    "media.index"=>2,"documents.irlpak"=>8,"combat-vfx.irlpak"=>16,
                    "enemies.irlpak" when int.TryParse(Android,out int build)&&build>=770=>48,
                    "avatar.irlpak" or "pets.irlpak" or "enemies.irlpak" or "inventory.irlpak"=>32,_=>128
                };
                if(file.Bytes>limit*1048576L)
                    return $"Android checks even bundled packs. {file.Name} is {file.Bytes/1048576d:F1} MiB and exceeds the {limit} MiB limit. A client update is required.";
            }
            int winLimit=Version.TryParse(Windows,out var win)&&win>=new Version(0,0,179)?48:32;
            if(Files.Any(f=>f.Platform=="Windows"&&f.Name=="enemies.irlpak"&&f.Changed&&f.Bytes>winLimit*1048576L))
                return $"Windows {Windows} supports enemy replacements up to {winLimit} MiB.";
            return android.Sum(x=>x.Bytes)>512*1048576L?"Android manifest exceeds the 512 MiB limit.":null;
        }
    }
    public bool CanSign => Complete && DownloadIssue==null;
    public bool Complete => Files.Length==26 && Files.All(x=>x.Bytes>0 && x.Baseline!=null) &&
        new[]{"Android","Windows"}.All(platform=>{
            var rows=Files.Where(x=>x.Platform==platform);
            return PackSet.Valid(platform,rows.Select(x=>new KeyValuePair<string,string>(x.Name,x.Baseline!))) &&
                   PackSet.Valid(platform,rows.Select(x=>new KeyValuePair<string,string>(x.Name,x.Hash)));
        });
    public bool Ready => CanSign && Files.Any(x=>x.Changed);
    public string Summary(string platform)
    {
        var rows=Files.Where(x=>x.Platform==platform).ToArray();
        var changes=rows.Where(x=>x.Changed).ToArray();
        if(rows.Any(x=>x.Baseline==null))return $"{platform}   •   {rows.Length} checked   •   baseline needed";
        if(changes.Length==0)return $"{platform}   •   restores bundled content";
        return $"{platform}   •   {changes.Length} changed   •   {changes.Sum(x=>x.Bytes)/1e6:N2} MB";
    }
    public string Notes() => string.Join(Environment.NewLine,
        Files.Where(x=>x.Changed).GroupBy(x=>x.Name).Select(g=>$"- {g.Key}    {string.Join(" + ",g.Select(x=>x.Platform))}"));
}

internal record ReleaseProjects(string Root,string Android,string Windows)
{
    public string AndroidRoot=>Path.Combine(Root,"IRLMMO.Android");
    public string Desktop=>Path.Combine(Root,"IRLMMO.Desktop");
    public string AndroidBase=>Path.Combine(AndroidRoot,"config",$"android-{Android}-baseline.json");
    public string WindowsBase=>Path.Combine(Desktop,"ReleaseTool",$"windows-{Windows}-baseline.json");
    public string Documents=>Path.Combine(Desktop,"artifacts","Play-"+Android,"documents.irlpak");
    public string Runtime=>Path.Combine(AndroidRoot,"app","src","main","assets","ui");
    public string Editor=>Path.Combine(Root,"IRLMMO.GameEditor","Source");
    public static ReleaseProjects Open(string? android)
    {
        if(android==null)throw new InvalidOperationException("Locate IRLMMO.Android in the editor before preparing a release.");
        var root=Directory.GetParent(android)!.FullName;
        var code=Regex.Match(File.ReadAllText(Path.Combine(android,"app","build.gradle.kts")),@"(?m)^\s*versionCode\s*=\s*(\d+)").Groups[1].Value;
        var version=XDocument.Load(Path.Combine(root,"IRLMMO.Desktop","Client","IRLMMO.Desktop.csproj")).Descendants("Version").First().Value;
        if(!int.TryParse(code,out _)||!Version.TryParse(version,out _))throw new InvalidDataException("Cannot read the two app versions.");
        return new(root,code,version);
    }
    public string LayoutName(string path)
    {
        if(new FileInfo(path).Length>48_000_000)throw new InvalidDataException("The UI export exceeds 48 MB.");
        using var doc=JsonDocument.Parse(File.ReadAllText(path));
        var root=doc.RootElement;
        if(root.TryGetProperty("tutorials",out var courses)&&courses.ValueKind==JsonValueKind.Array && courses.GetArrayLength()>0)
        {
            TutorialDocument.Open(path).Validate();
            return "Tutorials.json";
        }
        if(root.TryGetProperty("actions",out _) && root.TryGetProperty("colors",out _) && root.TryGetProperty("images",out _))
        {
            MainWindow.CheckReleaseRadial(path);
            return "RadialMenu.editor.json";
        }
        if(root.TryGetProperty("screen",out var screen)&&root.TryGetProperty("nodes",out var nodes)&&nodes.ValueKind==JsonValueKind.Array){
            CombatLayout.Open(path);
            foreach(var file in Directory.EnumerateFiles(Editor,"*.json").Where(f=>f.EndsWith(".editor.json")||f.EndsWith(".layout.json"))){
                using var candidate=JsonDocument.Parse(File.ReadAllText(file));
                if(candidate.RootElement.TryGetProperty("screen",out var expected)&&expected.GetString()==screen.GetString())
                    return Path.GetFileName(file);
            }
        }
        throw new InvalidDataException("Choose an exported UI layout, radial menu or Tutorials.json. A world draft, dungeon or course draft cannot go into a client pack.");
    }
    // Read only the root manifest attributes in the Android App Bundle's AAPT2 protobuf.
    static IEnumerable<byte[]> Fields(byte[] data,int field)
    {
        using var input=new BinaryReader(new MemoryStream(data));
        while(input.BaseStream.Position<data.Length){
            int tag=input.Read7BitEncodedInt();
            if((tag&7)==0){input.Read7BitEncodedInt64();continue;}
            if((tag&7)!=2)throw new InvalidDataException("Unsupported Android manifest encoding.");
            int length=input.Read7BitEncodedInt();
            if(length<0||length>input.BaseStream.Length-input.BaseStream.Position)throw new InvalidDataException("Incomplete Android manifest.");
            var value=input.ReadBytes(length);
            if((tag>>3)==field)yield return value;
        }
    }
    internal static string BundleVersion(ZipArchive bundle)
    {
        var entry=bundle.GetEntry("base/manifest/AndroidManifest.xml");
        if(entry==null||entry.Length>4_194_304)throw new InvalidDataException("Select an Android Studio release AAB.");
        using var input=entry.Open();
        var data=new byte[entry.Length];input.ReadExactly(data);
        var attributes=Fields(Fields(data,1).Single(),4).ToArray();
        string Attribute(string key)=>Encoding.UTF8.GetString(Fields(attributes.Single(a=>
            Encoding.UTF8.GetString(Fields(a,2).Single())==key),3).Single());
        if(Attribute("package")!="com.nexusworlds.irlmmo")throw new InvalidDataException("This AAB belongs to another app.");
        return Attribute("versionCode");
    }
    internal void RecoverBaselines()
    {
        if(!File.Exists(WindowsBase)){
            string archive=Path.Combine(Desktop,"artifacts","Windows-"+Windows);
            string saved=Path.Combine(archive,Path.GetFileName(WindowsBase));
            if(File.Exists(saved)){
                var packs=PackSet.Read("Windows",saved)??throw new InvalidDataException("Invalid Windows release baseline.");
                string client=Path.Combine(archive,"Client");
                var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(client,"IRLMMO.Desktop.exe")).ProductVersion;
                if(version?.Split('+')[0]!=Windows)throw new InvalidDataException("The archived Windows client version differs from the target.");
                foreach(var (name,hash) in packs){
                    if(name is "layouts.irlpak" or "combat-vfx.irlpak")continue; // Embedded in the release.
                    if(!PackReceipt.HashFile(Path.Combine(client,"Content","packs",name)).Equals(hash,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"The archived Windows {name} differs from its baseline.");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(WindowsBase)!);
                Create(WindowsBase,JsonSerializer.SerializeToUtf8Bytes(packs,new JsonSerializerOptions{WriteIndented=true}));
            }
        }
        if(File.Exists(AndroidBase)&&File.Exists(Documents))return;
        var app=Path.Combine(AndroidRoot,"app");
        (Dictionary<string,string> Packs,byte[] Docs)? found=null;
        foreach(var dir in new[]{Path.GetDirectoryName(Documents)!,Path.Combine(app,"release"),Path.Combine(app,"build","outputs","bundle","release")}){
            var path=Path.Combine(dir,"app-release.aab");
            if(!File.Exists(path))continue;
            using var bundle=ZipFile.OpenRead(path);
            if(BundleVersion(bundle)!=Android)continue;
            var candidate=ReadBundle(bundle);
            if(found is {} prior && !prior.Packs.SequenceEqual(candidate.Packs))
                throw new InvalidDataException($"Conflicting bundles for Android {Android}. Select the original release AAB in Build setup.");
            found=candidate;
        }
        if(found is {} match)SaveBundle(match.Packs,match.Docs);
    }
    public void ImportBundle(string path)
    {
        using var bundle=ZipFile.OpenRead(path);
        var code=BundleVersion(bundle);
        if(code!=Android)throw new InvalidDataException($"This AAB is Android {code}. Select the exact Play bundle for build {Android}.");
        var match=ReadBundle(bundle);
        SaveBundle(match.Packs,match.Docs);
    }
    static (Dictionary<string,string> Packs,byte[] Docs) ReadBundle(ZipArchive bundle)
    {
        var table=new Dictionary<string,string>();
        byte[] docs=[];
        foreach(var name in "avatar combat-vfx crafting documents enemies interface interiors inventory music pets sounds world media.index".Split(' ')){
            var file=name=="media.index"?name:name+".irlpak";
            var entry=bundle.Entries.SingleOrDefault(e=>e.FullName=="base/assets/packs/"+file);
            if(entry==null||entry.Length<12||entry.Length>(name=="documents"?8:128)*1048576L)
                throw new InvalidDataException($"Missing or invalid Android pack {file}.");
            using var stream=entry.Open();
            if(name=="documents"){
                docs=new byte[entry.Length];stream.ReadExactly(docs);
                table[file]=Convert.ToHexString(SHA256.HashData(docs));
            }else table[file]=Convert.ToHexString(SHA256.HashData(stream));
        }
        return (table,docs);
    }
    void SaveBundle(Dictionary<string,string> table,byte[] docs)
    {
        if(File.Exists(AndroidBase)){
            var previous=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(AndroidBase))!;
            if(previous.Count!=table.Count||table.Any(x=>previous.GetValueOrDefault(x.Key)!=x.Value))
                throw new InvalidDataException("A different baseline exists for this build. Use the original Play bundle or a new build number.");
        }
        if(File.Exists(Documents)&&!File.ReadAllBytes(Documents).SequenceEqual(docs))
            throw new InvalidDataException("The archived documents differ from this bundle. Check which AAB went to Play.");
        Directory.CreateDirectory(Path.GetDirectoryName(Documents)!);
        if(!File.Exists(Documents))Create(Documents,docs);
        if(!File.Exists(AndroidBase))Create(AndroidBase,JsonSerializer.SerializeToUtf8Bytes(table,new JsonSerializerOptions{WriteIndented=true}));
    }
    static void Create(string destination,byte[] bytes){
        var tmp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(tmp,bytes);File.Move(tmp,destination);}finally{File.Delete(tmp);}
    }
}

// The reviewed snapshot is private to this editor session. Only the verified ZIP leaves it.
internal sealed class ReleaseJob : IDisposable
{
    public readonly string Folder=Directory.CreateTempSubdirectory("IRL-").FullName;
    public ReleasePreview? Preview {get;private set;}
    public string[] Changes {get;private set;}=[];
    string? reviewHash;
    public void Dispose(){
        try{Directory.Delete(Folder,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public async Task Run(ReleaseProjects projects,Dictionary<string,string> layouts,bool sign,
        IProgress<string> progress,CancellationToken token)
    {
        string manifest=Path.Combine(Folder,"preview.json");
        if(sign && (Preview?.CanSign!=true||reviewHash==null))throw new InvalidOperationException("Prepare a preview with both baselines first.");
        if(!sign){
            var inputs=new Dictionary<string,string>();
            foreach(var (name,path) in layouts){
                var frozen=Path.Combine(Directory.CreateDirectory(Path.Combine(Folder,"UI exports")).FullName,name);
                File.Copy(path,frozen);
                if(projects.LayoutName(frozen)!=name)throw new InvalidDataException($"The saved screen for {name} changed. Select its export again.");
                inputs.Add(name,frozen);
            }
            File.WriteAllText(Path.Combine(Folder,"inputs.json"),JsonSerializer.Serialize(inputs));
        }
        var script=Path.Combine(AppContext.BaseDirectory,"Build-ContentFeed.ps1");
        var start=new ProcessStartInfo("pwsh.exe"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            RedirectStandardError=true,RedirectStandardInput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Folder};
        foreach(var value in new[]{"-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-File",script,"-Workspace",projects.Root,
            "-Job",Folder,"-Action",sign?"Sign":"Preview"})start.ArgumentList.Add(value);
        if(sign){start.ArgumentList.Add("-ReviewHash");start.ArgumentList.Add(reviewHash!);}
        using var process=new Process{StartInfo=start};
        try{process.Start();}catch(System.ComponentModel.Win32Exception ex){
            throw new InvalidOperationException("Cannot start pwsh.exe. Install PowerShell 7 on this build PC, then reopen the editor.",ex);
        }
        process.StandardInput.Close();
        using var cancel=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}});
        async Task Read(StreamReader source){
            while(await source.ReadLineAsync() is {} line)progress.Report(line);
        }
        await Task.WhenAll(Read(process.StandardOutput),Read(process.StandardError),process.WaitForExitAsync());
        token.ThrowIfCancellationRequested();
        if(process.ExitCode!=0)throw new InvalidOperationException("The pack builder stopped. Read the last lines below, correct the issue and prepare a fresh preview.");
        if(!sign){
            var bytes=File.ReadAllBytes(manifest);
            reviewHash=Convert.ToHexString(SHA256.HashData(bytes));
            Preview=JsonSerializer.Deserialize<ReleasePreview>(bytes)!;
            if(Preview.Android!=projects.Android||Preview.Windows!=projects.Windows||Preview.Files.Length!=26)
                throw new InvalidDataException("App targets changed. Refresh Build setup and preview again.");
            Changes=JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(Folder,"changes.json")))!;
        }
    }
    public string Deliver(string root,string notes)
    {
        var zip=Directory.GetFiles(Folder,"Both-*.zip").Single();
        var name=Path.GetFileNameWithoutExtension(zip);
        var path=Path.Combine(root,name);
        var temp=Directory.CreateDirectory(Path.Combine(root,".preparing-"+Guid.NewGuid().ToString("N"))).FullName;
        try{
            var feed=Directory.CreateDirectory(Path.Combine(temp,"Feed")).FullName;
            var output=Path.Combine(feed,Path.GetFileName(zip));
            File.Copy(zip,output);
            var selections=Path.Combine(Folder,"UI exports");
            if(Directory.Exists(selections)){
                var exported=Directory.CreateDirectory(Path.Combine(temp,"UI exports")).FullName;
                foreach(var json in Directory.GetFiles(selections,"*.json"))
                    File.Copy(json,Path.Combine(exported,Path.GetFileName(json)));
            }
            static string Digest(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
            var hash=Digest(zip);
            if(hash!=Digest(output))throw new IOException("Transfer copy failed verification.");
            File.WriteAllText(Path.Combine(temp,"Release notes.txt"),$"{name}\n\n{notes.Trim()}\n\nClient packs compared with the original app builds\n{Preview!.Notes()}\n\nSHA-256  {hash}\n");
            File.WriteAllText(Path.Combine(temp,"Start here.txt"),$"""
                {name}
                Only client content is included. Leave the signed ZIP intact.
                1. Open Release Manager and choose Game content.
                2. Select the signed ZIP in Feed and check the target builds, Android {Preview.Android} and Windows {Preview.Windows}.
                3. Publish and verify downloads. Keep the ZIP intact.
                4. Return to login on each device and accept the update.
                The UI exports folder contains recovery copies for the editor.
                """);
            Directory.Move(temp,path);
            return path;
        }catch{Directory.Delete(temp,true);throw;}
    }
}

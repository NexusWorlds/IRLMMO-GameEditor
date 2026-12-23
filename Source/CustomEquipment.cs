using IRLMMO.Visuals;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

internal sealed class GearDraft:IDisposable
{
    const string atlas="fantasy_character.atlas",json="fantasy_character.json",page="custom_equipment.png";
    static readonly string[] pages=[page,"custom_equipment2.png","custom_equipment3.png","custom_equipment4.png"];
    readonly string root,source,stage,pin,temp;
    internal string IconFile=>Path.Combine(root,"..","IRLMMO.GameEditor","GeneratedArt",template.Category+"_"+Style+".png");
    internal int FirstPage {get;set;}
    internal bool Mesh(int part)=>parts[part].Part["type"]?.ToString() is "mesh" or "linkedmesh";
    readonly AvatarLayer template;
    readonly Dictionary<string,byte[]> baseline=new();
    readonly List<(string Name,JsonObject Part)> parts=[];
    readonly JsonObject skin;
    readonly int index;
    internal string[] Parts=>parts.Select(p=>p.Name).ToArray();
    internal string Pack=>Path.Combine(temp,"desktop","avatar.irlpak");
    internal string Stage=>stage;
    internal int Style=>index-1;
    internal string Skin=>template.Category+"/"+template.Category+"_f_"+index;
    internal (int Width,int Height) Size(int part)=>((int)parts[part].Part["width"]!.GetValue<double>(),(int)parts[part].Part["height"]!.GetValue<double>());
    internal static BitmapSource Read(string file) {
        using var stream=File.OpenRead(file);
        if(stream.Length>8388608)throw new InvalidDataException("Choose an image under 8 MB.");
        var image=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
        if(image.PixelWidth>4096 || image.PixelHeight>4096)throw new InvalidDataException("Maximum dimensions are 4096 × 4096.");
        var result=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);result.Freeze();return result;
    }
    internal GearDraft(string android,AvatarLayer layer){
        root=Path.GetFullPath(android);template=layer;
        if(!layer.Equipment)throw new InvalidDataException("Choose original equipment as a template.");
        source=Path.Combine(root,"app","src","main","assets","avatar","layerlab");
        pin=Path.Combine(root,"config","avatar.sha256");
        foreach(string f in pages.Concat(new[]{atlas,json,"avatar.sha256"}))baseline[f]=File.ReadAllBytes(f=="avatar.sha256"?pin:Path.Combine(source,f));
        var all=JsonNode.Parse(baseline[json])!["skins"]!.AsArray().OfType<JsonObject>().ToArray();
        skin=all.Single(s=>s["name"]!.ToString()==layer.Skin);
        foreach(var (slot,entries) in skin["attachments"]!.AsObject())
            foreach(var (name,entry) in entries!.AsObject())
                if(entry is JsonObject o && (o["type"]?.ToString()??"region") is "region" or "mesh" or "linkedmesh" && o["width"]!=null && o["height"]!=null)
                    parts.Add((slot+" / "+name,o));
        if(parts.Count==0)throw new InvalidDataException("No textured parts on this skin.");
        index=1001;
        while(index<=2000 && all.Any(s=>s["name"]!.ToString()==Skin))index++;
        if(index>2000)throw new InvalidDataException("No free custom style IDs.");
        temp=Path.Combine(Path.GetTempPath(),"irl-gear-"+Guid.NewGuid().ToString("N"));
        stage=Path.Combine(temp,"assets","avatar","layerlab");
        Directory.CreateDirectory(stage);
        foreach(var f in Directory.EnumerateFiles(source,"*.webp"))File.Copy(f,Path.Combine(stage,Path.GetFileName(f)));
    }
    internal static BitmapSource Fit(BitmapSource image,int w,int h,double x,double y,double scale,double angle){
        var visual=new DrawingVisual();
        var ratio=Math.Min(w/image.Width,h/image.Height)*scale/100;
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new TranslateTransform(w/2d+x,h/2d-y));
            dc.PushTransform(new RotateTransform(angle));
            var width=image.Width*ratio;var height=image.Height*ratio;
            dc.DrawImage(image,new Rect(-width/2,-height/2,width,height));
            dc.Pop();dc.Pop();
        }
        var frame=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        frame.Render(visual);frame.Freeze();return frame;
    }
    static void Encode(BitmapSource image,string file){
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using var stream=File.Create(file);png.Save(stream);
    }
    internal void Prepare(string label,int part,BitmapSource art)=>Prepare(label,new Dictionary<int,BitmapSource>{{part,art}});
    internal void Prepare(string label,IReadOnlyDictionary<int,BitmapSource> replacements){
        label=label.Trim();
        if(label.Length is <1 or >48 || label.Any(char.IsControl))throw new InvalidDataException("Enter a name of 1 to 48 characters.");
        if(replacements.Count==0)throw new InvalidDataException("Choose artwork or edit a part first.");
        foreach(var (number,image) in replacements){
            if(number<0 || number>=parts.Count)throw new InvalidDataException("Unknown template part.");
            if(Size(number)!=(image.PixelWidth,image.PixelHeight))throw new InvalidDataException("Unexpected dimensions for "+parts[number].Name);
        }
        var original=Encoding.UTF8.GetString(baseline[atlas]).Replace("\r\n","\n").TrimEnd();
        var sections=original.Split("\n\n").ToList();
        var next=skin.DeepClone().AsObject();
        foreach(var file in pages)File.WriteAllBytes(Path.Combine(stage,file),baseline[file]);
        if(FirstPage is <0 or >=4)throw new InvalidDataException("Unknown page.");
        void Place(int number,BitmapSource image){
            int w=image.PixelWidth,h=image.PixelHeight;
            var pixels=new byte[w*h*4];
            new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0).CopyPixels(pixels,w*4,0);
            if(!Enumerable.Range(0,w*h).Any(i=>pixels[i*4+3]>16))throw new InvalidDataException(parts[number].Name+" is blank or outside the frame. Check its alignment.");
            foreach(string file in pages.Skip(FirstPage)){
                int section=sections.FindIndex(s=>s.StartsWith(file+"\n",StringComparison.Ordinal));
                if(section<0)throw new InvalidDataException("Missing page "+file);
                int px=2,py=2,rowHeight=0;
                foreach(Match m in Regex.Matches(sections[section],@"bounds:\s*(\d+),(\d+),(\d+),(\d+)")){
                    int N(int i)=>int.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture);
                    if(N(2)!=py){py=N(2);rowHeight=0;}
                    px=N(1)+N(3)+4;rowHeight=Math.Max(rowHeight,N(4));
                }
                if(px+w+2>1024){px=2;py+=rowHeight+4;}
                if(py+h+2>1024 || px+w+2>1024)continue;
                var destination=Path.Combine(stage,file);
                var old=Read(destination);
                var canvas=old.PixelWidth==8?new WriteableBitmap(1024,1024,96,96,PixelFormats.Bgra32,null):new WriteableBitmap(old);
                canvas.WritePixels(new Int32Rect(px,py,w,h),pixels,w*4,0);
                Encode(canvas,destination);
                string region=$"custom/{template.Category}_{index}_{number}";
                sections[section]=sections[section].Replace("size:8,8","size:1024,1024")+$"\n{region}\nbounds:{px},{py},{w},{h}";
                var names=parts[number].Name.Split(" / ",2);
                var attachment=next["attachments"]![names[0]]![names[1]]!.AsObject();
                if(attachment["type"]?.ToString()=="mesh"){
                    // Spine uses the template's UVs, weights and deform timelines for a linked mesh.
                    foreach(var field in new[]{"uvs","triangles","vertices","hull","edges"})attachment.Remove(field);
                    attachment["type"]="linkedmesh";attachment["skin"]=template.Skin;attachment["parent"]=names[1];
                }
                attachment["name"]=region;attachment["path"]=region;
                return;
            }
            throw new InvalidDataException("No space on the selected or following pages.");
        }
        // One cloned skin, one set of atlas pages, independent of the active editor tab.
        foreach(var (number,image) in replacements.OrderBy(p=>p.Key))Place(number,image);
        File.WriteAllText(Path.Combine(stage,atlas),string.Join("\n\n",sections)+"\n");
        next["name"]=Skin;next["displayName"]=label;next["sourceSkin"]=template.Skin;
        var raw=Encoding.UTF8.GetString(baseline[json]);
        using var old=System.Text.Json.JsonDocument.Parse(raw);
        var array=old.RootElement.GetProperty("skins").GetRawText();
        int end=raw.IndexOf(array,StringComparison.Ordinal)+array.Length-1;
        File.WriteAllText(Path.Combine(stage,json),raw.Insert(end,","+next.ToJsonString()));
        AvatarPreview.Invalidate();
        var icon=parts.Count==1?ArtFile.Icon(replacements[0]):GarmentIcon(AvatarPreview.Load(stage).Isolate(Skin));
        Encode(icon,Path.Combine(temp,"icon.png"));
    }
    static BitmapSource GarmentIcon(DrawingImage drawing){
        if(drawing.Width<=0 || drawing.Height<=0)throw new InvalidDataException("The assembled garment has no visible artwork.");
        var visual=new DrawingVisual();
        double scale=112/Math.Max(drawing.Width,drawing.Height);
        double w=drawing.Width*scale,h=drawing.Height*scale;
        using(var dc=visual.RenderOpen())dc.DrawImage(drawing,new Rect((128-w)/2,(128-h)/2,w,h));
        var icon=new RenderTargetBitmap(128,128,96,96,PixelFormats.Pbgra32);
        icon.Render(visual);icon.Freeze();return icon;
    }
    void Build(string assets,string dest,string mode){
        var proc=new ProcessStartInfo("java.exe"){CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true};
        foreach(var arg in new[]{Path.Combine(root,"tools","ActorPacks.java"),assets,Path.Combine(temp,dest),mode})proc.ArgumentList.Add(arg);
        using var job=Process.Start(proc)??throw new IOException("Install JDK 21 for local pack review.");
        string error=job.StandardError.ReadToEnd();job.WaitForExit();
        if(job.ExitCode!=0)throw new InvalidDataException(error);
    }
    internal void Animate(){
        foreach(var f in Directory.EnumerateFiles(stage,"*.webp"))if(!File.Exists(f+".png"))Encode(Read(f),f+".png");
        Build(Path.Combine(temp,"assets"),"desktop","avatar-windows");
    }
    internal string Save(){
        Build(Path.Combine(root,"app","src","main","assets"),"original","avatar-review");
        if(File.ReadAllText(Path.Combine(temp,"original","avatar.sha256")).Trim()!=Encoding.UTF8.GetString(baseline["avatar.sha256"]).Trim())
            throw new IOException("The current avatar pack does not match its reviewed version. Review those edits first.");
        Build(Path.Combine(temp,"assets"),"mobile","avatar-review");
        var backup=Path.Combine(root,"..","_backups","CustomGear-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        string Dest(string f)=>f=="avatar.sha256"?pin:Path.Combine(source,f);
        Directory.CreateDirectory(Path.GetDirectoryName(IconFile)!);
        var saved=new List<string>();
        foreach(var f in baseline.Keys){
            if(!baseline[f].SequenceEqual(File.ReadAllBytes(Dest(f))))throw new IOException("Avatar files changed. Reopen the importer.");
            File.WriteAllBytes(Path.Combine(backup,f),baseline[f]);
        }
        try{
            foreach(var f in pages.Concat(new[]{atlas,json,"avatar.sha256"})){
                var candidate=Path.Combine(f=="avatar.sha256"?Path.Combine(temp,"mobile"):stage,f);
                var tmp=Dest(f)+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    File.Copy(candidate,tmp);
                    if(!baseline[f].SequenceEqual(File.ReadAllBytes(Dest(f))))throw new IOException("Concurrent artwork change.");
                    File.Replace(tmp,Dest(f),null);saved.Add(f);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
            File.Copy(Path.Combine(temp,"icon.png"),IconFile,false);
        }catch{foreach(var f in saved)File.WriteAllBytes(Dest(f),baseline[f]);throw;}
        AvatarPreview.Invalidate();return backup;
    }
    public void Dispose(){
        if(Directory.Exists(temp) && Path.GetFileName(temp).StartsWith("irl-gear-") && Path.GetDirectoryName(temp)==Path.TrimEndingDirectorySeparator(Path.GetTempPath()))
            Directory.Delete(temp,true);
    }
}


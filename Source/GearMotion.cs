using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

// Local development preview through the Windows renderer, using its verified bundled avatar pack.
internal sealed class GearMotion : IDisposable
{
    private readonly Process process;
    internal static bool Wide(AvatarLayer layer)=>layer.Key is "gearRightStyle" or "gearLeftStyle";
    internal int FrameWidth {get;}
    private readonly JsonObject original;
    internal GearMotion(string android,AvatarLayer layer,string? previewPack=null,bool wide=false)
    {
        FrameWidth=wide||Wide(layer)?440:320;
        string content=Path.GetFullPath(Path.Combine(android,"..","IRLMMO.Desktop","Client","Content"));
        var runtime=Path.Combine(content,"spine-runtime");
        var pack=previewPack??Path.Combine(content,"packs","avatar.irlpak");
        if(!File.Exists(Path.Combine(runtime,"com","nexusworlds","irlmmo","VisualFx.class")) || !File.Exists(pack))
            throw new IOException("Build the sibling Desktop client to enable animation.");
        original=JsonSerializer.SerializeToNode(AvatarLayer.Wear([layer]),WorldReview.Json)!.AsObject();
        var info=new ProcessStartInfo("java.exe"){
            WorkingDirectory=runtime,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new System.Text.UTF8Encoding(false)
        };
        foreach(var arg in new[]{"-Djava.awt.headless=true","-cp",".;spine-libgdx-4.2.12.jar;gdx-1.14.0.jar",
            "AvatarRenderer",pack,File.ReadAllText(Path.ChangeExtension(pack,"sha256")).Trim()})info.ArgumentList.Add(arg);
        process=Process.Start(info)??throw new IOException("Could not start the Windows avatar renderer.");
        process.BeginErrorReadLine();
    }

    internal float[] Anchor {get;}=new float[4];
    internal async Task<BitmapSource> Frame(string animation,bool facing,JsonObject? effects,long sample=-1,JsonObject? outfit=null,int budget=18)
    {
        int w=FrameWidth,h=340;
        var appearance=(outfit??original).DeepClone();
        if(effects!=null)appearance["equipmentVisuals"]=effects;
        // A sampled frame sets track time directly and advances the Spine mix clock by zero.
        // Keep each clip on its own track so a crossfade cannot hold the previous pose.
        var key=effects==null?"before":"after";
        if(sample>=0)key+="/"+animation;
        var request=new {sample,guides=true,budget,key,appearance,animation,loop=true,facing,w,h,scale=1,y=0,bx=-135,by=-28,bw=270,bh=287};
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token=stop.Token;
        var stdout=process.StandardOutput.BaseStream;
        await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(),token).ConfigureAwait(false);
        await process.StandardInput.FlushAsync(token).ConfigureAwait(false);
        byte[] header=new byte[4];
        await stdout.ReadExactlyAsync(header,token).ConfigureAwait(false);
        if(BinaryPrimitives.ReadInt32BigEndian(header)!=w*h*4)throw new InvalidDataException("Unexpected renderer output.");
        var data=System.Buffers.ArrayPool<byte>.Shared.Rent(w*h*4);
        try {
            await stdout.ReadExactlyAsync(data.AsMemory(0,w*h*4),token).ConfigureAwait(false);
            var guides=new byte[16];
            await stdout.ReadExactlyAsync(guides,token).ConfigureAwait(false);
            for(int i=0;i<4;i++)Anchor[i]=BinaryPrimitives.ReadSingleBigEndian(guides.AsSpan(i*4,4));
            var source=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4);
            source.Freeze();
            return source;
        } finally { System.Buffers.ArrayPool<byte>.Shared.Return(data); }
    }

    public void Dispose()
    {
        try { if(!process.HasExited)process.Kill(); }
        catch(InvalidOperationException) {}
        finally { process.Dispose(); }
    }
}

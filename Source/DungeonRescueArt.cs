using System.IO;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.GameEditor;

internal sealed partial class DungeonImages
{
    internal Func<RescueDisplay,ContentRecord?,ImageSource?>? RescueSource { get; set; }
    private readonly Dictionary<RescueDisplay,BitmapSource> rescueSprites = [];
    internal void ClearRescueSprites() => rescueSprites.Clear();

    internal BitmapSource? RescueSprite(RescueDisplay display,ContentSnapshot data)
    {
        if (rescueSprites.TryGetValue(display,out var cached)) return cached;
        var record = display.Resolve(data);
        if (record == null && (display.Kind != "random" || display.Look == null)) return null;
        if (RescueSource?.Invoke(display,record) is not { Width: >0, Height: >0 } image) return null;
        const int size = 192;
        bool item = display.Kind == "item";
        var factor = (item ? 144 : 184) / Math.Max(image.Width,image.Height);
        var width = image.Width * factor;
        var height = image.Height * factor;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawImage(image,new Rect((size-width)/2,item ? (size-height)/2 : size-height,width,height));
        var bitmap = new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        if (rescueSprites.Count >= 256) rescueSprites.Clear();
        return rescueSprites[display] = bitmap;
    }

    // Only export transparent artwork. A display must never become a second NPC or a loot definition.
    internal List<(DungeonAsset Asset,byte[] Data)> RescueAssets(DungeonDefinition map,ContentSnapshot data,
        JsonObject layout,DungeonAsset[] existing)
    {
        var generated = new List<(DungeonAsset Asset,byte[] Data)>();
        var used = new Dictionary<RescueDisplay,string>();
        var objects = layout["objects"]!.AsArray();
        for (int i=0;i<map.Objects.Count;i++)
        {
            if (map.Objects[i].Display is not {} source) continue;
            if (!used.TryGetValue(source,out var id))
            {
                var sprite = RescueSprite(source,data) ?? throw new InvalidDataException("Missing rescue artwork.");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(sprite));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                var bytes = stream.ToArray();
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                id = (source.Kind == "item" ? "rescue_item_" : "rescue_npc_") + hash;
                while (existing.Any(a=>a.Id==id || a.File.Equals(id+".png",StringComparison.OrdinalIgnoreCase))) id+="_";
                if (!generated.Any(entry=>entry.Asset.Id==id))
                    generated.Add((new(id,"Rescue",id+".png",sprite.PixelWidth,sprite.PixelHeight,1,1,hash),bytes));
                used[source]=id;
            }
            var row = objects[i]!.AsObject();
            row.Remove("display");
            row["assetId"]=id;
            row["spriteIndex"]=0;
        }
        return generated;
    }
}

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private static bool UsesAvatar(Npc npc) =>
            npc.Appearance.AdditionalFields?.GetValueOrDefault("renderer").ToString() != "sprite";

        private ImageSource? RescueSource(RescueDisplay display,ContentRecord? record)
        {
            try
            {
                if (record is Item item) return owner.GetIconCatalogue()?.ForItem(item)?.Artwork;
                var look = record is Npc npc && UsesAvatar(npc) ? npc.Appearance : display.Look;
                return look != null && owner.avatarDirectory is {} root ? AvatarPreview.Load(root).Render(look) : null;
            }
            catch (Exception e) when (IsFileError(e) || e is FormatException or NotSupportedException or InvalidOperationException)
            {
                return null;
            }
        }

        private void SetRescueDisplay(DungeonObject obj, RescueDisplay? display)
        {
            obj.Display=display;
            obj.AssetId=null;
            obj.SpriteIndex=0;
            obj.SpriteTiles=null;
            obj.Animation=null;
            obj.InteractionVisual ??= new(){Transition=DungeonTransition.Fade,DurationMilliseconds=DungeonInteractionVisual.RescueFadeMs,
                HideWhenOpen=true,OpenClearsCollision=false};
            Changed();
            RenderInspector();
        }

        private void RescueSettings(StackPanel panel,DungeonObject obj)
        {
            var source=obj.Display;
            var record=source?.Resolve(owner.working);
            var picture=source!=null ? images.RescueSprite(source,owner.working) :
                obj.AssetId is {} asset ? canvas.Artwork?.Invoke(asset,obj.SpriteIndex) : null;
            var title=source?.Kind=="random" ? "Random NPC" : record?.Name ??
                (obj.AssetId!=null ? "Selected tile" : "Choose artwork");
            var header=new DockPanel { Margin=new Thickness(0,6,0,4) };
            var preview=new Image { Source=picture, Width=72,Height=72,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,8,0) };
            if (picture!=null) header.Children.Add(preview);
            var labels=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            labels.Children.Add(owner.Label(title));
            labels.Children.Add(owner.Hint(picture==null && source!=null
                ? "Missing artwork. Check the Android folder or choose another picture."
                : "Display only. The interaction below controls quest credit."));
            header.Children.Add(labels);
            panel.Children.Add(header);
            panel.Children.Add(Buttons(owner.Button("Choose NPC",()=>{
                if(PickContent("Choose an NPC appearance",owner.working.Npcs.Where(UsesAvatar)) is Npc npc)
                    SetRescueDisplay(obj,new("npc",npc.Id));
            }),owner.Button(source?.Kind=="random"?"Reroll NPC":"Random NPC",()=>SetRescueDisplay(obj,RescueDisplay.RandomNpc()))));
            panel.Children.Add(Buttons(owner.Button("Choose item",()=>{
                if(PickContent("Choose an item picture",owner.working.Items) is Item item)
                    SetRescueDisplay(obj,new("item",item.Id));
            }),owner.Button("Use tile",()=>{
                if (Art is not {} sheet) { status.Text="Select a tile under Tiles first.";return; }
                RememberArtwork(sheet);
                obj.Display=null;obj.AssetId=sheet.Id;obj.SpriteIndex=frame;
                obj.SpriteTiles=null;obj.Animation=SelectedAnimation(frame);
                Changed();RenderInspector();
            }),owner.Button("Clear",()=>SetRescueDisplay(obj,null))));

            if(obj.InteractionVisual is not {} visual)
            {
                panel.Children.Add(owner.Button("Add collection fade",()=>{
                    obj.InteractionVisual=new(){Transition=DungeonTransition.Fade,DurationMilliseconds=DungeonInteractionVisual.RescueFadeMs,HideWhenOpen=true,OpenClearsCollision=false};
                    Changed();RenderInspector();
                }));
                return;
            }
            var states=Editable(visual);
            var mode=Options("On collection",new[]{
                new Choice(DungeonTransition.Fade,"Fade out"),new Choice(DungeonTransition.Instant,"Disappear"),
                new Choice(DungeonTransition.SlideUp,"Slide up"),new Choice(DungeonTransition.SlideDown,"Slide down"),
                new Choice(DungeonTransition.SlideLeft,"Slide left"),new Choice(DungeonTransition.SlideRight,"Slide right"),
                new Choice(DungeonTransition.Frames,"Frame-by-frame")
            },visual.Transition);
            mode.SelectionChanged+=(_,_)=>{
                if(mode.SelectedValue is not DungeonTransition selected)return;
                visual.Transition=selected;
                visual.HideWhenOpen=true;
                if(selected==DungeonTransition.Fade)visual.DurationMilliseconds=DungeonInteractionVisual.RescueFadeMs;
                else if(visual.DurationMilliseconds<16)visual.DurationMilliseconds=500;
                Changed();RenderInspector();
            };
            states.Children.Add(owner.Labeled("On collection",mode));
            if(visual.Transition!=DungeonTransition.Instant)
                Fields(states,("Duration (ms)",nameof(visual.DurationMilliseconds),false));
            if(visual.Transition==DungeonTransition.Fade)
                states.Children.Add(owner.Hint("Collection takes effect immediately. The image fades over 3 seconds by default. The previous 500 ms preset also plays for 3 seconds. Choose Disappear for instant removal."));
            if(visual.Transition==DungeonTransition.Frames)
                states.Children.Add(owner.Button("Set transition frames",()=>EditInteractionFrames(visual,()=>{Changed();RenderInspector();})));
            if(visual.Transition!=DungeonTransition.Fade)
                states.Children.Add(new Expander {Header="Collected artwork",Content=CollectedArt(visual)});
            var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(24)};
            DungeonPlaytest.ObjectState? demo=null;
            void Reset()
            {
                clock.Stop();
                preview.Opacity=1;
                if(demo!=null && canvas.InteractivePreview==demo) { canvas.InteractivePreview=null;canvas.InvalidateVisual(); }
            }
            clock.Tick+=(_,_)=>{
                long now=animationClock.ElapsedMilliseconds;
                if(demo==null || canvas.InteractivePreview!=demo || now>=demo.OpenedAt+450){Reset();return;}
                canvas.AnimationMilliseconds=now;
                if(visual.Transition==DungeonTransition.Fade)preview.Opacity=1-demo.Openness(now);
                canvas.InvalidateVisual();
            };
            states.Unloaded+=(_,_)=>Reset();
            states.Children.Add(owner.Button("Preview collection",()=>{
                if(!owner.CommitEdits())return;
                demo=new DungeonPlaytest.ObjectState(obj);
                canvas.InteractivePreview=demo;
                canvas.AnimationMilliseconds=animationClock.ElapsedMilliseconds;
                demo.SetOpen(true,canvas.AnimationMilliseconds);
                preview.Opacity=1;clock.Start();canvas.InvalidateVisual();
            }));
            panel.Children.Add(states);
        }

        private StackPanel CollectedArt(DungeonInteractionVisual visual)
        {
            var box=Editable(visual);
            Check(box,"Hide when collected",nameof(visual.HideWhenOpen));
            box.Children.Add(owner.Hint(visual.OpenAssetId==null?"No replacement tile":$"Replacement tile · {visual.OpenSpriteIndex}"));
            box.Children.Add(Buttons(owner.Button("Use selected tile",()=>{
                if(Art is not {} atlas)return;
                RememberArtwork(atlas);visual.OpenAssetId=atlas.Id;visual.OpenSpriteIndex=frame;
                visual.HideWhenOpen=false;Changed();RenderInspector();
            }),owner.Button("Clear tile",()=>{visual.OpenAssetId=null;Changed();RenderInspector();})));
            return box;
        }
    }
}

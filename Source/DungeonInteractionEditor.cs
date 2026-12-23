using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls;

namespace IRLMMO.GameEditor;

public partial class MainWindow
{
    private sealed partial class DungeonWorkspace
    {
        private void AddInteractionSettings(StackPanel properties, DungeonObject obj)
        {
            if (obj.InteractionVisual is not { } visual)
            {
                properties.Children.Add(owner.Button("Set up state artwork", () =>
                {
                    obj.InteractionVisual = new DungeonInteractionVisual();
                    Changed();
                    RenderInspector();
                }));
                return;
            }

            var states = Editable(visual);
            states.Children.Add(owner.Hint("Use the main artwork for the closed state. Pick a tile in the palette for the open state or the frame sequence."));
            var openName = Project.Assets.FirstOrDefault(asset => asset.Id == visual.OpenAssetId)?.Name;
            states.Children.Add(owner.Label(openName is null ? "Open artwork is unset" : $"Open artwork · {openName}, frame {visual.OpenSpriteIndex}"));
            states.Children.Add(Buttons(owner.Button("Use selected as open", () =>
            {
                if (Art is not { } atlas)
                    return;
                RememberArtwork(atlas);
                visual.OpenAssetId = atlas.Id;
                visual.OpenSpriteIndex = frame;
                Apply();
            }), owner.Button("Clear open artwork", () =>
            {
                visual.OpenAssetId = null;
                Apply();
            })));
            Check(states, "Hide artwork when open", nameof(visual.HideWhenOpen));
            var transition = Options("Transition", new[]
            {
                new Choice(DungeonTransition.Instant, "Instant swap"),
                new Choice(DungeonTransition.SlideUp, "Slide up"),
                new Choice(DungeonTransition.SlideDown, "Slide down"),
                new Choice(DungeonTransition.SlideLeft, "Slide left"),
                new Choice(DungeonTransition.SlideRight, "Slide right"),
                new Choice(DungeonTransition.Frames, "Frame-by-frame")
            }, visual.Transition);
            transition.SetBinding(ComboBox.SelectedValueProperty, Edit(nameof(visual.Transition)));
            states.Children.Add(owner.Labeled("Transition", transition));
            Fields(states, ("Duration (ms)", nameof(visual.DurationMilliseconds), false),
                ("Walkable after opening (%)", nameof(visual.PassableAtPercent), false));
            if (obj.Kind != DungeonObjectKind.Gate && !obj.IsReward)
                Check(states, "Open state clears collision", nameof(visual.OpenClearsCollision));
            states.Children.Add(owner.Hint("For a moving prop, a timed transition also animates map movement. The destination controls collision."));
            states.Children.Add(owner.Hint(visual.Frames.Length == 0 ? "No transition frames selected" : $"Transition frames · {string.Join(", ", visual.Frames)}"));
            states.Children.Add(owner.Button("Set transition frames", () => EditInteractionFrames(visual, Apply)));
            if(obj.Kind!=DungeonObjectKind.Gate)states.Children.Add(owner.Button("Preview open / close",()=>PreviewInteraction(obj)));
            states.Children.Add(owner.Button("Clear state artwork and transition", () =>
            {
                obj.InteractionVisual = null;
                Apply();
            }));
            properties.Children.Add(new Expander { Header = "State artwork and transition", Content = states, IsExpanded = true });

            void Apply()
            {
                canvas.InteractivePreview = null;
                Changed();
                RenderInspector();
            }
        }

        private void EditInteractionFrames(DungeonInteractionVisual visual, Action apply)
        {
            var atlas = Art ?? Project.Assets.FirstOrDefault(asset => asset.Id == visual.FrameAssetId);
            if (atlas is null)
            {
                status.Text = "Select a tileset to use for the transition frames.";
                return;
            }
            var selectedFrames = selectedStamp is not null && ActivePattern is { } stamp
                ? stamp.SelectMany(row => row).Where(index => index >= 0).ToArray()
                : EffectSheet?.AnimationFor(frame)?.Frames ?? (atlas.Id == visual.FrameAssetId ? visual.Frames : []);
            var entry = new TextBox { Text = string.Join(", ", selectedFrames) };
            var panel = new StackPanel();
            panel.Children.Add(owner.Hint($"{atlas.Name} · Enter two or more zero-based frame numbers in opening order. Closing runs in reverse."));
            panel.Children.Add(owner.Labeled("Frame numbers", entry));
            int[] frames = [];
            if (!Prompt("Transition frames", panel, () =>
            {
                frames = entry.Text.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(value => int.TryParse(value, out var index) ? index : -1).ToArray();
                return frames.Length is >= 2 and <= 256 && frames.All(index => index >= 0 && index < atlas.Count);
            }, "Apply frames"))
                return;
            RememberArtwork(atlas);
            visual.FrameAssetId = atlas.Id;
            visual.Frames = frames;
            visual.Transition = DungeonTransition.Frames;
            apply();
        }

        private void DoorPreview(StackPanel panel,DungeonDefinition map,DungeonObject obj)
        {
            var image=new Image{Height=128,Stretch=Stretch.Uniform};
            var caption=owner.Hint("");
            var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(32)};
            void Draw(){
                var now=animationClock.ElapsedMilliseconds;
                var state=canvas.InteractivePreview?.Prop==obj?canvas.InteractivePreview:new DungeonPlaytest.ObjectState(obj);
                var amount=state.Openness(now);
                var art=new DrawingGroup();
                var (opening,artRow)=map.StoneFit(obj);
                var box=opening<0?new Rect(55,0,128,128):new Rect(79,opening==0?48:0,80,80);
                var v=obj.InteractionVisual;
                var facing=map.Facing(obj);
                using(var dc=art.Open()){
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(33,27,43)),null,new Rect(0,0,238,128));
                    if(opening>=0){
                        // Show the actual painted jambs, including palette and light when open.
                        dc.PushClip(new RectangleGeometry(new Rect(0,0,238,128)));
                        for(int row=0;row<2;row++)
                        for(int col=-1;col<=1;col++)
                        foreach(var layer in Exploration.DoorLayers){
                            int dy=opening==0?-row:row;
                            var tile=map.GetTile(obj.Cell.Offset(new(col,dy+artRow)),layer);
                            if(tile is {AssetId:{} asset})
                                dc.DrawImage(canvas.Artwork?.Invoke(asset,tile.Index),new Rect(box.X+80*col,box.Y+80*dy,80,80));
                        }
                        dc.Pop();
                    }else{
                        var floor=map.GetTile(obj.Cell,DungeonLayer.Floor);
                        if(floor is {AssetId:not null})dc.DrawImage(canvas.Artwork?.Invoke(floor.AssetId,floor.Index),box);
                        if(facing%2==0&&obj.Passage?.Style!="Trapdoor"){
                            dc.DrawImage(DungeonGateArt.Tile(4),new Rect(0,0,55,128));
                            dc.DrawImage(DungeonGateArt.Tile(4),new Rect(183,0,55,128));
                        }
                    }
                    if(amount<1||v?.HideWhenOpen!=true){
                        if(v?.OpenAssetId is {} opened&&amount>0)dc.DrawImage(canvas.Artwork?.Invoke(opened,v.OpenSpriteIndex),box);
                        if(v is {Transition:DungeonTransition.Frames,FrameAssetId:{} sequence,Frames.Length:>0} && (amount<1||v.OpenAssetId==null))
                            dc.DrawImage(canvas.Artwork?.Invoke(sequence,v.Frames[Math.Min((int)(amount*v.Frames.Length),v.Frames.Length-1)]),box);
                        else if(obj.AssetId is {} closed){
                            var rect=box;
                            rect.Offset(v?.Transition switch{DungeonTransition.SlideLeft=>-amount*128,DungeonTransition.SlideRight=>amount*128,_=>0},
                                v?.Transition switch{DungeonTransition.SlideUp=>-amount*128,DungeonTransition.SlideDown=>amount*128,_=>0});
                            dc.PushClip(new RectangleGeometry(box));
                            if(amount<1||v?.OpenAssetId==null)dc.DrawImage(canvas.Artwork?.Invoke(closed,obj.SpriteIndex),rect);
                            dc.Pop();
                        }else DungeonGateArt.Paint(dc,box,DungeonGateArt.Style(obj.Passage?.Style),facing,(int)(v?.Transition??0),amount,opening);
                    }
                }
                art.Freeze();image.Source=new DrawingImage(art);
                caption.Text=(obj.AssetId==null?obj.Passage?.Style??"Wooden":"Custom")+" · "+Math.Round(amount*100)+"% open · "+(state.IsBlockingAt(now)?"Blocked":"Walkable");
                if(!state.IsAnimating(now))clock.Stop();
            }
            clock.Tick+=(_,_)=>Draw();
            image.Unloaded+=(_,_)=>clock.Stop();
            canvas.InteractivePreview=null;
            if(!string.IsNullOrEmpty(obj.AssetId))panel.Children.Add(owner.Hint("Custom artwork is active. Use Clear artwork below to see the selected preset."));
            panel.Children.Add(image);panel.Children.Add(caption);
            panel.Children.Add(owner.Button("Preview open / close",()=>{PreviewInteraction(obj);clock.Start();Draw();}));
            var (fit,offsetRow)=map.StoneFit(obj);
            if(fit>=0)
                panel.Children.Add(owner.Hint(offsetRow==1?"Fitted one tile south to the painted doorway. Collision and interaction stay on the selected tile.":fit==0?"Fitted to North stone doorway":"Fitted to South stone doorway"));
            else if(obj.Passage is {} path && obj.AssetId==null && path.Style!="Trapdoor"){
                var facing=Options("Wall direction",new[]{"Match walls","North","East","South","West"}.Select((label,i)=>new Choice(i-1,label)),path.Facing);
                facing.SelectionChanged+=(_,_)=>{if(facing.SelectedValue is int dir){path.Facing=dir;Changed();Draw();}};
                panel.Children.Add(owner.Labeled("Wall direction",facing));
            }
            Draw();
        }

        private void PreviewInteraction(DungeonObject obj)
        {
            if (canvas.InteractivePreview is not { } state || state.Prop != obj)
                canvas.InteractivePreview = state = new DungeonPlaytest.ObjectState(obj);
            canvas.AnimationMilliseconds = animationClock.ElapsedMilliseconds;
            state.SetOpen(!state.Open, canvas.AnimationMilliseconds);
            status.Text = $"Previewing {obj.Name} · {(state.Open ? "opening" : "closing")}";
            canvas.InvalidateVisual();
        }
    }
}

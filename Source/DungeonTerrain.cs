using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

// PatternVariation names a matching set whose entire stamp is one interior detail.
internal sealed record TerrainSettings(int[]? Fills = null, int? MaskStart = null, string? PatternVariation = null,
    int? Restore = null, int[][]? Border = null, int[]? Inner = null, bool WideBank = false, int Chance = 30,
    int[][]? EdgeVariants = null);

internal sealed class TerrainBrush
{
    // Cardinal bits N E S W, then diagonal bits NE SE SW NW. A diagonal only
    // matters when both adjacent sides connect, leaving 47 distinct shapes.
    internal static readonly DungeonCell[] Directions =
        [new(0,-1), new(1,0), new(0,1), new(-1,0), new(1,-1), new(1,1), new(-1,1), new(-1,-1)];
    internal static int Normalize(int bits)
    {
        int result = bits & 15;
        for (int i = 0; i < 4; i++)
            if ((bits & (1 << i)) != 0 && (bits & (1 << ((i+1)%4))) != 0)
                result |= bits & (16 << i);
        return result;
    }

    internal static readonly int[] Masks = Enumerable.Range(0, 256).Where(m => Normalize(m) == m)
        .OrderByDescending(m => m == 255).ToArray();
    private static readonly int[] RectangleMasks = [38,110,76,55,255,205,19,155,137];
    private readonly Dictionary<int,int> originals = [];
    private readonly Dictionary<int,int[]> edges = [];
    private readonly HashSet<int> members;
    internal readonly DungeonAsset Art;
    internal readonly DungeonTileFamily Family;
    internal readonly int[][]? Border;
    internal readonly int[] Fills;
    internal readonly Dictionary<int,DungeonCell> PatternOffsets = [];
    internal readonly DungeonLayer Layer;
    internal bool Trim => Border?[1][1] == -1;
    internal bool CanRemove => Layer != DungeonLayer.Floor || Family.Terrain?.Restore != null;
    internal int Phases => Family.AnimatedSheet?.AnimationFor(0)?.Frames.Length ?? 1;
    internal int Columns => Phases == 1 ? 8 : 16;
    internal const int Bank = 48;
    internal DungeonAnimation? Animation(DungeonAsset asset,int index)
    {
        var animation = Family.AnimatedSheet?.AnimationFor(index);
        return animation == null || asset.Id == Art.Id ? animation : new(animation.FrameMilliseconds,
            Enumerable.Range(0,animation.Frames.Length).Select(i=>i*Bank+index).ToArray());
    }
    internal string SheetName => $"Terrain-{Art.Id}-{Family.Name}";
    internal DungeonAsset? Extra;
    internal bool Matches(DungeonTile? tile) => tile != null && tile.Layer == Layer && tile.WallFamily == null &&
        ((tile.AssetId == Art.Id && members.Contains(tile.Index)) || (Extra != null && tile.AssetId == Extra.Id));

    internal static TerrainBrush? Create(DungeonAsset art, DungeonTileFamily family)
    {
        var border = family.Terrain?.Border ?? (family.SmartPerimeter && family.RepeatAxis == DungeonRepeatAxis.Both
            ? family.Pattern : null);
        if (family.SmartWall || family.PreferredLayer == DungeonLayer.Props) return null;
        if (border == null && family.Terrain?.Fills is not { Length: > 0 }) return null;
        if (family.Terrain?.Fills is { Length: 0 } || family.Terrain?.Restore is int floor && (floor < 0 || floor >= art.Count))
            return null;
        if (border != null && (border.Length != 3 || border.Any(row => row.Length != 3) ||
            border.SelectMany(row => row).Where((i,k) => k != 4 || i != -1).Any(i => i < 0 || i >= art.Count))) return null;
        var brush = new TerrainBrush(art, family, border);
        return brush.members.Any(i => i < 0 || i >= art.Count) ? null : brush;
    }

    private TerrainBrush(DungeonAsset art, DungeonTileFamily family, int[][]? border)
    {
        Art = art;
        Family = family;
        Layer = family.PreferredLayer ?? DungeonLayer.Floor;
        Border = border;
        Fills = family.Terrain?.Fills ?? (border![1][1] < 0 ? [] : [border[1][1]]);
        if (family.Terrain?.MaskStart is int start)
            for (int i = 0; i < Masks.Length; i++) originals[Masks[i]] = start + i;
        else if (border != null)
            for (int i = 0; i < 9; i++)
                if (border[i/3][i%3] >= 0) originals[RectangleMasks[i]] = border[i/3][i%3];
        if (family.Terrain?.Inner is { Length: 4 } corners)
            for (int i = 0; i < 4; i++) originals[255 ^ (16 << i)] = corners[i];
        if (family.FillPattern?.Pattern is { } stamp)
            for (int y=0; y<stamp.Length; y++)
            for (int x=0; x<stamp[y].Length; x++)
                PatternOffsets[stamp[y][x]] = new(x,y);
        if (family.Terrain?.EdgeVariants is { Length:4 } variants)
        {
            int[] straight = [110,205,155,55]; // north, east, south, west
            for (int i=0;i<4;i++)
                if (variants[i].Length>0 && originals.TryGetValue(straight[i],out int basis))
                    edges[straight[i]] = [basis,.. variants[i]];
        }
        members = [.. originals.Values, .. Fills, .. PatternOffsets.Keys, .. edges.Values.SelectMany(v=>v)];
    }

    internal int Edge(int mask, int frame, DungeonTile? old, int seed, DungeonCell cell)
    {
        if (!edges.TryGetValue(mask,out var choices)) return frame;
        if (old?.AssetId == Art.Id && choices.Contains(old.Index)) return old.Index;
        return choices[unchecked((uint)HashCode.Combine(seed,cell)) % choices.Length];
    }

    internal (DungeonAsset Art, int Frame) Shape(int mask, DungeonImages images)
    {
        if (originals.TryGetValue(mask, out int index)) return (Art,index);
        Extra ??= images.AssembleTransitions(this);
        return (Extra, Array.IndexOf(Masks,mask));
    }

    internal static DungeonArea Footprint(DungeonCell cell, int width)
    {
        int from = (width - 1) / 2, to = width / 2;
        return new(new(cell.X-from,cell.Y-from), new(cell.X+to,cell.Y+to));
    }

    internal static IEnumerable<DungeonCell> Cells(DungeonArea area)
    {
        for (int y = area.Start.Y; y <= area.End.Y; y++)
        for (int x = area.Start.X; x <= area.End.X; x++)
            yield return new(x,y);
    }

    // A four-connected line keeps one-tile trails connected even on fast diagonal drags.
    internal static IEnumerable<DungeonCell> Stroke(DungeonCell start, DungeonCell end, int width)
    {
        int dx = Math.Abs(end.X-start.X), dy = Math.Abs(end.Y-start.Y);
        int sx = Math.Sign(end.X-start.X), sy = Math.Sign(end.Y-start.Y);
        int i = 0, j = 0;
        foreach (var cell in Cells(Footprint(start,width))) yield return cell;
        while (i < dx || j < dy)
        {
            bool stepX = (2*i+1)*dy <= (2*j+1)*dx;
            if (stepX) i++; else j++;
            var area = Footprint(new(start.X+i*sx,start.Y+j*sy),width);
            int x = sx > 0 ? area.End.X : area.Start.X, y = sy > 0 ? area.End.Y : area.Start.Y;
            for (int k = 0; k < width; k++)
                yield return stepX ? new(x,area.Start.Y+k) : new(area.Start.X+k,y);
        }
    }
}

internal sealed partial class DungeonImages
{
    // Older three-by-three packs have no one-wide ends, T pieces or inside bends.
    // Assemble the missing shapes once, using the original pixels at native scale.
    // The companion is a normal content-addressed atlas, including in offline exports.
    internal DungeonAsset AssembleTransitions(TerrainBrush brush)
    {
        var art = brush.Art;
        int w = art.TileWidth, h = art.TileHeight;
        int cols = brush.Columns, phases = brush.Phases, rows = phases*TerrainBrush.Bank/cols;
        var pixels = new byte[cols*w*rows*h*4];
        for (int phase=0; phase<phases; phase++)
        {
            var frames = brush.Border!.SelectMany(row => row).Select(index =>
            {
                var data = new byte[w*h*4];
                if (index >= 0)
                {
                    var source = brush.Animation(art,index)?.Frames[phase] ?? index;
                    var image = Tile(art,source) ?? throw new InvalidDataException($"Missing tile {source} in {art.Name}.");
                    new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(data,w*4,0);
                }
                return data;
            }).ToArray();
            for (int n = 0; n < TerrainBrush.Masks.Length; n++)
            {
                int mask = TerrainBrush.Masks[n];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool top = y < h/2, left = x < w/2;
                    bool openX = (mask & (left ? 8 : 2)) != 0, openY = (mask & (top ? 1 : 4)) != 0;
                    int corner = top ? (left ? 128 : 16) : (left ? 64 : 32);
                    bool narrowX = brush.Family.Terrain?.WideBank == true &&
                        ((mask & 10) == 0 || (mask & (top ? 144 : 96)) == 0);
                    bool narrowY = brush.Family.Terrain?.WideBank == true &&
                        ((mask & 5) == 0 || (mask & (left ? 192 : 48)) == 0);
                    if (openX && openY && (mask & corner) == 0)
                    {
                        // Meet the two edges on the diagonal to form the re-entrant corner.
                        if (Math.Min(x,w-1-x)*h*(narrowX ? 2 : 1) >= Math.Min(y,h-1-y)*w*(narrowY ? 2 : 1)) openX = false;
                        else openY = false;
                    }
                    int col = openX ? 1 : left ? 0 : 2, row = openY ? 1 : top ? 0 : 2;
                    int slot = n + phase*TerrainBrush.Bank;
                    int offset = ((slot/cols*h+y)*cols*w + slot%cols*w+x)*4;
                    int u=x, v=y;
                    if (brush.Family.Terrain?.WideBank == true)
                    {
                        // Some grass edges cover more than half a frame. Fit each
                        // bank into a half tile where a trail narrows to one cell.
                        if (!openX && narrowX)
                            u = left ? 2*x : w-1-2*(w-1-x);
                        if (!openY && narrowY)
                            v = top ? 2*y : h-1-2*(h-1-y);
                    }
                    Buffer.BlockCopy(frames[row*3+col], (v*w+u)*4, pixels, offset, 4);
                }
            }
        }
        var sheet = BitmapSource.Create(cols*w,rows*h,96,96,PixelFormats.Bgra32,null,pixels,cols*w*4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(sheet));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return StoreSheet(sheet,stream.ToArray(),brush.SheetName,".png",w,h);
    }
}

using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.GameEditor;

// A static preview for the local IRLMMO atlas. Android still owns animation and Spine constraints.
public sealed class AvatarPreview
{
    private static AvatarPreview? cached;
    private readonly string directory;
    private readonly Dictionary<string,string> labels=new();
    private readonly HashSet<string> earlierStyles=new();
    internal bool EarlierVersion(string skin)=>earlierStyles.Contains(skin);
    internal string? Label(string skin)=>labels.GetValueOrDefault(skin);
    internal static void Invalidate()=>cached=null;
    private readonly JsonElement[] slots;
    private readonly Dictionary<string, JsonElement> skins;
    private readonly Dictionary<string, Matrix> bones = new(StringComparer.Ordinal);
    private readonly List<Matrix> boneOrder = [];
    private readonly Dictionary<string, AtlasRegion> regions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BitmapSource> pages = new(StringComparer.Ordinal);
    private readonly Dictionary<(AtlasRegion, Color), BitmapSource> sprites = [];

    private AvatarPreview(string directory)
    {
        this.directory = directory;
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "fantasy_character.json")));
        var root = document.RootElement;
        slots = root.GetProperty("slots").EnumerateArray().Select(slot => slot.Clone()).ToArray();
        skins = root.GetProperty("skins").EnumerateArray()
            .ToDictionary(skin => Text(skin, "name"), skin => skin.GetProperty("attachments").Clone());
        foreach(var s in root.GetProperty("skins").EnumerateArray())
            if(s.TryGetProperty("displayName",out var label))labels[Text(s,"name")]=label.GetString()??"";
        foreach(var entry in root.GetProperty("skins").EnumerateArray()){
            var child=Text(entry,"name");
            var parent=Text(entry,"sourceSkin");
            if(parent.Length>0 && child!=parent && Label(child) is {Length:>0} name &&
                Label(parent)==name && parent.Split('/')[0]==child.Split('/')[0])
                earlierStyles.Add(parent);
        }
        foreach (var bone in root.GetProperty("bones").EnumerateArray())
        {
            var world = LocalTransform(bone);
            if (bones.TryGetValue(Text(bone, "parent"), out var parent))
                world.Append(parent);
            bones.Add(Text(bone, "name"), world);
            boneOrder.Add(world);
        }

        ReadAtlas();
    }

    public static AvatarPreview Load(string directory) =>
        cached?.directory == directory ? cached : (cached = new AvatarPreview(directory));

    public DrawingImage Render(Appearance appearance)=>Render(appearance,null,null);
    internal DrawingImage Render(Appearance appearance,string? dyed,EquipmentProfile? profile)
    {
        var selected = new List<string> { "default", "skin/skin_1" };
        foreach (var field in Appearance.StyleFields)
        {
            var value = field.Read(appearance);
            if (value < 0)
                continue;

            var category = field.Category == "hair_short" && appearance.HelmetStyle >= 0
                ? "hair_hat" : field.Category;
            selected.Add($"{category}/{category}_f_{value + 1}");
        }

        return RenderLayers(selected,appearance,dyed,profile);
    }

    internal IEnumerable<string> AvailableLayers => skins.Keys;
    internal DrawingImage Isolate(string skin) => RenderLayers([skin],new Appearance());

    internal DrawingImage Isolate(string skin,EquipmentProfile? profile)=>RenderLayers([skin],new Appearance(),skin,profile);
    private DrawingImage RenderLayers(List<string> selected,Appearance appearance,string? dyed=null,EquipmentProfile? profile=null)
    {
        var result = new DrawingGroup();
        RenderOptions.SetEdgeMode(result, EdgeMode.Aliased);
        using (var context = result.Open())
        {
            foreach (var slot in slots)
            {
                var slotName = Text(slot, "name");
                var attachmentName = Text(slot, "attachment");
                if (attachmentName.Length == 0)
                    continue;

                JsonElement attachment = default;
                bool tintLayer=false;
                foreach (var key in selected)
                {
                    if (skins.TryGetValue(key, out var skin) &&
                        skin.TryGetProperty(slotName, out var attachments) &&
                        attachments.TryGetProperty(attachmentName, out var entry))
                    {
                        attachment = entry;
                        tintLayer=key==dyed;
                    }
                }

                if (attachment.ValueKind == JsonValueKind.Undefined)
                    continue;

                var name = Text(attachment, "path", Text(attachment, "name", attachmentName));
                if (!regions.TryGetValue(name, out var region))
                    continue;

                // Spine linked meshes share the parent's geometry but keep the child texture.
                for(int depth=0;Text(attachment,"type")=="linkedmesh";depth++)
                {
                    if(depth>=skins.Count || !skins.TryGetValue(Text(attachment,"skin","default"),out var parentSkin)
                        || !parentSkin.TryGetProperty(slotName,out var parentSlot)
                        || !parentSlot.TryGetProperty(Text(attachment,"parent"),out var parent))
                        throw new InvalidDataException("Unresolved avatar mesh for "+name);
                    attachment=parent;
                }
                var image = Sprite(region, tintLayer && profile!=null ? profile.Tint(slotName) : Tint(slotName, appearance));
                var bone = bones[Text(slot, "bone")];
                switch (Text(attachment, "type", "region"))
                {
                    case "region":
                        DrawRegion(context, image, region, attachment, bone);
                        break;
                    case "mesh":
                        DrawMesh(context, image, region, attachment, bone);
                        break;
                }
            }
        }

        var preview = new DrawingImage(result);
        preview.Freeze();
        return preview;
    }

    private void ReadAtlas()
    {
        var page = "";
        AtlasRegion? current = null;
        foreach (var raw in File.ReadLines(Path.Combine(directory, "fantasy_character.atlas")))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            var delimiter = line.IndexOf(':');
            if (delimiter < 0)
            {
                if (line.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ||
                    line.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    page = line;
                    current = null;
                }
                else
                {
                    current = new AtlasRegion(page);
                    regions.Add(line, current);
                }
                continue;
            }

            if (current is null)
                continue;

            var key = line[..delimiter];
            var value = line[(delimiter + 1)..].Trim();
            switch (key)
            {
                case "bounds":
                    var bounds = Numbers(value);
                    current.X = bounds[0];
                    current.Y = bounds[1];
                    current.Width = bounds[2];
                    current.Height = bounds[3];
                    break;
                case "offsets":
                    var offsets = Numbers(value);
                    current.OffsetX = offsets[0];
                    current.OffsetY = offsets[1];
                    current.SourceWidth = offsets[2];
                    current.SourceHeight = offsets[3];
                    break;
                case "rotate":
                    current.Rotated = value is "90" or "true";
                    break;
            }
        }
    }

    internal BitmapSource Part(string skin,string key)
    {
        var names=key.Split(" / ",2);
        var part=skins[skin].GetProperty(names[0]).GetProperty(names[1]);
        return Sprite(regions[Text(part,"path",Text(part,"name",names[1]))],Colors.White);
    }

    private BitmapSource Sprite(AtlasRegion region, Color tint)
    {
        if (sprites.TryGetValue((region, tint), out var cachedSprite))
            return cachedSprite;

        if (!pages.TryGetValue(region.Page, out var page))
        {
            var path = Path.Combine(directory, Path.GetFileName(region.Page));
            page = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreImageCache,
                BitmapCacheOption.OnLoad).Frames[0];
            page.Freeze();
            pages.Add(region.Page, page);
        }

        BitmapSource result = new CroppedBitmap(page, new Int32Rect(region.X, region.Y,
            region.Rotated ? region.Height : region.Width, region.Rotated ? region.Width : region.Height));

        if (region.Rotated)
            result = new TransformedBitmap(result, new RotateTransform(90));

        if (tint != Colors.White)
        {
            var converted = new FormatConvertedBitmap(result, PixelFormats.Bgra32, null, 0);
            var stride = converted.PixelWidth * 4;
            var pixels = new byte[stride * converted.PixelHeight];
            converted.CopyPixels(pixels, stride, 0);
            for (var offset = 0; offset < pixels.Length; offset += 4)
            {
                pixels[offset] = (byte)(pixels[offset] * tint.B / 255);
                pixels[offset + 1] = (byte)(pixels[offset + 1] * tint.G / 255);
                pixels[offset + 2] = (byte)(pixels[offset + 2] * tint.R / 255);
            }
            result = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        }

        result.Freeze();
        if (sprites.Count >= 640)
            sprites.Clear();
        sprites.Add((region, tint), result);
        return result;
    }

    private static void DrawRegion(DrawingContext context, BitmapSource image, AtlasRegion region, JsonElement attachment, Matrix bone)
    {
        var scaleX = Number(attachment, "width") / region.OriginalWidth;
        var scaleY = Number(attachment, "height") / region.OriginalHeight;
        if (scaleX == 0 || scaleY == 0)
            return;

        var x = (region.OffsetX - region.OriginalWidth / 2.0) * scaleX;
        var y = (region.OriginalHeight / 2.0 - region.OffsetY - region.Height) * scaleY;
        var transform = LocalTransform(attachment);
        transform.Append(bone);
        transform.Scale(1, -1);
        var destination = new Rect(x, y, region.Width * scaleX, region.Height * scaleY);
        var flip = new Matrix(1, 0, 0, -1, 0, 0);
        flip.Append(transform);
        context.PushTransform(new MatrixTransform(flip));
        context.DrawImage(image, destination);
        context.Pop();
    }

    private void DrawMesh(DrawingContext context, BitmapSource image, AtlasRegion region, JsonElement attachment, Matrix bone)
    {
        var vertices = attachment.GetProperty("vertices").EnumerateArray().Select(value => value.GetDouble()).ToArray();
        var uvs = attachment.GetProperty("uvs").EnumerateArray().Select(value => value.GetDouble()).ToArray();
        var triangles = attachment.GetProperty("triangles").EnumerateArray().Select(value => value.GetInt32()).ToArray();
        var source = new Point[uvs.Length / 2];
        var target = new Point[source.Length];
        var cursor = 0;
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = new(uvs[index * 2] * region.OriginalWidth - region.OffsetX,
                uvs[index * 2 + 1] * region.OriginalHeight - (region.OriginalHeight - region.OffsetY - region.Height));
            Point point;
            if (vertices.Length == uvs.Length)
            {
                point = bone.Transform(new Point(vertices[index * 2], vertices[index * 2 + 1]));
            }
            else
            {
                point = new Point();
                var weights = (int)vertices[cursor++];
                for (var weight = 0; weight < weights; weight++)
                {
                    var weightedBone = boneOrder[(int)vertices[cursor++]];
                    var x = vertices[cursor++];
                    var y = vertices[cursor++];
                    var amount = vertices[cursor++];
                    var offset = weightedBone.Transform(new Point(x, y));
                    point.Offset(offset.X * amount, offset.Y * amount);
                }
            }

            target[index] = new(point.X, -point.Y);
        }

        var imageRect = new Rect(0, 0, region.Width, region.Height);
        for (var index = 0; index < triangles.Length; index += 3)
        {
            var a = triangles[index];
            var b = triangles[index + 1];
            var c = triangles[index + 2];
            var from = TriangleFrame(source[a], source[b], source[c]);
            if (!from.HasInverse)
                continue;

            var to = TriangleFrame(target[a], target[b], target[c]);
            if (!to.HasInverse)
                continue;

            from.Invert();
            from.Append(to);
            var clip = new StreamGeometry();
            using (var geometry = clip.Open())
            {
                geometry.BeginFigure(target[a], true, true);
                geometry.LineTo(target[b], true, false);
                geometry.LineTo(target[c], true, false);
            }

            context.PushClip(clip);
            context.PushTransform(new MatrixTransform(from));
            context.DrawImage(image, imageRect);
            context.Pop();
            context.Pop();
        }
    }

    private static Matrix TriangleFrame(Point origin, Point x, Point y) =>
        new(x.X - origin.X, x.Y - origin.Y, y.X - origin.X, y.Y - origin.Y, origin.X, origin.Y);

    private static Matrix LocalTransform(JsonElement element)
    {
        var matrix = Matrix.Identity;
        matrix.Scale(Number(element, "scaleX", 1), Number(element, "scaleY", 1));
        matrix.Rotate(Number(element, "rotation"));
        matrix.Translate(Number(element, "x"), Number(element, "y"));
        return matrix;
    }

    private static Color Tint(string slot, Appearance appearance)
    {
        var color = slot switch
        {
            "arm_l" or "arm_r" or "body" or "head" or "leg_l" or "leg_r" => appearance.SkinColor,
            "beard" => appearance.BeardColor,
            "brow" => appearance.BrowColor,
            "hair" or "hair_long" or "helmet_hair" => appearance.HairColor,
            _ => "#FFFFFF"
        };

        try { return (Color)ColorConverter.ConvertFromString(color); }
        catch (FormatException) { return Colors.White; }
    }

    private static int[] Numbers(string value) =>
        value.Split(',').Select(number => int.Parse(number, CultureInfo.InvariantCulture)).ToArray();

    private static string Text(JsonElement element, string name, string fallback = "") =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? fallback : fallback;

    private static double Number(JsonElement element, string name, double fallback = 0) =>
        element.TryGetProperty(name, out var value) ? value.GetDouble() : fallback;

    private sealed class AtlasRegion(string page)
    {
        public string Page { get; } = page;
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int OffsetX { get; set; }
        public int OffsetY { get; set; }
        public int SourceWidth { get; set; }
        public int SourceHeight { get; set; }
        public bool Rotated { get; set; }
        public int OriginalWidth => SourceWidth == 0 ? Width : SourceWidth;
        public int OriginalHeight => SourceHeight == 0 ? Height : SourceHeight;
    }
}

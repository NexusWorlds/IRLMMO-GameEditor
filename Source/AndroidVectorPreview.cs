using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace IRLMMO.GameEditor;

internal static class AndroidVectorPreview
{
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";

    internal static ImageSource? Load(string path)
    {
        var vector = XDocument.Load(path).Root;
        if (vector is null || vector.Name.LocalName != "vector" ||
            Number(vector, "viewportWidth") is not > 0 || Number(vector, "viewportHeight") is not > 0)
            return null;

        var drawing = new DrawingGroup();
        var bounds = new Rect(0, 0, Number(vector, "viewportWidth"), Number(vector, "viewportHeight"));
        drawing.ClipGeometry = new RectangleGeometry(bounds);
        using (var canvas = drawing.Open())
        {
            canvas.DrawRectangle(Brushes.Transparent, null, bounds);
            foreach (var item in vector.Elements("path"))
            {
                if ((string?)item.Attribute(Android + "pathData") is not { } data)
                    continue;
                var fillRule = (string?)item.Attribute(Android + "fillType") == "evenOdd" ? "F0 " : "F1 ";
                var geometry = Geometry.Parse(fillRule + data);
                var stroke = ReadBrush(item, "strokeColor");
                var pen = stroke is null ? null : new Pen(stroke, Number(item, "strokeWidth"));
                if (pen is not null)
                {
                    if ((string?)item.Attribute(Android + "strokeLineCap") == "round")
                        pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
                    if ((string?)item.Attribute(Android + "strokeLineJoin") == "round")
                        pen.LineJoin = PenLineJoin.Round;
                }
                canvas.DrawGeometry(ReadBrush(item, "fillColor"), pen, geometry);
            }
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static double Number(XElement element, string name) =>
        double.TryParse((string?)element.Attribute(Android + name), CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static Brush? ReadBrush(XElement element, string name) =>
        (string?)element.Attribute(Android + name) is { } value && ColorConverter.ConvertFromString(value) is Color color
            ? new SolidColorBrush(color) : null;
}

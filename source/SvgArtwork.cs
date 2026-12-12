using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Xml;
using Media = System.Windows.Media;
using Wpf = System.Windows;

namespace NaiwaDesktop
{
    // The desktop uses the same authored SVG paths and gradients as the source files.
    // This reader handles the elements used by those embedded, self-contained artworks.
    internal sealed class SvgArtwork
    {
        private readonly XmlDocument document = new XmlDocument();
        private readonly Dictionary<string, Media.Brush> gradients = new Dictionary<string, Media.Brush>();
        private readonly XmlElement svg;

        internal SvgArtwork(string resourceName)
        {
            using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            using (XmlReader reader = XmlReader.Create(source, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                document.Load(reader);
            svg = document.DocumentElement;
            foreach (XmlElement gradient in document.SelectNodes("//*[local-name()='linearGradient' or local-name()='radialGradient']"))
            {
                string id = gradient.GetAttribute("id");
                Media.GradientBrush brush;
                if (gradient.LocalName == "linearGradient")
                    brush = new Media.LinearGradientBrush {
                        StartPoint = new Wpf.Point(Number(gradient, "x1"), Number(gradient, "y1")),
                        EndPoint = new Wpf.Point(Number(gradient, "x2", 1), Number(gradient, "y2"))
                    };
                else
                {
                    Wpf.Point center = new Wpf.Point(Number(gradient, "cx", .5), Number(gradient, "cy", .5));
                    double radius = Number(gradient, "r", .5);
                    brush = new Media.RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = radius, RadiusY = radius };
                }
                foreach (XmlElement stop in gradient.SelectNodes("*[local-name()='stop']"))
                {
                    Media.Color color = (Media.Color)Media.ColorConverter.ConvertFromString(stop.GetAttribute("stop-color"));
                    color.A = (byte)Math.Round(255 * Number(stop, "stop-opacity", 1));
                    brush.GradientStops.Add(new Media.GradientStop(color, Number(stop, "offset")));
                }
                brush.Freeze();
                gradients.Add(id, brush);
            }
        }

        internal IEnumerable<XmlElement> Keys()
        {
            foreach (XmlElement element in document.SelectNodes("//*[@data-scan]")) yield return element;
        }

        internal Bitmap Render(int width, int height, string face, string hiddenGroup)
        {
            string[] viewBox = svg.GetAttribute("viewBox").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            var drawing = new Media.DrawingVisual();
            using (Media.DrawingContext context = drawing.RenderOpen())
            {
                context.PushTransform(new Media.ScaleTransform(width / Parse(viewBox[2]), height / Parse(viewBox[3])));
                foreach (XmlNode node in svg.ChildNodes)
                {
                    var element = node as XmlElement;
                    if (element != null) Draw(context, element, face, hiddenGroup);
                }
                context.Pop();
            }
            var raster = new Media.Imaging.RenderTargetBitmap(width, height, 96, 96, Media.PixelFormats.Pbgra32);
            raster.Render(drawing);
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { raster.CopyPixels(Wpf.Int32Rect.Empty, data.Scan0, data.Stride * height, data.Stride); }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }

        private void Draw(Media.DrawingContext context, XmlElement element, string face, string hiddenGroup)
        {
            string id = element.GetAttribute("id");
            if (id.Length != 0 && id == hiddenGroup) return;
            if (id.StartsWith("face-", StringComparison.Ordinal) && id != face) return;
            if (element.GetAttribute("display") == "none" && id != face) return;
            double opacity = Number(element, "opacity", 1);
            if (opacity < 1) context.PushOpacity(opacity);

            if (element.LocalName == "g")
            {
                foreach (XmlNode node in element.ChildNodes)
                {
                    var child = node as XmlElement;
                    if (child != null) Draw(context, child, face, hiddenGroup);
                }
            }
            else
            {
                Media.Geometry geometry = null;
                switch (element.LocalName)
                {
                    case "path":
                        geometry = Media.Geometry.Parse(element.GetAttribute("d"));
                        break;
                    case "circle":
                    case "ellipse":
                        double radius = Number(element, "r");
                        geometry = new Media.EllipseGeometry(new Wpf.Point(Number(element, "cx"), Number(element, "cy")),
                            Number(element, "rx", radius), Number(element, "ry", radius));
                        break;
                }
                if (geometry != null) context.DrawGeometry(Brush(element.GetAttribute("fill"), "#000000"), Pen(element), geometry);
            }
            if (opacity < 1) context.Pop();
        }

        private Media.Pen Pen(XmlElement element)
        {
            Media.Brush stroke = Brush(element.GetAttribute("stroke"), "none");
            if (stroke == null) return null;
            var pen = new Media.Pen(stroke, Number(element, "stroke-width", 1));
            if (element.GetAttribute("stroke-linecap") == "round")
                pen.StartLineCap = pen.EndLineCap = Media.PenLineCap.Round;
            if (element.GetAttribute("stroke-linejoin") == "round") pen.LineJoin = Media.PenLineJoin.Round;
            return pen;
        }

        private Media.Brush Brush(string fill, string defaultColor)
        {
            if (fill.Length == 0) fill = defaultColor;
            if (fill == "none") return null;
            if (fill.StartsWith("url(#", StringComparison.Ordinal)) return gradients[fill.Substring(5, fill.Length - 6)];
            return new Media.SolidColorBrush((Media.Color)Media.ColorConverter.ConvertFromString(fill));
        }

        private static double Number(XmlElement element, string attribute, double fallback = 0)
        {
            string value = element.GetAttribute(attribute);
            if (value.Length == 0) return fallback;
            return value.EndsWith("%", StringComparison.Ordinal) ? Parse(value.Substring(0, value.Length - 1)) / 100 : Parse(value);
        }

        private static double Parse(string value) { return double.Parse(value, CultureInfo.InvariantCulture); }
    }
}

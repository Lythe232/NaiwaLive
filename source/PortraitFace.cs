using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal sealed class PortraitFace : IDisposable
    {
        private static readonly Size DefaultIris = new Size(45, 48);
        private static readonly Rectangle MouthBox = new Rectangle(412, 264, 190, 67);
        private readonly Bitmap[] openEyes;
        private readonly Point[] centers;
        private readonly Size[] irisRadii;
        private readonly Size[] pupilRadii;
        private readonly Bitmap[] movingIrises, closedEyes;
        private readonly GraphicsPath[] pupilWindows;
        private readonly Bitmap relaxedMouth;

        internal PortraitFace(Bitmap awake, Bitmap lidTemplate, Point[] centers, Point[] templateCenters = null,
            Size[] irisRadii = null, Size[] pupilRadii = null)
        {
            openEyes = new Bitmap[centers.Length];
            this.centers = centers;
            this.irisRadii = irisRadii;
            this.pupilRadii = pupilRadii;
            movingIrises = new Bitmap[centers.Length];
            if (lidTemplate != null) closedEyes = new Bitmap[centers.Length];
            if (irisRadii != null) pupilWindows = new GraphicsPath[centers.Length];
            for (int i = 0; i < centers.Length; i++)
            {
                Point at = centers[i];
                movingIrises[i] = CreateIrisPatch(awake, at, IrisAt(i), pupilWindows != null);
                if (pupilWindows != null) pupilWindows[i] = PupilWindow(awake, at, IrisAt(i));
                if (lidTemplate == null) continue;
                // Keep rendering independent from the source portraits being resized on a worker.
                openEyes[i] = awake.Clone(LidBounds(at, IrisAt(i)), awake.PixelFormat);
                Point template = templateCenters == null ? at : templateCenters[i];
                Color current = awake.GetPixel(at.X, at.Y - 66);
                Color reference = lidTemplate.GetPixel(template.X, template.Y - 66);
                Size lidSize = templateCenters == null ? IrisAt(i) : DefaultIris;
                closedEyes[i] = Feather(lidTemplate, LidBounds(template, lidSize),
                    templateCenters == null ? 0 : current.R - reference.R,
                    templateCenters == null ? 0 : current.G - reference.G,
                    templateCenters == null ? 0 : current.B - reference.B);
            }
            if (lidTemplate != null && templateCenters == null && irisRadii == null)
                relaxedMouth = Feather(lidTemplate, MouthBox, 0, 0, 0);
        }

        internal void Draw(Graphics g, PointF gaze, float closure)
        {
            if (closedEyes == null) closure = 0;
            bool tracking = TypingRig.Length(gaze) >= .025f;
            if (!tracking && closure <= 0) return;
            using (var pupil = new SolidBrush(Color.FromArgb(4, 7, 4)))
                for (int i = 0; i < centers.Length; i++)
                {
                    if (closure <= 0) DrawPupil(g, gaze, i, pupil);
                    else DrawEyelid(g, gaze, i, pupil, tracking, closure);
                }
            if (closure > 0 && relaxedMouth != null)
                CharacterArtwork.DrawFaded(g, relaxedMouth, OnStage(MouthBox), closure);
        }

        private void DrawEyelid(Graphics g, PointF gaze, int index, Brush pupil, bool tracking, float closure)
        {
            Point center = centers[index];
            Size iris = IrisAt(index);
            float xScale = iris.Width / (float)DefaultIris.Width, yScale = iris.Height / (float)DefaultIris.Height;
            Rectangle box = LidBounds(center, iris);
            RectangleF area = OnStage(box);
            CharacterArtwork.DrawFaded(g, closedEyes[index], area, Math.Min(1, closure / .24f));
            if (closure >= .97f) return;

            if (pupilWindows != null)
            {
                // Close around the original iris instead of cutting a second eye
                // shape out of the portrait over the painted eyelid.
                GraphicsState eyeState = g.Save();
                float pivot = CharacterArtwork.StagePoint(center.X, center.Y).Y;
                g.TranslateTransform(0, pivot + 3.8f * closure);
                g.ScaleTransform(1, 1 - closure);
                g.TranslateTransform(0, -pivot);
                g.SetClip(pupilWindows[index], CombineMode.Intersect);
                g.DrawImage(openEyes[index], area);
                if (tracking) DrawPupil(g, gaze, index, pupil);
                g.Restore(eyeState);
                return;
            }

            float opening = 1 - closure, y = center.Y + 14 * yScale * closure;
            float halfWidth = (51 + 7 * opening) * xScale;
            PointF left = CharacterArtwork.StagePoint(center.X - halfWidth, y);
            PointF right = CharacterArtwork.StagePoint(center.X + halfWidth, y);
            using (var aperture = new GraphicsPath())
            {
                aperture.AddBezier(left, CharacterArtwork.StagePoint(center.X - 34 * xScale, y - 69 * yScale * opening),
                    CharacterArtwork.StagePoint(center.X + 34 * xScale, y - 69 * yScale * opening), right);
                aperture.AddBezier(right, CharacterArtwork.StagePoint(center.X + 34 * xScale, y + 67 * yScale * opening),
                    CharacterArtwork.StagePoint(center.X - 34 * xScale, y + 67 * yScale * opening), left);
                aperture.CloseFigure();
                GraphicsState state = g.Save();
                g.SetClip(aperture, CombineMode.Intersect);
                g.DrawImage(openEyes[index], area);
                if (tracking) DrawPupil(g, gaze, index, pupil);
                g.Restore(state);
            }
        }

        private void DrawPupil(Graphics g, PointF gaze, int index, Brush ink)
        {
            Point center = centers[index];
            Size iris = IrisAt(index);
            float xScale = iris.Width / (float)DefaultIris.Width, yScale = iris.Height / (float)DefaultIris.Height;
            var box = new Rectangle(center.X - iris.Width, center.Y - iris.Height, iris.Width * 2 + 1, iris.Height * 2 + 1);
            GraphicsState saved = null;
            if (pupilWindows != null)
            {
                saved = g.Save();
                g.SetClip(pupilWindows[index], CombineMode.Intersect);
            }
            g.DrawImage(movingIrises[index], OnStage(box));
            PointF pupil = CharacterArtwork.StagePoint(center.X + gaze.X * 17.5f * xScale, center.Y + gaze.Y * 19f * yScale);
            PointF radius = pupilRadii == null ? CharacterArtwork.StagePoint(24.2f * xScale, 25.4f * yScale) :
                CharacterArtwork.StagePoint(pupilRadii[index].Width, pupilRadii[index].Height);
            float rx = radius.X - CharacterArtwork.Stage.X, ry = radius.Y - CharacterArtwork.Stage.Y;
            g.FillEllipse(ink, pupil.X - rx, pupil.Y - ry, rx * 2, ry * 2);
            if (saved != null) g.Restore(saved);
        }

        private Size IrisAt(int index) { return irisRadii == null ? DefaultIris : irisRadii[index]; }

        private static Bitmap CreateIrisPatch(Bitmap image, Point center, Size size, bool shadedLid)
        {
            int rx = size.Width, ry = size.Height;
            var patch = new Bitmap(rx * 2 + 1, ry * 2 + 1, PixelFormat.Format32bppPArgb);
            int sampleY = (int)Math.Round(ry * (34.0 / 48));
            Color centerTint = image.GetPixel(center.X, center.Y + (shadedLid ? sampleY : -sampleY));
            for (int y = -ry; y <= ry; y++)
                for (int x = -rx; x <= rx; x++)
                {
                    double u = x / (double)rx, v = y / (double)ry;
                    double radius = Math.Sqrt(u * u + v * v);
                    if (radius >= .74) continue;
                    double direction = Math.Atan2(v, u);
                    // Extend the real iris across the pupil while preserving its outer edge.
                    double vertical = Math.Sin(direction);
                    if (shadedLid) vertical = Math.Abs(vertical);
                    Color iris = image.GetPixel(center.X + (int)Math.Round(Math.Cos(direction) * rx * .77),
                        center.Y + (int)Math.Round(vertical * ry * .77));
                    float innerBlend = (float)Math.Max(0, 1 - radius * 2);
                    int a = (int)(255 * Math.Min(1, (.74 - radius) / .115));
                    patch.SetPixel(rx + x, ry + y, Color.FromArgb(a,
                        (int)(iris.R + (centerTint.R - iris.R) * innerBlend),
                        (int)(iris.G + (centerTint.G - iris.G) * innerBlend),
                        (int)(iris.B + (centerTint.B - iris.B) * innerBlend)));
                }
            return patch;
        }

        private static GraphicsPath PupilWindow(Bitmap image, Point center, Size iris)
        {
            // The sculpted upper lid covers part of the iris in the resting sprite.
            var left = new List<PointF>();
            var right = new List<PointF>();
            for (int y = center.Y - iris.Height; y <= center.Y + iris.Height; y++)
            {
                int first = int.MaxValue, last = int.MinValue;
                for (int x = center.X - iris.Width; x <= center.X + iris.Width; x++)
                {
                    Color color = image.GetPixel(x, y);
                    bool green = color.G >= color.R - 3 && color.G > 60 && color.G > color.B + 12;
                    bool pupil = color.R < 82 && color.G < 90 && color.B < 76;
                    if (color.A >= 230 && (green || pupil))
                    {
                        first = Math.Min(first, x);
                        last = x;
                    }
                }
                if (last <= first) continue;
                left.Add(CharacterArtwork.StagePoint(first, y));
                right.Add(CharacterArtwork.StagePoint(last, y));
            }
            var window = new GraphicsPath();
            if (left.Count < 2)
            {
                window.AddEllipse(OnStage(new Rectangle(center.X - iris.Width, center.Y - iris.Height,
                    iris.Width * 2, iris.Height * 2)));
            }
            else
            {
                right.Reverse();
                left.AddRange(right);
                window.AddPolygon(left.ToArray());
            }
            return window;
        }

        private static Bitmap Feather(Bitmap source, Rectangle box, int red, int green, int blue)
        {
            var patch = new Bitmap(box.Width, box.Height, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < box.Height; y++)
                for (int x = 0; x < box.Width; x++)
                {
                    float u = (x + .5f) * 2 / box.Width - 1, v = (y + .5f) * 2 / box.Height - 1;
                    double fade = Math.Max(0, Math.Min(1, (1 - Math.Sqrt(u * u + v * v)) / .24));
                    if (fade <= 0) continue;
                    Color sample = source.GetPixel(box.X + x, box.Y + y);
                    patch.SetPixel(x, y, Color.FromArgb((int)(sample.A * fade),
                        Channel(sample.R + red), Channel(sample.G + green), Channel(sample.B + blue)));
                }
            return patch;
        }

        private static int Channel(int value) { return Math.Min(255, Math.Max(0, value)); }
        private static Rectangle LidBounds(Point center, Size iris)
        {
            int halfWidth = (int)Math.Ceiling(76 * iris.Width / (double)DefaultIris.Width);
            int halfHeight = (int)Math.Ceiling(76 * iris.Height / (double)DefaultIris.Height);
            return new Rectangle(center.X - halfWidth, center.Y - halfHeight + 4, halfWidth * 2, halfHeight * 2);
        }

        private static RectangleF OnStage(Rectangle box)
        {
            PointF a = CharacterArtwork.StagePoint(box.Left, box.Top), b = CharacterArtwork.StagePoint(box.Right, box.Bottom);
            return RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y);
        }

        public void Dispose()
        {
            foreach (Bitmap eye in openEyes) if (eye != null) eye.Dispose();
            foreach (Bitmap iris in movingIrises) iris.Dispose();
            if (closedEyes != null)
                foreach (Bitmap eye in closedEyes) eye.Dispose();
            if (pupilWindows != null)
                foreach (GraphicsPath window in pupilWindows) window.Dispose();
            if (relaxedMouth != null) relaxedMouth.Dispose();
        }
    }
}

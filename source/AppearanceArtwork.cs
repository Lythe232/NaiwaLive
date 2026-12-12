using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace NaiwaDesktop
{
    internal enum Appearance { Original, Angel, Devil, Pink, Sigma }

    // An effect uses the outgoing and incoming forms independently and can reveal both in the same frame.
    internal sealed class AppearanceTransition
    {
        internal delegate void Paint(Graphics g, Appearance from, Appearance to, float progress, bool hands, Action<Appearance> actor);
        internal readonly double Duration;
        internal readonly Paint Draw;

        internal AppearanceTransition(double duration, Paint draw)
        {
            if (duration <= 0) throw new ArgumentOutOfRangeException("duration");
            Duration = duration;
            Draw = draw;
        }

        internal static readonly AppearanceTransition Dip = new AppearanceTransition(.30, DrawDip);

        internal static Appearance VisibleForm(Appearance from, Appearance to, float progress)
        {
            return progress < .5f ? from : to;
        }

        private static void DrawDip(Graphics g, Appearance from, Appearance to, float progress, bool hands, Action<Appearance> actor)
        {
            GraphicsState saved = g.Save();
            float dip = (float)Math.Sin(progress * Math.PI);
            g.TranslateTransform(0, 12 * dip);
            actor(VisibleForm(from, to, progress));
            g.Restore(saved);
        }
    }

    internal sealed class AppearanceArtwork : IDisposable
    {
        private readonly Bitmap wings, halo;
        private Size size;
        private Bitmap skin, scaledWings;

        internal AppearanceArtwork()
        {
            var forms = new SvgArtwork("Naiwa.CharacterForms.svg");
            using (Stream bytes = Assembly.GetExecutingAssembly().GetManifestResourceStream("Naiwa.WhiteWings.png"))
            using (var source = new Bitmap(bytes))
                wings = new Bitmap(source);
            halo = forms.Render(380, 196, "face-halo", null);
        }

        internal void Resize(Size dimensions)
        {
            size = dimensions;
            if (scaledWings != null) { scaledWings.Dispose(); scaledWings = null; }
            if (skin != null) { skin.Dispose(); skin = null; }
        }

        internal void DrawBehind(Graphics g, Appearance appearance, AccessoryPose pose)
        {
            if (appearance != Appearance.Angel) return;
            var shoulders = new PointF(pose.Collar.X, pose.Collar.Y + 34);
            const float width = 352;
            if (scaledWings == null)
            {
                int pixels = Math.Min(wings.Width, (int)Math.Ceiling(width * size.Width * 1.3 / TypingDesk.ArtWidth));
                scaledWings = new Bitmap(pixels, pixels * wings.Height / wings.Width, PixelFormat.Format32bppPArgb);
                using (Graphics paint = Graphics.FromImage(scaledWings))
                {
                    paint.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    paint.DrawImage(wings, new Rectangle(Point.Empty, scaledWings.Size));
                }
            }
            WardrobeArtwork.DrawAt(g, scaledWings, shoulders, .65f * pose.CollarAngle,
                .88f + pose.CollarWidth / 1000, 1, new RectangleF(-width / 2, -65, width, width * wings.Height / wings.Width));
        }

        internal void DrawHalo(Graphics g, Appearance appearance, AccessoryPose pose, Headwear hat, float hatCoverage)
        {
            if (appearance != Appearance.Angel) return;
            float scale = pose.HatWidth / 128;
            // Soft hats leave room above the crown for the ring, including
            // the upward bounce when the hat sits higher over glasses.
            float clearance = hat == Headwear.Captain || hat == Headwear.Bear ? 101 :
                hat == Headwear.Santa || hat == Headwear.Sleep ? 104 : 110;
            var at = new PointF(pose.Hat.X - (3 + 10 * hatCoverage) * scale,
                pose.Hat.Y - (40 + (clearance - 40) * hatCoverage) * scale);
            WardrobeArtwork.DrawAt(g, halo, at, pose.HatAngle * .67f - 6,
                scale, scale, new RectangleF(-63, -23, 126, 46));
        }

        internal void DrawSkin(Graphics g, Appearance appearance, Action<Graphics> draw, float opacity)
        {
            bool tint = appearance != Appearance.Original && appearance != Appearance.Sigma;
            if (!tint && opacity >= 1) { draw(g); return; }
            if (skin == null) skin = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics paint = Graphics.FromImage(skin))
            using (Matrix transform = g.Transform)
            {
                paint.Clear(Color.Transparent);
                paint.Transform = transform;
                paint.SmoothingMode = g.SmoothingMode;
                paint.PixelOffsetMode = g.PixelOffsetMode;
                paint.InterpolationMode = g.InterpolationMode;
                draw(paint);
            }
            if (tint) TintSkin(skin, appearance);
            GraphicsState saved = g.Save();
            g.ResetTransform();
            if (opacity >= 1) g.DrawImageUnscaled(skin, 0, 0);
            else CharacterArtwork.DrawFaded(g, skin, new Rectangle(Point.Empty, size), opacity);
            g.Restore(saved);
        }

        internal static unsafe void TintSkin(Bitmap frame, Appearance appearance)
        {
            var area = new Rectangle(Point.Empty, frame.Size);
            BitmapData data = frame.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < area.Height; y++)
                {
                    byte* pixel = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < area.Width; x++, pixel += 4)
                    {
                        int blue = pixel[0], green = pixel[1], red = pixel[2], alpha = pixel[3];
                        if (alpha == 0 || red <= green || green <= blue) continue;
                        int gold = Math.Min(255, Math.Max(0, (255 * (red - blue) / alpha - 73) * 10));
                        if (appearance == Appearance.Angel)
                        {
                            int warm = Math.Min(255, Math.Max(0, (255 * (green - blue) / alpha - 7) * 19));
                            if (warm == 0) continue;
                            int pearl = Math.Min(alpha, (red * 48 + green * 23 + alpha * 34) / 100);
                            int paw = Math.Min(Math.Max(0, (200 - 255 * red / alpha) * 8),
                                Math.Min(255, Math.Max(0, (70 - 255 * (green - blue) / alpha) * 11)));
                            int whitePaw = Math.Min(alpha, (red * 78 + green * 30 + alpha * 22) / 100);
                            pearl += (whitePaw - pearl) * paw / 255;
                            int ivory = (255 - gold) * Math.Min(255, Math.Max(0, (255 * red / alpha - 170) * 7)) / 255;
                            int highlightRed = Math.Min(alpha, pearl + (alpha * 3 * ivory) / 25500);
                            int highlightBlue = pearl - (alpha * 4 * ivory) / 25500;
                            pixel[0] = (byte)(blue + (highlightBlue - blue) * warm / 255);
                            pixel[1] = (byte)(green + (pearl - green) * warm / 255);
                            pixel[2] = (byte)(red + (highlightRed - red) * warm / 255);
                            continue;
                        }
                        if (appearance == Appearance.Pink)
                        {
                            // The cream belly on the shared plate has a yellow cast as well.
                            int cream = Math.Min(255 - gold, Math.Max(0, (255 * blue / alpha - 118) * 7));
                            cream = Math.Min(cream, Math.Max(0, (255 * red / alpha - 173) * 8));
                            int neutralBlue = Math.Min(alpha, blue + alpha * 9 / 100);
                            int neutralRed = Math.Min(alpha, red + alpha * 3 / 100);
                            int rose = Math.Min(alpha, (red * 70 + green * 36 - alpha * 2) / 100);
                            int blush = Math.Max(0, (green * 92 - alpha * 4) / 100);
                            int cool = Math.Max(0, (green * 88 - alpha * 3) / 100);
                            pixel[0] = (byte)(blue + ((cool - blue) * gold + (neutralBlue - blue) * cream) / 255);
                            pixel[1] = (byte)(green + (blush - green) * gold / 255);
                            pixel[2] = (byte)(red + ((rose - red) * gold + (neutralRed - red) * cream) / 255);
                            continue;
                        }
                        if (gold == 0) continue;
                        int scarlet = Math.Max(0, Math.Min(alpha, (green * 104 + red * 21 - alpha * 10) / 100));
                        pixel[0] = (byte)(blue + ((blue * 14 + red * 13) / 100 - blue) * gold / 255);
                        pixel[1] = (byte)(green + ((green * 22 + red * 2) / 100 - green) * gold / 255);
                        pixel[2] = (byte)(red + (scarlet - red) * gold / 255);
                    }
                }
            }
            finally { frame.UnlockBits(data); }
        }

        public void Dispose()
        {
            wings.Dispose();
            if (scaledWings != null) scaledWings.Dispose();
            halo.Dispose();
            if (skin != null) skin.Dispose();
        }
    }
}

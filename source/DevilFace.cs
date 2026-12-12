using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal sealed partial class FaceRig
    {
        // Curves in the original 1018 x 1545 portrait. Each column keeps its own
        // lip and eyelid thickness, including the devil's uneven grin and squint.
        private static readonly float[] UpperLip = { 286, 300, 318, 326, 331, 334, 334, 333, 331, 327, 321, 313, 302, 289, 267 };
        private static readonly float[] LowerLip = { 289, 307, 330, 341, 349, 352, 353, 351, 347, 342, 334, 325, 313, 296, 273 };
        private static readonly float[] LeftLid = { 204, 193, 191, 193, 197, 202, 211, 224, 229 };
        private static readonly float[] RightLid = { 235, 229, 224, 221, 218, 215, 213, 211, 210, 210, 210 };

        private static float Curve(float[] values, float column)
        {
            float t = Math.Max(0, Math.Min(values.Length - 1.001f, column));
            int i = (int)t;
            return values[i] + (values[i + 1] - values[i]) * (t - i);
        }

        internal unsafe void DrawDevil(Graphics g, Bitmap body, float blink, float think, float hold,
            float surprise, float tired, float laugh, double time, bool left, bool right, CharacterArtwork character, Action<Graphics> drawCollar)
        {
            if (blink + think + hold + surprise + tired + laugh <= 0)
            {
                g.DrawImage(body, CharacterArtwork.Stage);
                if (drawCollar != null) drawCollar(g);
                return;
            }
            EnsureSize(ref scratch, body.Size);
            var area = new Rectangle(Point.Empty, body.Size);
            ArmPose a = DevilArm(true, 0, surprise, laugh), b = DevilArm(false, think, surprise, laugh);
            BitmapData src = body.LockBits(area, ImageLockMode.ReadOnly, body.PixelFormat);
            try
            {
                BitmapData dst = scratch.LockBits(area, ImageLockMode.WriteOnly, scratch.PixelFormat);
                try
                {
                    long bytes = body.Width * 4L;
                    for (int y = 0; y < body.Height; y++)
                        Buffer.MemoryCopy((byte*)src.Scan0 + y * src.Stride, (byte*)dst.Scan0 + y * dst.Stride, bytes, bytes);
                    DevilFeatures(src, dst, blink, think, hold, surprise, tired, laugh, time);
                }
                finally { scratch.UnlockBits(dst); }
            }
            finally { body.UnlockBits(src); }
            if (left || right)
            {
                // Paint into the portrait before shading the raised forearms,
                // so the wrist, its shadow and the paw all cover the fabric.
                if (drawCollar != null)
                {
                    using (Graphics layer = Graphics.FromImage(scratch))
                    {
                        RectangleF stage = CharacterArtwork.Stage;
                        layer.ScaleTransform(scratch.Width / stage.Width, scratch.Height / stage.Height);
                        layer.TranslateTransform(-stage.X, -stage.Y);
                        layer.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        layer.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        drawCollar(layer);
                    }
                }
                BitmapData dst = scratch.LockBits(area, ImageLockMode.ReadWrite, scratch.PixelFormat);
                try
                {
                    if (left) ShadeArm(dst, a);
                    if (right) ShadeArm(dst, b);
                }
                finally { scratch.UnlockBits(dst); }
            }
            g.DrawImage(scratch, CharacterArtwork.Stage);
            if (!left && !right && drawCollar != null) drawCollar(g);
            if (left) DrawHand(g, character, a, true);
            if (right) DrawHand(g, character, b, false);
        }

        private static unsafe void DevilFeatures(BitmapData src, BitmapData dst, float blink, float think,
            float hold, float surprise, float tired, float laugh, double time)
        {
            float sx = src.Width / 1018f, sy = src.Height / 1545f;
            float relax = Math.Min(1, hold + tired + .50f * think + surprise);
            float squeeze = .21f * hold + .23f * tired + .14f * think + .24f * surprise + .09f * laugh;
            float opening = laugh * (88 + 6 * (float)Math.Cos(time * Math.PI * 8));
            float lids = Math.Max(blink, Math.Max(laugh, .52f * hold));
            FaceMotion inside = new FaceMotion(0, 0, 0, 0, 0, 0, 0, .92f);
            for (int x = (int)(255 * sx); x < 766 * sx; x++)
            {
                float px = (x + .5f) / sx - .5f;
                float dx = px - 490, side = Math.Abs(dx);
                // Fall off inside the cheek contour, especially on the narrower left side.
                float lipX = px + dx * squeeze * (1 - Ease((side - 72) / (dx < 0 ? 77 : 95)));
                float u = (lipX - 490) / 140;
                float span = Math.Abs(u);
                float top = Curve(UpperLip, (lipX - 350) / 20);
                float bottom = Curve(LowerLip, (lipX - 350) / 20);
                float influence = 1 - Ease((span - 1.04f) / .34f);
                // Include the shadow under the outer lip when pressing the lips shut.
                float pressed = relax * influence;
                top -= 11 * pressed;
                bottom += 10 * pressed;
                float target = 324 - 23 * u * u - 8 * u + hold * (49 * u * u - 12)
                    + think * (4 - 15 * u) + tired * 3;
                float newTop = top + influence * ((target - top) * relax - laugh * (34 - 22 * u * u));
                float round = (float)Math.Sqrt(Math.Max(0, 1 - u * u * 5.8f));
                newTop -= 19 * surprise * round;
                float teeth = (bottom - top) * (1 - .98f * pressed) + .48f * pressed;
                float cavity = opening * Ease((1 - span) / .68f) + 60 * surprise * round;
                float newBottom = newTop + teeth + cavity;
                bool left = px < 500;
                float eyeX = px - (left ? 386 : 600);
                float edge = Math.Abs(eyeX);
                float eyeMask = 1 - Ease((edge - (left ? 44 : 50)) / 15);
                float upper = left ? Curve(LeftLid, (px - 350) / 10) : Curve(RightLid, (px - 550) / 10);
                float lower = left ? Math.Max(upper + 2, 227 + eyeX * .045f) : Math.Max(upper + 2, 226 - eyeX * .207f);
                float close = Math.Max(lids, left ? .23f * think : 0);
                upper -= 5 * close;
                lower += 7 * close;
                float seam = 239 - .005f * eyeX * eyeX - laugh * (38 - .010f * eyeX * eyeX);
                float raised = (left ? 19 : 32) * surprise + (left ? 0 : 16) * think;
                float lidTop = upper + eyeMask * (close * (seam - upper) - raised * (1 - Ease(edge / 62)));
                float lidBottom = lower + eyeMask * (close * (seam + 1 - lower) + 7 * surprise);
                for (int y = (int)(133 * sy); y < 494 * sy; y++)
                {
                    float py = (y + .5f) / sy - .5f;
                    float sampleX = px, sampleY = py;
                    float line = 0, mouth = 0, seal = 0;
                    if (eyeMask > 0 && py < 275)
                    {
                        sampleY = RemapBand(py, 133, lidTop, lidBottom, 275, upper, lower);
                        line = close * (1 - Ease((edge - 34) / 16)) * (1 - Ease(Math.Abs(py - seam) / 5.7f));
                    }
                    if (py > 247 && influence > 0)
                    {
                        float blend = Ease((py - 247) / 24) * (1 - Ease((py - 370) / 124));
                        sampleX += (lipX - px) * blend;
                        float mapped = RemapBand(py, 247, newTop, newBottom, 494, top, bottom);
                        // When a lip becomes thinner than a screen pixel, filter the two
                        // skin edges together so a random row of teeth cannot flicker through.
                        seal = Ease((pressed - .58f) / .36f) * (1 - Ease(Math.Abs(py - newTop) / 9));
                        if (py > newTop && py < newBottom)
                        {
                            mapped = top + (bottom - top) * Math.Min(1, (py - newTop) / teeth);
                            mouth = Ease((py - newTop - teeth + 1) * sy) * Ease((newBottom - py) * sy);
                        }
                        sampleY += (mapped - py) * Ease((py - 247) / 28);
                        line = Math.Max(line, relax * (1 - Ease((span - .69f + .42f * surprise) / .24f)) * (1 - Ease(Math.Abs(py - newTop) / 5.8f)));
                    }
                    float cheek = Ease((Math.Abs(px - 508) - 121) / 74) * (1 - Ease(Math.Abs(py - 324) / 124));
                    sampleX -= (px < 508 ? -1 : 1) * hold * 29 * cheek;
                    uint color = Sample(src, (sampleX + .5f) * sx - .5f, (sampleY + .5f) * sy - .5f);
                    if (seal > 0)
                    {
                        float col = (sampleX + .5f) * sx - .5f;
                        uint above = Sample(src, col, (top - 2) * sy);
                        uint below = Sample(src, col, (bottom + 2) * sy);
                        uint skin = Mix(above, below, (int)(256 * Ease((py - newTop + 5) / 10)));
                        color = Mix(color, skin, (int)(256 * seal));
                    }
                    if (line > 0) color = Mix(color, 0xff300308, (int)(244 * line));
                    if (mouth > 0 && cavity > 0)
                        color = Mix(color, MouthColor(u * (1.54f + surprise * 1.5f), (py - newTop - teeth) / cavity, inside), (int)(256 * mouth));
                    ((uint*)((byte*)dst.Scan0 + y * dst.Stride))[x] = color;
                }
            }
        }

        // Map the skin above and below the moving edges back to its fixed anchors.
        private static float RemapBand(float y, float start, float a, float b, float end, float sourceA, float sourceB)
        {
            if (y < a) return start + (y - start) * (sourceA - start) / (a - start);
            if (y > b) return end - (end - y) * (end - sourceB) / (end - b);
            return sourceA + (y - a) * (sourceB - sourceA) / (b - a);
        }
    }
}

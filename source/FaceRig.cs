using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal struct FaceMotion
    {
        internal readonly float MouthWidth, Opening, Corners, CheekLift, CheekWidth, EyeOpening, Teeth, Tongue;

        internal FaceMotion(float mouthWidth, float opening, float corners, float cheekLift, float cheekWidth,
            float eyeOpening = 0, float teeth = 0, float tongue = 0)
        {
            MouthWidth = mouthWidth;
            Opening = opening;
            Corners = corners;
            CheekLift = cheekLift;
            CheekWidth = cheekWidth;
            EyeOpening = eyeOpening;
            Teeth = teeth;
            Tongue = tongue;
        }

        internal FaceMotion At(float weight)
        {
            return new FaceMotion(MouthWidth * weight, Opening * weight, Corners * weight,
                CheekLift * weight, CheekWidth * weight, EyeOpening * weight, Teeth * weight, Tongue * weight);
        }

        internal FaceMotion Plus(FaceMotion other)
        {
            return new FaceMotion(MouthWidth + other.MouthWidth, Opening + other.Opening, Corners + other.Corners,
                CheekLift + other.CheekLift, CheekWidth + other.CheekWidth, EyeOpening + other.EyeOpening,
                Teeth + other.Teeth, Tongue + other.Tongue);
        }
    }

    // Moves pixels in the character's own portrait. The lips open around a
    // shaded cavity, so the surrounding cheeks keep their original material.
    internal sealed partial class FaceRig : IDisposable
    {
        internal static readonly FaceMotion Thinking = new FaceMotion(-4, 0, 1, 2, 3);
        internal static readonly FaceMotion Holding = new FaceMotion(-6, 0, -8, -4, 19);
        internal static readonly FaceMotion Surprise = new FaceMotion(-7, 0, 3, 4, 0, .38f);
        internal static readonly FaceMotion Drowsy = new FaceMotion(-8, 0, -5, -9, -2);
        internal static readonly FaceMotion Laughing = new FaceMotion(25, 85, 18, 15, 9, 0, 1, .85f);
        private const float RestHalfWidth = 40;
        private Bitmap scratch, tracked;

        internal Bitmap Draw(Graphics g, Bitmap neutral, CharacterArtwork artwork, PointF gaze, FaceMotion motion,
            float closure, float cheekContact, bool deform, PointF leftShoulder, PointF rightShoulder)
        {
            if (!deform && closure <= 0 && leftShoulder.IsEmpty && rightShoulder.IsEmpty)
            {
                g.DrawImage(neutral, CharacterArtwork.Stage);
                artwork.DrawExpression(g, gaze, 0, Appearance.Sigma);
                return neutral;
            }
            EnsureSize(ref scratch, neutral.Size);
            if (TypingRig.Length(gaze) >= .025f && closure < .98f)
            {
                EnsureSize(ref tracked, neutral.Size);
                using (Graphics input = Graphics.FromImage(tracked))
                {
                    input.CompositingMode = CompositingMode.SourceCopy;
                    input.DrawImageUnscaled(neutral, 0, 0);
                    input.CompositingMode = CompositingMode.SourceOver;
                    input.SmoothingMode = SmoothingMode.AntiAlias;
                    RectangleF stage = CharacterArtwork.Stage;
                    input.ScaleTransform(tracked.Width / stage.Width, tracked.Height / stage.Height);
                    input.TranslateTransform(-stage.X, -stage.Y);
                    artwork.DrawExpression(input, gaze, 0, Appearance.Sigma);
                }
                neutral = tracked;
            }
            Deform(neutral, scratch, motion, closure, cheekContact, leftShoulder, rightShoulder);
            g.DrawImage(scratch, CharacterArtwork.Stage);
            return scratch;
        }

        private static void EnsureSize(ref Bitmap buffer, Size size)
        {
            if (buffer != null && buffer.Size == size) return;
            if (buffer != null) buffer.Dispose();
            buffer = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        }

        // Move the original deltoid, including its outer contour. Fade the
        // displacement into the clavicle and upper chest, leaving the face,
        // sternum and abdomen fixed. Coordinates are local to the portrait.
        private static unsafe void MoveShoulder(BitmapData source, BitmapData target, PointF offset, bool left)
        {
            if (offset.IsEmpty) return;
            RectangleF bounds = CharacterArtwork.Stage;
            float sx = source.Width / bounds.Width, sy = source.Height / bounds.Height;
            int width = (int)(130 * sx);
            int start = left ? 0 : source.Width - width;
            int top = (int)((112 - bounds.Top) * sy), bottom = (int)((266 - bounds.Top) * sy);
            for (int y = top; y < bottom; y++)
            {
                uint* row = (uint*)((byte*)target.Scan0 + y * target.Stride);
                float localY = bounds.Top + y / sy;
                float weight = Ease((localY - 112) / 45) * Ease((266 - localY) / 60);
                for (int x = start; x < start + width; ++x)
                {
                    float inward = (left ? x : source.Width - 1 - x) / sx;
                    float amount = weight * Ease((130 - inward) / 60);
                    row[x] = Sample(source, x - offset.X * sx * amount, y - offset.Y * sy * amount);
                }
            }
        }

        private static unsafe void Deform(Bitmap source, Bitmap target, FaceMotion motion, float closure, float cheekContact,
            PointF leftShoulder, PointF rightShoulder)
        {
            Point mouth = CharacterArtwork.SigmaMouth;
            Point[] eyes = CharacterArtwork.SigmaEyes;
            var area = new Rectangle(Point.Empty, source.Size);
            const PixelFormat format = PixelFormat.Format32bppPArgb;
            BitmapData input = source.LockBits(area, ImageLockMode.ReadOnly, format);
            try
            {
                BitmapData output = target.LockBits(area, ImageLockMode.WriteOnly, format);
                try
                {
                    float sx = area.Width / (float)CharacterArtwork.AtlasSize.Width;
                    float sy = area.Height / (float)CharacterArtwork.AtlasSize.Height;
                    long line = area.Width * 4L;
                    for (int y = 0; y < area.Height; y++)
                        Buffer.MemoryCopy((byte*)input.Scan0 + y * input.Stride,
                            (byte*)output.Scan0 + y * output.Stride, line, line);

                    MoveShoulder(input, output, leftShoulder, true);
                    MoveShoulder(input, output, rightShoulder, false);
                    int startX = Math.Max(0, (int)((mouth.X - 182) * sx));
                    int endX = Math.Min(area.Width, (int)Math.Ceiling((mouth.X + 182) * sx));
                    int startY = Math.Max(0, (int)((eyes[0].Y - 60) * sy));
                    int endY = Math.Min(area.Height, (int)Math.Ceiling((mouth.Y + 135) * sy));
                    float halfWidth = RestHalfWidth + motion.MouthWidth;
                    for (int y = startY; y < endY; y++)
                    {
                        uint* row = (uint*)((byte*)output.Scan0 + y * output.Stride);
                        float py = y / sy;
                        for (int x = startX; x < endX; x++)
                        {
                            float px = x / sx, dx = px - mouth.X;
                            float side = (1 - Ease(Math.Abs(dx) / 174)) * Ease(Math.Abs(dx) / 60);
                            float cheek = side * (1 - Ease(Math.Abs(py - (mouth.Y - 14)) / 99));
                            float lipWeight = (1 - Ease(Math.Abs(dx) / (halfWidth + 42))) *
                                (1 - Ease(Math.Abs(py - mouth.Y) / 105));
                            float lipX = dx / halfWidth;
                            float shape = (float)Math.Sqrt(Math.Max(0, 1 - lipX * lipX));
                            float corner = Math.Abs(dx) / (RestHalfWidth + 14);
                            float lipCenter = mouth.Y - motion.Corners * Ease(corner) * (1 - Ease(corner - 1));
                            float top = lipCenter - motion.Opening * .30f * shape;
                            float bottom = lipCenter + motion.Opening * .70f * shape;
                            float lipEdge = Math.Min(py - top, bottom - py);
                            float lipShift = py < lipCenter ? mouth.Y - top : mouth.Y - bottom;
                            float sampleX = px - dx * ((motion.MouthWidth / halfWidth) * lipWeight +
                                motion.CheekWidth / 105 * cheek);
                            float sampleY = py + lipShift * lipWeight + motion.CheekLift * cheek;
                            float pressure = 0;
                            if (cheekContact > 0)
                            {
                                pressure = (1 - Ease(Math.Abs(px - 612) / 74)) *
                                    (1 - Ease(Math.Abs(py - 354) / 66)) * cheekContact;
                                sampleX += 12 * pressure;
                                sampleY += 6 * pressure;
                            }

                            Point eye = px < mouth.X ? eyes[0] : eyes[1];
                            float eyeArea = (1 - Ease(Math.Abs(px - eye.X) / 53)) *
                                (1 - Ease(Math.Abs(py - eye.Y) / 52));
                            sampleY -= (py - eye.Y) * motion.EyeOpening * eyeArea;
                            if (closure > 0)
                                sampleY = CloseEye(sampleY, px - eye.X, eye.Y, closure);
                            uint skin = Sample(input, sampleX * sx, sampleY * sy);
                            if (pressure > 0)
                                skin = Mix(skin, (skin & 0xff000000u) | 0x00632a09u, (int)(78 * pressure));
                            if (lipEdge > 0)
                            {
                                // The mouth uses the same outline that moves the upper and lower lip.
                                uint inside = MouthColor(lipX, (py - top) / (bottom - top), motion);
                                skin = Mix(skin, inside, (int)(256 * Ease(lipEdge * sy)));
                            }
                            row[x] = skin;
                        }
                    }
                }
                finally { target.UnlockBits(output); }
            }
            finally { source.UnlockBits(input); }
        }

        private static float CloseEye(float y, float x, float center, float closure)
        {
            float width = Math.Abs(x);
            float amount = closure * (1 - Ease((width - 31) / 22));
            float brow = center - 59, cheek = center + 55;
            if (amount <= 0 || y <= brow || y >= cheek) return y;

            float edge = Math.Min(1, width / 39);
            float upper = center - 18 + 8 * edge * edge;
            float lower = center + 31 - 24 * edge * edge;
            float opening = lower - upper;
            float top = upper + .86f * opening * amount;
            float bottom = lower - .125f * opening * amount;
            // Roll the original lid down and compress the original iris inside it.
            // The brow and cheek stay fixed at the edges of the deformation.
            if (y < top) return brow + (y - brow) * (upper - brow) / (top - brow);
            if (y <= bottom) return upper + (y - top) * opening / (bottom - top);
            return cheek - (cheek - y) * (cheek - lower) / (cheek - bottom);
        }

        private static uint MouthColor(float x, float y, FaceMotion motion)
        {
            uint color = Mix(0xff241006, 0xff792d1b, (int)(256 * Ease(y)));
            float tongueShape = 1 - x * x / .66f - (y - .9f) * (y - .9f) / .17f;
            if (tongueShape > 0)
            {
                float highlight = Ease(tongueShape) * (1 - Ease((y - .75f) * 3));
                uint tongue = Mix(0xff8b3827, 0xffda8164, (int)(256 * highlight));
                color = Mix(color, tongue, (int)(256 * Ease(tongueShape * 1.7f) * motion.Tongue));
            }
            float upperTeeth = .18f * motion.Teeth * (1 - .5f * x * x);
            if (y < upperTeeth && Math.Abs(x) < .91f)
            {
                float rim = Ease((upperTeeth - y) * 34) * Ease((.91f - Math.Abs(x)) * 16);
                int shade = (int)(256 * Ease(y / Math.Max(.01f, upperTeeth)));
                color = Mix(color, Mix(0xfff8ead0, 0xffcda77b, shade), (int)(256 * rim));
            }
            return Mix(color, 0xff240e06, (int)(103 * Ease((Math.Abs(x) - .55f) / .45f)));
        }

        private static unsafe uint Sample(BitmapData source, float x, float y)
        {
            x = Math.Max(0, Math.Min(source.Width - 1.001f, x));
            y = Math.Max(0, Math.Min(source.Height - 1.001f, y));
            int col = (int)x, line = (int)y;
            int mixX = (int)((x - col) * 256), mixY = (int)((y - line) * 256);
            uint* top = (uint*)((byte*)source.Scan0 + line * source.Stride);
            uint* bottom = (uint*)((byte*)source.Scan0 + (line + 1) * source.Stride);
            return Mix(Mix(top[col], top[col + 1], mixX), Mix(bottom[col], bottom[col + 1], mixX), mixY);
        }

        private static uint Mix(uint first, uint second, int weight)
        {
            const uint lanes = 0x00ff00ff;
            uint b = (uint)weight, a = 256 - b;
            uint redBlue = ((first & lanes) * a + (second & lanes) * b) >> 8;
            uint alphaGreen = ((first >> 8 & lanes) * a + (second >> 8 & lanes) * b) >> 8;
            return (redBlue & lanes) | ((alphaGreen & lanes) << 8);
        }

        private static float Ease(float value)
        {
            float t = Math.Max(0, Math.Min(1, value));
            return t * t * (3 - 2 * t);
        }

        public void Dispose()
        {
            if (scratch != null) scratch.Dispose();
            if (tracked != null) tracked.Dispose();
        }
    }
}

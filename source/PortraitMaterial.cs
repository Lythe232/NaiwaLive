using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal static class PortraitMaterial
    {
        private static readonly Rectangle[] SkinSamples =
        {
            new Rectangle(477, 113, 64, 20),
            new Rectangle(457, 496, 79, 70),
            new Rectangle(430, 584, 120, 56)
        };
        private static readonly Rectangle BellySample = new Rectangle(414, 726, 156, 102);

        internal static Bitmap Match(Bitmap expression, Bitmap neutral, Appearance tone, bool quietHands)
        {
            var area = new Rectangle(Point.Empty, expression.Size);
            var result = expression.Clone(area, expression.PixelFormat);
            ColorShift skin = Difference(expression, neutral, SkinSamples);
            ColorShift belly = Difference(expression, neutral, new[] { BellySample });
            BitmapData source = neutral.LockBits(area, ImageLockMode.ReadOnly, neutral.PixelFormat);
            try
            {
                BitmapData output = result.LockBits(area, ImageLockMode.ReadWrite, result.PixelFormat);
                try { Retouch(source, output, tone, skin, belly, quietHands); }
                finally { result.UnlockBits(output); }
            }
            finally { neutral.UnlockBits(source); }
            return result;
        }

        internal static unsafe void PinkToGold(Bitmap image, bool openMouth)
        {
            var area = new Rectangle(Point.Empty, image.Size);
            BitmapData data = image.LockBits(area, ImageLockMode.ReadWrite, image.PixelFormat);
            try
            {
                Size atlas = CharacterArtwork.AtlasSize;
                int left = 444 * data.Width / atlas.Width, right = 575 * data.Width / atlas.Width;
                int top = 252 * data.Height / atlas.Height, bottom = 365 * data.Height / atlas.Height;
                for (int y = 0; y < data.Height; y++)
                {
                    byte* p = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < data.Width; x++, p += 4)
                    {
                        int alpha = p[3];
                        if (alpha == 0) continue;
                        float lift = 255f / alpha;
                        float red = p[2] * lift;
                        float skin = SkinWeight(red, p[1] * lift, p[0] * lift, Appearance.Pink);
                        if (openMouth && x >= left && x <= right && y >= top && y <= bottom)
                            skin *= Smooth(red, 184, 199);
                        p[2] = Clip(p[2] + alpha * skin * .055f, alpha);
                        p[1] = Clip(p[1] + alpha * skin * .142f, alpha);
                        p[0] = Clip(p[0] - alpha * skin * .252f, alpha);
                    }
                }
            }
            finally { image.UnlockBits(data); }
        }

        private static unsafe void Retouch(BitmapData neutral, BitmapData expression, Appearance tone,
            ColorShift skin, ColorShift belly, bool quietHands)
        {
            int width = expression.Width, height = expression.Height;
            for (int y = 0; y < height; y++)
            {
                byte* p = (byte*)expression.Scan0 + y * expression.Stride;
                byte* basePixel = (byte*)neutral.Scan0 + y * neutral.Stride;
                float row = (y + .5f) * CharacterArtwork.AtlasSize.Height / height;
                float retain = quietHands ? Smooth(row, 370, 530) : Smooth(row, 930, 1120);
                float bellyWeight = Smooth(row, 646, 730);
                if (retain >= 1)
                {
                    Buffer.MemoryCopy(basePixel, p, width * 4, width * 4);
                    continue;
                }
                for (int x = 0; x < width; x++, p += 4, basePixel += 4)
                {
                    if (p[3] != 0)
                    {
                        float lift = 255f / p[3], alpha = p[3] / 255f;
                        float red = p[2] * lift, green = p[1] * lift, blue = p[0] * lift;
                        float s = SkinWeight(red, green, blue, tone);
                        float c = (1 - s) * bellyWeight * Smooth(red, 149, 212) * Smooth(blue, 112, 166);
                        red += skin.R * s;
                        green += skin.G * s;
                        blue += skin.B * s;
                        p[2] = Clip(alpha * (red + c * belly.R), p[3]);
                        p[1] = Clip(alpha * (green + c * belly.G), p[3]);
                        p[0] = Clip(alpha * (blue + c * belly.B), p[3]);
                    }
                    if (retain > 0)
                        for (int channel = 0; channel < 4; channel++)
                            p[channel] = Clip(p[channel] + (basePixel[channel] - p[channel]) * retain, 255);
                }
            }
        }

        private static float SkinWeight(float red, float green, float blue, Appearance look)
        {
            if (look == Appearance.Pink)
                return Smooth(red - green, 24, 47) * (1 - Smooth(green - blue, 12, 31)) * Smooth(red, 75, 136);
            if (look == Appearance.Angel)
                return (1 - Smooth(red - blue, 9, 32)) * Smooth(red, 136, 206);
            return Smooth(red - blue, 51, 88) * Smooth(green - blue, 26, 55) * Smooth(red, 85, 155);
        }

        private static ColorShift Difference(Bitmap source, Bitmap target, Rectangle[] samples)
        {
            int red = 0, green = 0, blue = 0, count = 0;
            Size atlas = CharacterArtwork.AtlasSize, size = source.Size;
            foreach (Rectangle sample in samples)
                for (int y = sample.Top; y < sample.Bottom; y += 6)
                    for (int x = sample.Left; x < sample.Right; x += 6)
                    {
                        int col = x * size.Width / atlas.Width, row = y * size.Height / atlas.Height;
                        Color a = source.GetPixel(col, row), b = target.GetPixel(col, row);
                        if (a.A < 220 || b.A < 220) continue;
                        red += b.R - a.R;
                        green += b.G - a.G;
                        blue += b.B - a.B;
                        count++;
                    }
            return count == 0 ? new ColorShift() : new ColorShift(red / (float)count, green / (float)count, blue / (float)count);
        }

        private static float Smooth(float value, float left, float right)
        {
            float t = Math.Max(0, Math.Min(1, (value - left) / (right - left)));
            return t * t * (3 - 2 * t);
        }

        private static byte Clip(float value, int max) { return (byte)Math.Max(0, Math.Min(max, (int)(value + .5f))); }

        private struct ColorShift
        {
            internal readonly float R, G, B;
            internal ColorShift(float red, float green, float blue) { R = red; G = green; B = blue; }
        }
    }
}

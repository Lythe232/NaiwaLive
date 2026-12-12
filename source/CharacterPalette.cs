using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal static class CharacterPalette
    {
        // Match the warm gold sampled from the laugh footage. Its skin carries
        // more red than the standing sheet, especially in the shaded midtones.
        internal static Color MatchSkin(Color color)
        {
            int red = color.R, green = color.G, blue = color.B;
            Match(ref red, ref green, ref blue, 0);
            return Color.FromArgb(color.A, red, green, blue);
        }

        internal static unsafe void MatchStandingTexture(Bitmap bitmap)
        {
            var bounds = new Rectangle(Point.Empty, bitmap.Size);
            BitmapData data = bitmap.LockBits(bounds, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < bounds.Height; y++)
                {
                    float bellyY = (y / (float)bounds.Height - .63f) / .23f;
                    byte* pixel = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < bounds.Width; x++, pixel += 4)
                    {
                        int alpha = pixel[3];
                        if (alpha == 0 || pixel[2] <= pixel[1]) continue;
                        int red = pixel[2] * 255 / alpha, green = pixel[1] * 255 / alpha, blue = pixel[0] * 255 / alpha;
                        float belly = 0;
                        if (red > 194 && blue > 125 && red - blue < 75)
                        {
                            float bellyX = (x / (float)bounds.Width - .50f) / .37f;
                            belly = 1 - Ease(bellyX * bellyX + bellyY * bellyY, .74f, 1.09f);
                        }
                        Match(ref red, ref green, ref blue, belly);
                        pixel[2] = (byte)((red * alpha + 127) / 255);
                        pixel[1] = (byte)((green * alpha + 127) / 255);
                        pixel[0] = (byte)((blue * alpha + 127) / 255);
                    }
                }
            }
            finally { bitmap.UnlockBits(data); }
        }

        private static void Match(ref int red, ref int green, ref int blue, float belly)
        {
            float ivory = belly * Ease(red, 194, 225) * Ease(blue, 125, 164) * (1 - Ease(red - blue, 49, 75));
            float gold = (1 - ivory) * Ease(red - blue, 49, 90) * Ease(green - blue, 31, 66) *
                Ease(red - green, 7, 24) * Ease(red, 137, 193);
            float warmth = Ease(red, 150, 204);
            red = Channel(red + gold * warmth * (8 - 11 * Ease(red, 214, 246)) + ivory * 4);
            green = Channel(green + gold * warmth * (2 - 5 * Ease(green, 184, 215)) + ivory * 2);
            blue = Channel(blue - gold * warmth * (20 + 11 * Ease(blue, 76, 125)) - ivory * 8);
        }

        private static float Ease(float value, float low, float high)
        {
            float t = Math.Max(0, Math.Min(1, (value - low) / (high - low)));
            return t * t * (3 - 2 * t);
        }

        private static int Channel(float value) { return Math.Min(255, Math.Max(0, (int)(value + .5f))); }
    }
}

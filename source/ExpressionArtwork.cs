using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal sealed class ExpressionArtwork : IDisposable
    {
        private Bitmap blended;

        internal void Resize(Size size)
        {
            if (blended != null) blended.Dispose();
            blended = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        }

        internal void DrawBlend(Graphics g, Bitmap first, Bitmap second, float amount)
        {
            g.DrawImage(Blend(first, second, amount), CharacterArtwork.Stage);
        }

        internal Bitmap Blend(Bitmap first, Bitmap second, float amount)
        {
            if (amount <= 0 || first == second) return first;
            if (amount >= 1) return second;
            BlendPixels(first, second, blended, (int)(amount * 256 + .5f));
            return blended;
        }

        private static unsafe void BlendPixels(Bitmap first, Bitmap second, Bitmap target, int amount)
        {
            var area = new Rectangle(Point.Empty, first.Size);
            const PixelFormat format = PixelFormat.Format32bppPArgb;
            BitmapData a = first.LockBits(area, ImageLockMode.ReadOnly, format);
            try
            {
                BitmapData b = second.LockBits(area, ImageLockMode.ReadOnly, format);
                try
                {
                    BitmapData output = target.LockBits(area, ImageLockMode.WriteOnly, format);
                    try
                    {
                        const uint lanes = 0x00ff00ff, rounding = 0x00800080;
                        uint weight = (uint)amount, inverse = 256 - weight;
                        for (int y = 0; y < area.Height; y++)
                        {
                            uint* left = (uint*)((byte*)a.Scan0 + y * a.Stride);
                            uint* right = (uint*)((byte*)b.Scan0 + y * b.Stride);
                            uint* row = (uint*)((byte*)output.Scan0 + y * output.Stride);
                            for (int x = 0; x < area.Width; x++)
                            {
                                uint start = left[x], end = right[x];
                                uint redBlue = ((start & lanes) * inverse + (end & lanes) * weight + rounding) >> 8;
                                uint alphaGreen = ((start >> 8 & lanes) * inverse + (end >> 8 & lanes) * weight + rounding) >> 8;
                                row[x] = (redBlue & lanes) | ((alphaGreen & lanes) << 8);
                            }
                        }
                    }
                    finally { target.UnlockBits(output); }
                }
                finally { second.UnlockBits(b); }
            }
            finally { first.UnlockBits(a); }
        }

        public void Dispose()
        {
            if (blended != null) blended.Dispose();
        }
    }
}

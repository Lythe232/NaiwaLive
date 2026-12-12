using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    // The four fingers come from the standing portrait. The complete paw
    // turns about its wrist without stretching the skin across a bent joint.
    internal sealed class SigmaHand : IDisposable
    {
        private readonly Bitmap skin;
        private const int WristX = 802, WristY = 817;
        private static readonly Rectangle Crop = new Rectangle(640, 748, 222, 196);
        private static readonly double RestAngle = Math.Atan2(87, -56);

        internal unsafe SigmaHand(Bitmap portrait)
        {
            skin = new Bitmap(Crop.Width, Crop.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(skin))
            using (var outline = new GraphicsPath())
            using (var material = new TextureBrush(portrait))
            {
                // Follow the valleys between the knuckles. Only the join on
                // the forearm is feathered, entirely inside the wrist.
                outline.AddBezier(758,783,720,782,697,790,679,815);
                outline.AddBezier(679,815,665,836,678,852,694,846);
                outline.AddBezier(694,846,677,866,694,888,713,881);
                outline.AddBezier(713,881,703,898,725,915,741,902);
                outline.AddBezier(741,902,737,918,754,928,769,916);
                outline.AddBezier(769,916,786,903,787,897,803,893);
                outline.AddBezier(803,893,820,886,831,866,860,864);
                outline.AddLine(860,864,844,772);
                outline.AddBezier(844,772,814,742,799,783,758,783);
                outline.CloseFigure();
                g.TranslateTransform(-Crop.X, -Crop.Y);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(material, outline);
            }
            var area = new Rectangle(Point.Empty, skin.Size);
            BitmapData data = skin.LockBits(area, ImageLockMode.ReadWrite, skin.PixelFormat);
            try
            {
                for (int y = 0; y < data.Height; y++)
                {
                    byte* p = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < data.Width; x++, p += 4)
                    {
                        float dx = x + Crop.X - WristX, dy = y + Crop.Y - WristY;
                        float along = .8f * dx - .6f * dy;
                        float weight = Math.Min(1, Math.Max(0, (22 - along) / 39));
                        float across = Math.Abs(.6f * dx + .8f * dy);
                        float rim = 48 - .48f * Math.Min(0, along);
                        weight *= Math.Min(1, Math.Max(0, (rim - across) / 12));
                        weight = weight * weight * (3 - 2 * weight);
                        for (int c = 0; c < 4; c++) p[c] = (byte)(p[c] * weight);
                    }
                }
            }
            finally { skin.UnlockBits(data); }
        }

        internal void Draw(Graphics g, ArmPose arm)
        {
            var state = g.Save();
            double angle = Math.Atan2(arm.Fingers.Y - arm.Wrist.Y, arm.Fingers.X - arm.Wrist.X);
            float scale = CharacterArtwork.Stage.Width / CharacterArtwork.AtlasSize.Width;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TranslateTransform(arm.Wrist.X, arm.Wrist.Y);
            g.RotateTransform((float)((angle - RestAngle) * 180 / Math.PI));
            g.ScaleTransform(scale, scale);
            g.DrawImage(skin, new Rectangle(Crop.X - WristX, Crop.Y - WristY, Crop.Width, Crop.Height));
            g.Restore(state);
        }

        public void Dispose() { skin.Dispose(); }
    }
}

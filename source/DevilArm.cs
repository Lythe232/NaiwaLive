using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    internal sealed partial class FaceRig
    {
        // Trim only the side with a raised arm. Leave the mouse and typing poses intact.
        private static uint Torso(uint color, float x, float y, float scale)
        {
            if (y < 490 || color == 0) return color;
            float width = 357 + .112f * (y - 620) + 22 * Ease((y - 835) / 150);
            float edge = width - Math.Abs(x - 509);
            if (edge * scale < -1) return 0;
            float dark = Ease((y - 532) / 117) * Ease((94 - edge) / 98);
            if (dark > 0 && color >> 24 >= 245) color = Mix(color, 0xff6f0611, (int)(137 * dark));
            return edge * scale >= 1 ? color : Mix(0, color, (int)(256 * Ease(.5f + edge * scale * .5f)));
        }

        // All joints are in portrait coordinates until the paw is drawn.
        private static ArmPose DevilArm(bool left, float think, float surprise, float laugh)
        {
            float up = think + surprise;
            float arc = 4 * up * (1 - up);
            float wristX = 810 - 218 * think - 73 * surprise - 93 * laugh + 22 * arc;
            float wristY = 796 - 384 * think - 441 * surprise - 41 * laugh;
            float elbowX = 901 - 142 * think - 20 * surprise - 23 * laugh + 29 * arc;
            float elbowY = 739 - 133 * think - 218 * surprise - 13 * laugh;
            double angle = 2.05 + 1.58 * think + 1.86 * surprise + .36 * laugh;
            float sign = left ? -1 : 1;
            float center = left ? 1018 : 0;
            PointF wrist = new PointF(center + sign * wristX, wristY);
            return new ArmPose {
                Shoulder = new PointF(center + sign * 755, 568),
                Elbow = new PointF(center + sign * elbowX, elbowY),
                Wrist = wrist,
                Fingers = new PointF(wrist.X + sign * 95 * (float)Math.Cos(angle), wrist.Y + 95 * (float)Math.Sin(angle))
            };
        }

        private static void DrawHand(Graphics g, CharacterArtwork character, ArmPose arm, bool left)
        {
            arm.Wrist = CharacterArtwork.StagePoint(arm.Wrist.X, arm.Wrist.Y);
            arm.Fingers = CharacterArtwork.StagePoint(arm.Fingers.X, arm.Fingers.Y);
            var saved = g.Save();
            g.TranslateTransform(arm.Wrist.X, arm.Wrist.Y);
            g.ScaleTransform(1.27f, 1.27f);
            g.TranslateTransform(-arm.Wrist.X, -arm.Wrist.Y);
            character.DrawPaw(g, arm, left, true);
            g.Restore(saved);
        }

        private static unsafe void ShadeArm(BitmapData dst, ArmPose arm)
        {
            float sx = dst.Width / 1018f, sy = dst.Height / 1545f;
            int first = arm.Shoulder.X < 508 ? 0 : dst.Width / 2;
            int last = first == 0 ? dst.Width / 2 : dst.Width;
            for (int y = (int)(235 * sy); y < 965 * sy; y++)
            {
                uint* row = (uint*)((byte*)dst.Scan0 + y * dst.Stride);
                for (int x = first; x < last; x++)
                {
                    float px = (x + .5f) / sx, py = (y + .5f) / sy;
                    uint skin = Torso(row[x], px, py, sx);
                    uint c = ArmSegment(skin, px, py, arm.Shoulder, arm.Elbow, 104, 94, true, sx);
                    row[x] = ArmSegment(c, px, py, arm.Elbow, arm.Wrist, 94, 50, false, sx);
                }
            }
        }

        private static uint ArmSegment(uint color, float x, float y, PointF start, PointF end,
            float r0, float r1, bool upper, float scale)
        {
            float dx = end.X - start.X, dy = end.Y - start.Y;
            float t = ((x - start.X) * dx + (y - start.Y) * dy) / (dx * dx + dy * dy);
            t = Math.Min(1, Math.Max(0, t));
            float radius = r0 + (r1 - r0) * Ease(t);
            float u = (x - start.X - t * dx) / radius;
            float v = (y - start.Y - t * dy) / radius;
            float d = u * u + v * v;
            if (d > 2.2f) return color;
            float blend = upper ? Ease(t / .75f) : 1;
            if (upper) blend = Math.Max(blend, Ease((Math.Abs(x - 509) - 289) / 58) * Ease((y - 475) / 103));
            float coverage = Ease(.5f + (1 - d) * radius * scale * .36f) * blend;
            float shadow = (1 - Ease((d - .87f) / .98f)) * Ease(t * 2);
            if (shadow > 0 && color >> 24 >= 245)
                color = Mix(color, 0xff490412, (int)(shadow * (upper ? 92 : 132)));
            if (coverage <= 0) return color;
            float light = .70f * (float)Math.Sqrt(Math.Max(0, 1 - d)) - .22f * u - .48f * v;
            uint red = Mix(0xff820516, 0xffdb1520, (int)(256 * Ease((light + .38f) / 1.05f)));
            red = Mix(red, 0xffff5a55, (int)(153 * Ease((light - .62f) / .29f)));
            return Mix(color, red, (int)(coverage * 256));
        }
    }
}

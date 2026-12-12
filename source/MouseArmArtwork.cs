using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NaiwaDesktop
{
    internal sealed class MouseArmArtwork : IDisposable
    {
        private static readonly PointF Shoulder = CharacterArtwork.StagePoint(266, 610);
        private static readonly PointF Elbow = CharacterArtwork.StagePoint(122, 746);
        private static readonly PointF Wrist = CharacterArtwork.StagePoint(210, 803);
        private static readonly PointF Grip = CharacterArtwork.StagePoint(222, 897);
        private const float PaintedDepth = 38;
        internal static readonly float UpperLength = BoneLength(Shoulder, Elbow);
        internal static readonly float LowerLength = BoneLength(Elbow, Wrist);
        private static readonly PointF RestAxis = TypingRig.Unit(TypingRig.Subtract(Wrist, Shoulder));
        private static readonly PointF ForearmAxis = TypingRig.Unit(TypingRig.Subtract(Wrist, Elbow));
        private static readonly float RestTurn = Dot(TypingRig.Subtract(Elbow, Shoulder), new PointF(-RestAxis.Y, RestAxis.X));
        private static readonly float RestProjection = RestTurn / (float)Math.Sqrt(RestTurn * RestTurn + PaintedDepth * PaintedDepth);

        private const int SampleScale = 2, GridStep = 16;
        private static readonly PointF SigmaShoulder = CharacterArtwork.StagePoint(225, 551);
        private static readonly PointF SigmaElbow = CharacterArtwork.StagePoint(104, 748);
        private static readonly PointF SigmaWrist = CharacterArtwork.StagePoint(216, 817);
        private static readonly PointF SigmaFingers = CharacterArtwork.StagePoint(272, 904);
        private readonly Rectangle textureArea, drawingArea;
        private readonly int textureWidth;
        private readonly int[] texture;
        private int outputWidth, outputHeight;
        private float rasterScaleX, rasterScaleY;
        private int[] pixels;
        private Bitmap frame;
        private readonly PointF[,] mesh;
        private TypingPose previousBody;
        private PointF previousContact;
        private ArmPose previousArm;
        private bool hasFrame;

        internal MouseArmArtwork(Bitmap reference, bool muscular = false)
        {
            textureArea = muscular ? new Rectangle(141, 141, 120, 176) : new Rectangle(137, 150, 128, 168);
            drawingArea = muscular ? new Rectangle(85, 90, 320, 324) : new Rectangle(93, 134, 225, 259);
            textureWidth = textureArea.Width * SampleScale;
            int textureHeight = textureArea.Height * SampleScale;
            texture = new int[textureWidth * textureHeight];
            mesh = new PointF[textureHeight / GridStep + 1, textureWidth / GridStep + 1];
            using (var sprite = new Bitmap(textureWidth, textureHeight, PixelFormat.Format32bppPArgb))
            using (GraphicsPath path = muscular ? SigmaOutline() : Outline())
            {
                using (Graphics g = Graphics.FromImage(sprite))
                using (var brush = new TextureBrush(reference))
                {
                    PointF origin = CharacterArtwork.StagePoint(0, 0);
                    PointF unit = CharacterArtwork.StagePoint(1, 1);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var transform = new Matrix((unit.X - origin.X) * SampleScale, 0, 0,
                        (unit.Y - origin.Y) * SampleScale, (origin.X - textureArea.X) * SampleScale,
                        (origin.Y - textureArea.Y) * SampleScale)) g.Transform = transform;
                    g.FillPath(brush, path);
                }
                CopyPixels(sprite, texture, false);
                for (int y = 0; y < textureHeight; y++)
                {
                    float stageY = textureArea.Y + y / (float)SampleScale;
                    // Keep the source skin solid along the outer silhouette.
                    // Only feather the small seam tucked inside the shoulder.
                    int alpha = (int)(256 * (muscular ? Smooth((stageY - 141) / 11) : Smooth((stageY - 181) / 14)));
                    for (int x = 0; x < textureWidth; x++)
                    {
                        int i = y * textureWidth + x;
                        float stageX = textureArea.X + x / (float)SampleScale;
                        int fade = muscular ? (int)(alpha * (1 - (1 - Smooth((stageY - 180) / 22)) * Smooth((stageX - 205) / 22))) : alpha;
                        if (fade < 256) texture[i] = Tint(texture[i], fade);
                    }
                }
            }
        }

        // Keep the source texture at 2x. Rasterize the mesh for the actual window DPI.
        internal void Resize(float scale)
        {
            scale = Math.Min(SampleScale, Math.Max(.75f, scale * 1.42f));
            int width = (int)Math.Ceiling(drawingArea.Width * scale);
            if (frame != null && width == outputWidth) return;
            outputWidth = width;
            outputHeight = (int)Math.Ceiling(drawingArea.Height * scale);
            rasterScaleX = outputWidth / (float)drawingArea.Width;
            rasterScaleY = outputHeight / (float)drawingArea.Height;
            pixels = new int[outputWidth * outputHeight];
            if (frame != null) frame.Dispose();
            frame = new Bitmap(outputWidth, outputHeight, PixelFormat.Format32bppPArgb);
            hasFrame = false;
        }

        internal static ArmPose At(TypingPose body, PointF contact)
        {
            PointF shoulder = body.Transform(Shoulder);
            PointF wrist = Add(contact, TypingRig.Subtract(Wrist, Grip));
            PointF delta = TypingRig.Subtract(wrist, shoulder);
            float distance = TypingRig.Length(delta);
            PointF axis = TypingRig.Unit(delta);
            float along = (UpperLength * UpperLength + distance * distance - LowerLength * LowerLength) / (2 * distance);
            float turn = (float)Math.Sqrt(Math.Max(0, UpperLength * UpperLength - along * along));
            PointF elbow = TypingRig.Along(TypingRig.Along(shoulder, axis, along), new PointF(-axis.Y, axis.X), turn * RestProjection);
            return new ArmPose { Shoulder = shoulder, Elbow = elbow, Wrist = wrist, Fingers = contact,
                ElbowDepth = turn * (float)Math.Sqrt(1 - RestProjection * RestProjection) };
        }

        internal void Draw(Graphics g, TypingPose body, PointF contact)
        {
            if (!hasFrame || previousContact != contact || previousBody.A != body.A || previousBody.B != body.B ||
                previousBody.C != body.C || previousBody.D != body.D || previousBody.X != body.X || previousBody.Y != body.Y)
            {
                Skin(body, At(body, contact));
                previousBody = body;
                previousContact = contact;
                hasFrame = true;
            }
            g.DrawImage(frame, drawingArea);
        }

        internal static ArmPose ThinkingRightArm(float progress)
        {
            PointF shoulder = Mirror(SigmaShoulder);
            PointF elbow = Curve(Mirror(SigmaElbow), CharacterArtwork.StagePoint(918, 741),
                CharacterArtwork.StagePoint(837, 671), CharacterArtwork.StagePoint(748, 632), progress);
            PointF restWrist = Mirror(SigmaWrist);
            PointF wrist = Curve(restWrist, CharacterArtwork.StagePoint(795, 748),
                CharacterArtwork.StagePoint(694, 545), CharacterArtwork.StagePoint(640, 438), progress);
            PointF restingHand = TypingRig.Subtract(Mirror(SigmaFingers), restWrist);
            double restAngle = Math.Atan2(restingHand.Y, restingHand.X);
            double angle = restAngle + 1.61 * Smooth((progress - .05f) / .92f);
            var direction = new PointF((float)Math.Cos(angle), (float)Math.Sin(angle));
            return new ArmPose
            {
                Shoulder = shoulder, Elbow = elbow, Wrist = wrist,
                Fingers = TypingRig.Along(wrist, direction, TypingRig.Length(restingHand))
            };
        }

        internal static ArmPose RestingLeftArm()
        {
            return new ArmPose { Shoulder = SigmaShoulder, Elbow = SigmaElbow, Wrist = SigmaWrist, Fingers = SigmaFingers };
        }

        internal void DrawMuscular(Graphics g, ArmPose arm)
        {
            if (!hasFrame || arm.Shoulder != previousArm.Shoulder || arm.Elbow != previousArm.Elbow ||
                arm.Wrist != previousArm.Wrist || arm.Fingers != previousArm.Fingers)
            {
                var upper = new BoneMap(SigmaShoulder, SigmaElbow, arm.Shoulder, arm.Elbow);
                var lower = new BoneMap(SigmaElbow, SigmaWrist, arm.Elbow, arm.Wrist);
                var hand = new BoneMap(SigmaWrist, SigmaFingers, arm.Wrist, arm.Fingers);
                var forearm = TypingRig.Unit(TypingRig.Subtract(SigmaWrist, SigmaElbow));
                PointF shoulderOffset = TypingRig.Subtract(arm.Shoulder, SigmaShoulder);
                PointF armAxis = TypingRig.Unit(TypingRig.Subtract(arm.Wrist, arm.Elbow));
                float extended = Smooth((armAxis.Y - forearm.Y + .10f) / .45f);
                for (int y = 0; y < mesh.GetLength(0); y++)
                    for (int x = 0; x < mesh.GetLength(1); x++)
                    {
                        PointF p = SamplePoint(x, y);
                        float wrist = Smooth((Dot(TypingRig.Subtract(p, SigmaWrist), forearm) + 5) / 15) *
                            Smooth((p.Y - 256) / 19);
                        wrist = Math.Max(wrist, Smooth((p.Y - 278) / 12));
                        PointF upperSkin = upper.Transform(p);
                        // The upper rim is carried by the same deltoid as the
                        // torso. Rotation gradually takes over towards the elbow.
                        float root = Smooth((p.Y - 176) / 50);
                        upperSkin = Blend(Add(p, shoulderOffset), upperSkin, root);
                        // Blend around the elbow instead of across it. A broad
                        // outer arc keeps the elbow round as the forearm turns.
                        float outer = Smooth((SigmaElbow.X + 16 - p.X) / 36);
                        float bend = Smooth((p.Y - 239 + (24 - 15 * extended) * outer) / (21 + 38 * outer));
                        PointF fore = lower.Transform(p);
                        // Avoid pulling the outer elbow up the length of a
                        // straightened forearm when reaching a distant key.
                        float behind = Dot(TypingRig.Subtract(p, SigmaElbow), forearm);
                        if (behind < 0) fore = TypingRig.Along(fore, armAxis, -behind * extended * outer);
                        PointF limb = Blend(upperSkin, fore, bend);
                        if (outer > 0 && bend > 0 && bend < 1)
                        {
                            PointF radial = TypingRig.Subtract(limb, arm.Elbow);
                            float d = TypingRig.Length(radial);
                            float radius = TypingRig.Length(TypingRig.Subtract(p, SigmaElbow));
                            if (d > 1 && radius < 42)
                            {
                                float weight = outer * 4 * bend * (1 - bend) * (1 - Smooth((radius - 26) / 16));
                                limb = TypingRig.Along(limb, radial, weight * Math.Min(.65f, radius / d - 1));
                            }
                        }
                        mesh[y, x] = OutputPoint(Blend(limb, hand.Transform(p), wrist));
                    }
                Rasterize();
                previousArm = arm;
                hasFrame = true;
            }
            g.DrawImage(frame, drawingArea);
        }

        private static PointF Curve(PointF start, PointF first, PointF second, PointF end, float progress)
        {
            PointF a = Blend(start, first, progress), b = Blend(first, second, progress), c = Blend(second, end, progress);
            return Blend(Blend(a, b, progress), Blend(b, c, progress), progress);
        }

        private static PointF Mirror(PointF point)
        {
            return new PointF(CharacterArtwork.Stage.Left * 2 + CharacterArtwork.Stage.Width - point.X, point.Y);
        }

        private void Skin(TypingPose body, ArmPose arm)
        {
            var upper = new BoneMap(Shoulder, Elbow, arm.Shoulder, arm.Elbow);
            var lower = new BoneMap(Elbow, Wrist, arm.Elbow, arm.Wrist);
            PointF handTranslation = TypingRig.Subtract(arm.Fingers, Grip);
            int rows = mesh.GetLength(0), columns = mesh.GetLength(1);
            // Feather between joint transforms. Every hand vertex uses the same
            // translation, so clicking and dragging never change its size.
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    PointF p = SamplePoint(x, y);
                    PointF shoulder = Blend(body.Transform(p), upper.Transform(p), Smooth((p.Y - 197) / 36));
                    PointF elbow = Blend(shoulder, lower.Transform(p), Smooth((p.Y - 233) / 30));
                    float alongWrist = Dot(TypingRig.Subtract(p, Wrist), ForearmAxis);
                    float hand = Smooth((alongWrist + 10) / 22) * Smooth((p.Y - 249) / 23);
                    hand = Math.Max(hand, Smooth((p.Y - 275) / 16));
                    PointF skin = Blend(elbow, Add(p, handTranslation), hand);
                    mesh[y, x] = OutputPoint(skin);
                }
            Rasterize();
        }

        private PointF SamplePoint(int x, int y)
        {
            return new PointF(textureArea.X + x * GridStep / SampleScale, textureArea.Y + y * GridStep / SampleScale);
        }

        private PointF OutputPoint(PointF point)
        {
            return new PointF((point.X - drawingArea.X) * rasterScaleX, (point.Y - drawingArea.Y) * rasterScaleY);
        }

        private void Rasterize()
        {
            int rows = mesh.GetLength(0), columns = mesh.GetLength(1);
            Array.Clear(pixels, 0, pixels.Length);
            for (int y = 0; y < rows - 1; y++)
                for (int x = 0; x < columns - 1; x++)
                {
                    PointF tl = mesh[y, x], tr = mesh[y, x + 1], bl = mesh[y + 1, x], br = mesh[y + 1, x + 1];
                    var source = new PointF(x * GridStep, y * GridStep);
                    Triangle(tl, tr, bl, source, GridStep);
                    Triangle(br, bl, tr, Add(source, new PointF(GridStep, GridStep)), -GridStep);
                }
            CopyPixels(frame, pixels, true);
        }

        private void Triangle(PointF a, PointF b, PointF c, PointF source, int step)
        {
            PointF u = TypingRig.Subtract(b, a), v = TypingRig.Subtract(c, a);
            float area = u.X * v.Y - u.Y * v.X;
            if (area <= .001f) return;
            float invArea = 1 / area;
            int left = Math.Max(0, (int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))));
            int top = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))));
            int right = Math.Min(outputWidth, (int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))));
            int bottom = Math.Min(outputHeight, (int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))));
            for (int y = top; y < bottom; y++)
            {
                float dy = y + .5f - a.Y, dx = left + .5f - a.X;
                float s = (v.Y * dx - v.X * dy) * invArea, t = (u.X * dy - u.Y * dx) * invArea;
                for (int x = left; x < right; x++, s += v.Y * invArea, t -= u.Y * invArea)
                {
                    if (s < -.0001f || t < -.0001f || s + t > 1.0001f) continue;
                    int color = Sample(source.X + s * step - .5f, source.Y + t * step - .5f);
                    if (color == 0) continue;
                    int index = y * outputWidth + x;
                    int alpha = (int)((uint)color >> 24);
                    int under = pixels[index];
                    pixels[index] = alpha == 255 || under == 0 ? color : unchecked(color + Tint(under, 255 - alpha));
                }
            }
        }

        private int Sample(float x, float y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            if (ix < 0 || iy < 0 || ix >= textureWidth - 1 || iy >= texture.Length / textureWidth - 1) return 0;
            int start = iy * textureWidth + ix;
            int a = texture[start], b = texture[start + 1], c = texture[start + textureWidth], d = texture[start + textureWidth + 1];
            if ((a | b | c | d) == 0) return 0;
            int tx = (int)((x - ix) * 256), ty = (int)((y - iy) * 256);
            return Mix(Mix(a, b, tx), Mix(c, d, tx), ty);
        }

        private static int Mix(int a, int b, int amount)
        {
            // The source is premultiplied ARGB. Keep channels on independent lanes.
            const uint lanes = 0x00ff00ff;
            uint left = (uint)(256 - amount), right = (uint)amount;
            uint redBlue = ((((uint)a & lanes) * left + ((uint)b & lanes) * right) >> 8) & lanes;
            uint alphaGreen = (((uint)a >> 8 & lanes) * left + ((uint)b >> 8 & lanes) * right) & (lanes << 8);
            return unchecked((int)(redBlue | alphaGreen));
        }

        private static int Tint(int value, int alpha) { return Mix(0, value, alpha); }

        private static void CopyPixels(Bitmap bitmap, int[] data, bool write)
        {
            BitmapData bits = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size),
                write ? ImageLockMode.WriteOnly : ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                if (write) Marshal.Copy(data, 0, bits.Scan0, data.Length);
                else Marshal.Copy(bits.Scan0, data, 0, data.Length);
            }
            finally { bitmap.UnlockBits(bits); }
        }

        private static GraphicsPath Outline()
        {
            var path = new GraphicsPath();
            path.AddBezier(0, 458, 130, 453, 231, 464, 298, 507);
            path.AddBezier(298, 507, 306, 559, 286, 617, 270, 660);
            path.AddBezier(270, 660, 249, 713, 231, 739, 216, 765);
            path.AddBezier(216, 765, 229, 789, 256, 801, 273, 825);
            path.AddBezier(273, 825, 291, 849, 296, 875, 289, 891);
            path.AddBezier(289, 891, 284, 903, 271, 902, 266, 898);
            path.AddBezier(266, 898, 258, 914, 241, 912, 235, 905);
            path.AddBezier(235, 905, 227, 919, 209, 916, 203, 905);
            path.AddBezier(203, 905, 193, 917, 178, 910, 173, 895);
            path.AddBezier(173, 895, 168, 876, 143, 860, 119, 849);
            path.AddBezier(119, 849, 92, 838, 68, 814, 56, 774);
            path.AddBezier(56, 774, 44, 738, 51, 674, 22, 586);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath SigmaOutline()
        {
            var path = new GraphicsPath();
            path.AddLine(0, 414, 264, 414);
            path.AddLine(264, 414, 264, 478);
            path.AddBezier(264, 478, 303, 513, 278, 563, 243, 599);
            path.AddBezier(243, 599, 260, 653, 244, 688, 214, 725);
            path.AddBezier(214, 725, 228, 744, 231, 769, 249, 782);
            path.AddBezier(249, 782, 313, 767, 357, 801, 337, 845);
            path.AddBezier(337, 845, 329, 867, 321, 876, 311, 884);
            path.AddBezier(311, 884, 295, 910, 270, 931, 242, 920);
            path.AddBezier(242, 920, 217, 916, 209, 881, 174, 871);
            // Outside the hand and chest, follow the portrait's own alpha.
            path.AddLine(174, 871, 0, 891);
            path.CloseFigure();
            return path;
        }

        private struct BoneMap
        {
            private readonly PointF start, target, tangent, normal, advance, across;

            internal BoneMap(PointF start, PointF end, PointF target, PointF goal)
            {
                this.start = start;
                this.target = target;
                PointF bone = TypingRig.Subtract(end, start);
                float length = TypingRig.Length(bone);
                tangent = TypingRig.Unit(bone);
                normal = new PointF(-tangent.Y, tangent.X);
                PointF next = TypingRig.Subtract(goal, target);
                advance = new PointF(next.X / length, next.Y / length);
                PointF heading = TypingRig.Unit(next);
                across = new PointF(-heading.Y, heading.X);
            }

            internal PointF Transform(PointF point)
            {
                PointF relative = TypingRig.Subtract(point, start);
                return TypingRig.Along(TypingRig.Along(target, advance, Dot(relative, tangent)), across, Dot(relative, normal));
            }
        }

        private static float BoneLength(PointF a, PointF b)
        {
            PointF d = TypingRig.Subtract(a, b);
            return (float)Math.Sqrt(Dot(d, d) + PaintedDepth * PaintedDepth);
        }

        private static PointF Add(PointF a, PointF b) { return new PointF(a.X + b.X, a.Y + b.Y); }
        private static float Dot(PointF a, PointF b) { return a.X * b.X + a.Y * b.Y; }
        private static PointF Blend(PointF a, PointF b, float amount) { return TypingRig.Along(a, TypingRig.Subtract(b, a), amount); }
        private static float Smooth(float value)
        {
            float t = Math.Max(0, Math.Min(1, value));
            return t * t * (3 - 2 * t);
        }

        public void Dispose() { if (frame != null) frame.Dispose(); }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    // Screen-right arm. All targets are in the same local space as the eyes
    // and the hat. The opposite hand keeps its independent mouse constraint.
    internal sealed class TapArm : IDisposable
    {
        private const int X = 280, Y = 24, Width = 296, Height = 420, Scale = 2;
        private readonly Bitmap layer = new Bitmap(Width * Scale, Height * Scale, PixelFormat.Format32bppPArgb);
        private readonly Bitmap forearmLayer = new Bitmap(Width * Scale, Height * Scale, PixelFormat.Format32bppPArgb);
        private ArmPose lastUpper, lastLower;
        private Size lastSize;
        private float lastFold;
        private bool cachedUpper, cachedLower;

        private static bool SameArm(ArmPose a, ArmPose b)
        {
            return a.Shoulder == b.Shoulder && a.Elbow == b.Elbow && a.Wrist == b.Wrist;
        }

        private readonly Bitmap palm = OpenPalm();

        private static PointF Mix(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        private static double HandAngle(bool wave, float swing, float lift)
        {
            double raised = wave ? -Math.PI * .5 + .09 + .48 * swing : 3.84 + swing * .14;
            return 2.06 + (raised - 2.06) * lift;
        }

        internal static ArmPose At(Appearance look, TapGesture gesture, float lift, float swing, bool glasses)
        {
            bool wave = gesture == TapGesture.Wave;
            bool strong = look == Appearance.Sigma;
            PointF shoulder = strong ? new PointF(407, 190) : new PointF(394, 196);
            // Lift the shoulder along the flank as the arm comes up. The
            // muscular portrait already has a deltoid just below the collar.
            PointF socket = strong ? new PointF(409, 182) :
                (wave ? new PointF(399, 170) : new PointF(400, glasses ? 179 : 176));
            shoulder = Mix(shoulder, socket, lift);
            PointF elbow = strong ? new PointF(446, 252) : new PointF(438, 247);
            PointF wrist = strong ? new PointF(409, 276) : new PointF(412, 268);
            float arc = 4 * lift * (1 - lift);
            PointF raisedElbow, raisedWrist;
            if (wave)
            {
                raisedElbow = new PointF(465 + 3 * swing, 157);
                double turn = .12 + .30 * swing;
                raisedWrist = new PointF(raisedElbow.X + 62 * (float)Math.Sin(turn),
                    raisedElbow.Y - 62 * (float)Math.Cos(turn));
            }
            else
            {
                PointF eye = strong ? CharacterArtwork.StagePoint(588, 220) :
                    look == Appearance.Devil ? CharacterArtwork.StagePoint(600, 236) : CharacterArtwork.StagePoint(614, 203);
                raisedWrist = new PointF(eye.X + 16 + swing * 4, eye.Y + (glasses ? 40 : 25) + 3 * swing);
                raisedElbow = new PointF(raisedWrist.X + 60 - swing, raisedWrist.Y + 42);
            }
            elbow = Mix(elbow, raisedElbow, lift);
            wrist = Mix(wrist, raisedWrist, lift);
            elbow.X += arc * (wave ? 7 : 15);
            wrist.X += arc * (wave ? 46 : 6);
            // Move the wrist out in front before lifting it past the elbow.
            wrist.Y += arc * (wave ? 25 : -3);
            double angle = HandAngle(wave, swing, lift);
            PointF axis = new PointF((float)Math.Cos(angle), (float)Math.Sin(angle));
            return new ArmPose { Shoulder = shoulder, Elbow = elbow, Wrist = wrist,
                Fingers = TypingRig.Along(wrist, axis, 32) };
        }

        private static float Saturate(float f) { return f <= 0 ? 0 : f >= 1 ? 1 : f; }

        private static ArmPose Resolve(Appearance look, TapMotion tap, bool glasses, TypingPose body, bool typing, out float reach)
        {
            ArmPose arm = At(look, tap.Hand, tap.Lift, tap.Swing, glasses);
            reach = typing ? Saturate(1 - tap.Lift / .68f) : 0;
            reach = reach * reach * (3 - 2 * reach);
            if (reach > 0)
            {
                arm.Shoulder = Mix(arm.Shoulder, body.InverseTransform(body.Right.Shoulder), reach);
                arm.Elbow = Mix(arm.Elbow, body.InverseTransform(body.Right.Elbow), reach);
                arm.Wrist = Mix(arm.Wrist, body.InverseTransform(body.Right.Wrist), reach);
                // Move the wrist and turn the hand independently. Interpolating
                // opposite finger vectors would flip the palm during a wave.
                PointF target = TypingRig.Subtract(body.InverseTransform(body.Right.Fingers),
                    body.InverseTransform(body.Right.Wrist));
                double keyAngle = Math.Atan2(target.Y, target.X);
                double angle = HandAngle(tap.Hand == TapGesture.Wave, tap.Swing, tap.Lift);
                angle += (keyAngle - angle) * reach;
                PointF axis = new PointF((float)Math.Cos(angle), (float)Math.Sin(angle));
                arm.Fingers = TypingRig.Along(arm.Wrist, axis, 32 + (TypingRig.Palm - 32) * reach);
            }
            return arm;
        }

        // Composite the two parts on opposite sides of the outfit. Neither
        // layer borrows its coverage from the colour or alpha underneath it.
        internal void DrawUpper(Graphics g, Appearance look, TapMotion tap, bool glasses, TypingPose body, bool typing, Bitmap torso, ArmPose sigmaArm)
        {
            float reach;
            bool strong = look == Appearance.Sigma;
            ArmPose arm = strong ? sigmaArm : Resolve(look, tap, glasses, body, typing, out reach);
            float fold = tap.Hand == TapGesture.RubEye ? Ease((tap.Lift - .61f) / .35f) : 0;
            // Keep a convex upper arm outside the torso when the forearm
            // foreshortens it. Both endpoints stay on the same skeleton.
            float flex = strong ? 0 : fold * 7;
            if (strong && cachedUpper && SameArm(lastUpper, arm) && lastFold == fold && torso.Size == lastSize)
            {
                Composite(g, layer, arm, false);
                return;
            }
            cachedUpper = false;
            using (var paint = Graphics.FromImage(layer)) paint.Clear(Color.Transparent);
            var data = layer.LockBits(new Rectangle(0, 0, layer.Width, layer.Height), ImageLockMode.ReadWrite, layer.PixelFormat);
            try
            {
                Segment(data, arm.Shoulder, arm.Elbow, strong ? 30 : 31, strong ? 24 : 27, true, strong, PointF.Empty, flex);
            }
            finally { layer.UnlockBits(data); }
            if (look != Appearance.Original && !strong) AppearanceArtwork.TintSkin(layer, look);
            JoinShoulder(torso, arm, strong, fold, flex);
            lastSize = torso.Size;
            lastUpper = arm;
            lastFold = fold;
            cachedUpper = strong;
            cachedLower = false;
            Composite(g, layer, arm, false);
        }

        private static float Ease(float t)
        {
            t = Saturate(t);
            return t * t * (3 - 2 * t);
        }

        // The shallow notch between shoulder and biceps is shared by
        // the skin silhouette and its join with the underlying portrait.
        private static float UpperContour(float t)
        {
            float crease = Ease(1 - Math.Abs(t - .41f) * 5.5f);
            return 4 * t * (1 - t) * (5.4f - 1.6f * crease);
        }

        // Join the neck silhouette to the raised arm. A broad fillet on top
        // and a much tighter one below leave the armpit on the outer flank.
        private unsafe void JoinShoulder(Bitmap torso, ArmPose arm, bool strong, float folded, float flex)
        {
            PointF delta = TypingRig.Subtract(arm.Elbow, arm.Shoulder);
            PointF axis = TypingRig.Unit(delta);
            float length = Math.Max(1, TypingRig.Length(delta));
            PointF forearm = TypingRig.Subtract(arm.Wrist, arm.Elbow);
            float inverse = 1 / Math.Max(1, forearm.X * forearm.X + forearm.Y * forearm.Y);
            RectangleF stage = CharacterArtwork.Stage;
            var region = new Rectangle((int)((arm.Shoulder.X - X - 50) * Scale),
                (int)((arm.Shoulder.Y - Y - 58) * Scale), 116 * Scale, 118 * Scale);
            region.Intersect(new Rectangle(Point.Empty, layer.Size));
            if (region.Width <= 0 || region.Height <= 0) return;
            var src = torso.LockBits(new Rectangle(Point.Empty, torso.Size), ImageLockMode.ReadOnly, torso.PixelFormat);
            try
            {
                var dst = layer.LockBits(region, ImageLockMode.ReadWrite, layer.PixelFormat);
                try
                {
                    float density = src.Width / stage.Width;
                    for (int y = 0; y < dst.Height; ++y)
                    {
                        float sy = (y + region.Y + .5f) / Scale + Y;
                        int row = (int)((sy - stage.Y) * src.Height / stage.Height);
                        if ((uint)row >= (uint)src.Height) continue;
                        byte* skin = (byte*)src.Scan0 + row * src.Stride;
                        int edge = src.Width - 1;
                        while (edge >= 0 && skin[4 * edge + 3] < 128) --edge;
                        int inset = edge - (int)(5 * density);
                        if (inset < 0) continue;
                        float rim = stage.X + (edge + .5f) / density;
                        float dy = sy - arm.Shoulder.Y;
                        byte* pixel = (byte*)dst.Scan0 + y * dst.Stride;
                        for (int x = 0; x < dst.Width; ++x, pixel += 4)
                        {
                            float sx = (x + region.X + .5f) / Scale + X;
                            float dx = sx - arm.Shoulder.X;
                            float along = dx * axis.X + dy * axis.Y;
                            float across = dy * axis.X - dx * axis.Y;
                            float t = Saturate(along / length);
                            float radius = (strong ? 30 : 31) - (strong ? 6 : 4) * Ease(t);
                            radius += strong ? UpperContour(t) : 4 * t * (1 - t) * flex;
                            float u = dx - delta.X * t, v = dy - delta.Y * t;
                            float limb = radius - (float)Math.Sqrt(u*u + v*v);
                            float body = (rim - sx) * .8f;
                            float underside = across + (dy - across) * folded;
                            float lower = Ease((underside + 12) / 26);
                            float width = (strong ? 14 : 26) * (1 - lower) + 7 * lower;
                            float h = Saturate(1 - Math.Abs(limb - body) / width);
                            float round = width * .25f * h * h;
                            if (limb < -Math.Max(12, width) || body < -Math.Max(width, 18) || (body < 0 && limb < 0 && round == 0)) continue;
                            int col = Math.Min(inset, (int)((sx - stage.X) * density));
                            if (col < 0) continue;
                            byte* sample = skin + col * 4;
                            if (sample[3] < 250) continue;

                            // Preserve the portrait's chest and shoulder lighting.
                            // Darken the fold under the arm, never the inner end cap.
                            float outside = Ease(-body / Math.Max(width, 18));
                            float crease = lower * Ease((underside - 9) / 19) * Ease((dx + 23) / 33);
                            // When the arm folds back, its underside turns out of view.
                            float shade = (1 - .11f * folded) * crease * Ease((limb + 6) / 8) * Ease((21 - limb) / 20);
                            // The elbow casts a small shadow onto the deltoid as it folds
                            // towards the face. Keep the forearm itself fully opaque.
                            float contact = 0;
                            if (folded > 0 && dy > -50)
                            {
                                float ex = dx - delta.X + 3, ey = dy - delta.Y - 5;
                                float f = Saturate((ex * forearm.X + ey * forearm.Y) * inverse);
                                ex -= forearm.X * f;
                                ey -= forearm.Y * f;
                                float distance = (float)Math.Sqrt(ex * ex + ey * ey);
                                float spread = (strong ? 41 : 37) - 11 * Ease(f);
                                contact = folded * Ease((spread - distance) / 14) *
                                    Ease((dy + 50) / 17) * Ease((limb + 10) / 16);
                            }
                            float roll = Ease((dx + 12 + 9 * crease + 22 * folded) / (strong ? 37 : 49)) * Ease((limb + 1) / 16);
                            roll += (1 - roll) * outside;
                            float a = pixel[3] / 255f;
                            float coverage = body > 0 ? 1 : Math.Max(a, Saturate(.5f + Scale * (Math.Max(limb, body) + round)));
                            for (int i = 0; i < 3; i++)
                            {
                                float baseColor = sample[i] * (1 - shade * (.49f - .135f * i));
                                float color = roll * pixel[i] + baseColor * (coverage - a * roll);
                                pixel[i] = (byte)(color * (1 - contact * (.36f - .085f * i)));
                            }
                            pixel[3] = (byte)(coverage * 255);
                        }
                    }
                }
                finally { layer.UnlockBits(dst); }
            }
            finally { torso.UnlockBits(src); }
        }

        // Along the inside of an extended elbow both segments represent the
        // same skin. Match their lighting without changing either silhouette.
        // When folded, the forearm is in front and keeps its own shading.
        private unsafe void JoinElbow(BitmapData lower, ArmPose arm, PointF axis)
        {
            PointF direction = TypingRig.Unit(TypingRig.Subtract(arm.Wrist, arm.Elbow));
            float straight = Ease((axis.X * direction.X + axis.Y * direction.Y + .55f) / 1.15f);
            if (straight <= 0) return;
            float cx = (arm.Elbow.X - X) * Scale, cy = (arm.Elbow.Y - Y) * Scale;
            const int radius = 29 * Scale;
            var region = new Rectangle((int)cx - radius, (int)cy - radius, radius * 2, radius * 2);
            region.Intersect(new Rectangle(Point.Empty, layer.Size));
            if (region.IsEmpty) return;
            var upper = layer.LockBits(region, ImageLockMode.ReadOnly, layer.PixelFormat);
            try
            {
                for (int y = 0; y < region.Height; ++y)
                {
                    byte* src = (byte*)upper.Scan0 + y * upper.Stride;
                    byte* dst = (byte*)lower.Scan0 + (y + region.Y) * lower.Stride + region.X * 4;
                    float dy = (y + region.Y + .5f - cy) / Scale;
                    for (int x = 0; x < region.Width; ++x, src += 4, dst += 4)
                    {
                        if (src[3] != 255 || dst[3] == 0) continue;
                        float dx = (x + region.X + .5f - cx) / Scale;
                        float along = dx * axis.X + dy * axis.Y;
                        float across = Math.Abs(dy * axis.X - dx * axis.Y);
                        // End the colour match inside both edges, before
                        // either the upper silhouette or the sample box ends.
                        float extent = Math.Max(Math.Abs(dx), Math.Abs(dy));
                        float weight = straight * Ease((4 - along) / 22) * Ease((24 - across) / 9)
                            * Ease((28 - extent) / 9);
                        for (int i = 0; i < 3; ++i)
                            dst[i] = (byte)(dst[i] + (src[i] * (dst[3] / 255f) - dst[i]) * weight);
                    }
                }
            }
            finally { layer.UnlockBits(upper); }
        }

        internal void DrawSigmaForearm(Graphics g, ArmPose arm, SigmaHand hand)
        {
            if (!cachedLower || !SameArm(lastLower, arm))
            {
                using (var paint = Graphics.FromImage(forearmLayer)) paint.Clear(Color.Transparent);
                var data = forearmLayer.LockBits(new Rectangle(Point.Empty, forearmLayer.Size), ImageLockMode.ReadWrite, forearmLayer.PixelFormat);
                try
                {
                    PointF axis = TypingRig.Unit(TypingRig.Subtract(arm.Elbow, arm.Shoulder));
                    Segment(data, arm.Elbow, arm.Wrist, 24, 17, false, true, axis);
                    if (cachedUpper && SameArm(lastUpper, arm)) JoinElbow(data, arm, axis);
                }
                finally { forearmLayer.UnlockBits(data); }
                lastLower = arm;
                cachedLower = true;
            }
            Composite(g, forearmLayer, arm, true);
            hand.Draw(g, arm);
        }

        internal void DrawForearm(Graphics g, CharacterArtwork art, Appearance look, TapMotion tap, bool glasses, TypingPose body, bool typing)
        {
            float reach;
            cachedUpper = false;
            ArmPose arm = Resolve(look, tap, glasses, body, typing, out reach);
            bool strong = look == Appearance.Sigma;
            using (var paint = Graphics.FromImage(layer))
            {
                paint.Clear(Color.Transparent);
                if (tap.Hand == TapGesture.RubEye && tap.Lift > .76f)
                {
                    float x = (arm.Wrist.X - X - 16) * Scale;
                    float y = (arm.Wrist.Y - Y - 10) * Scale;
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(x - 47, y - 49, 94, 114);
                        using (var shadow = new PathGradientBrush(path))
                        {
                            shadow.CenterColor = Color.FromArgb((int)(92 * (tap.Lift - .76f) / .24f), 48, 24, 20);
                            shadow.SurroundColors = new[] { Color.Transparent };
                            paint.FillPath(shadow, path);
                        }
                    }
                }
            }
            var data = layer.LockBits(new Rectangle(0, 0, layer.Width, layer.Height), ImageLockMode.ReadWrite, layer.PixelFormat);
            try
            {
                Segment(data, arm.Elbow, arm.Wrist, strong ? 30 : 27, strong ? 18 : 16, false, strong, TypingRig.Unit(TypingRig.Subtract(arm.Elbow, arm.Shoulder)));
            }
            finally { layer.UnlockBits(data); }
            using (var paint = Graphics.FromImage(layer))
            {
                paint.ScaleTransform(Scale, Scale);
                paint.TranslateTransform(-X, -Y);
                paint.InterpolationMode = InterpolationMode.HighQualityBilinear;
                paint.TranslateTransform(arm.Wrist.X, arm.Wrist.Y);
                if (tap.Hand != TapGesture.Wave)
                {
                    float scale = 1 + (strong ? .45f : .34f) * (1 - reach);
                    paint.ScaleTransform(scale, scale);
                    paint.TranslateTransform(-arm.Wrist.X, -arm.Wrist.Y);
                    art.DrawPaw(paint, arm, false, look == Appearance.Devil);
                }
                else
                {
                    float angle = (float)(Math.Atan2(arm.Fingers.Y - arm.Wrist.Y, arm.Fingers.X - arm.Wrist.X) * 180 / Math.PI);
                    paint.RotateTransform(angle + 90);
                    // Close the waving palm around its wrist as the hand
                    // returns to the keyboard, without a mid-flight swap.
                    float open = Ease(tap.Lift / .78f);
                    float width = .80f - .15f * reach;
                    float length = .59f - .15f * reach;
                    paint.ScaleTransform(-(width + (1 - width) * open), length + (1 - length) * open);
                    paint.DrawImage(palm, new RectangleF(-36, -58, 72, 72));
                }
            }
            if (look != Appearance.Original && !strong) AppearanceArtwork.TintSkin(layer, look);
            Composite(g, layer, arm, true, 70);
        }

        private static void Composite(Graphics g, Bitmap layer, ArmPose arm, bool lower, int margin = 44)
        {
            // The scene is already supersampled. Limit the transformed blit
            // to the moving limb, without filtering the full empty canvas.
            PointF tip = lower ? arm.Wrist : arm.Shoulder;
            int x0 = Math.Max(X, (int)Math.Min(arm.Elbow.X, tip.X) - margin);
            int y0 = Math.Max(Y, (int)Math.Min(arm.Elbow.Y, tip.Y) - margin);
            int x1 = Math.Min(X + Width, (int)Math.Max(arm.Elbow.X, tip.X) + margin);
            int y1 = Math.Min(Y + Height, (int)Math.Max(arm.Elbow.Y, tip.Y) + margin);
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(layer, Rectangle.FromLTRB(x0, y0, x1, y1), (x0 - X) * Scale, (y0 - Y) * Scale,
                (x1 - x0) * Scale, (y1 - y0) * Scale, GraphicsUnit.Pixel);
            g.Restore(state);
        }

        // Shade a rounded, tapered limb in the light of the front portrait.
        // Work only inside each segment's bounds, including its soft shoulder.
        private static unsafe void Segment(BitmapData data, PointF start, PointF end, float r0, float r1, bool upper, bool strong, PointF upperAxis, float flex = 0)
        {
            float dx = end.X - start.X, dy = end.Y - start.Y;
            float inverse = 1 / Math.Max(1, dx * dx + dy * dy);
            float raised = upper ? Saturate(-dy * .033f) : Saturate(-upperAxis.Y * 1.35f);
            // Include the muscle belly in the raster bounds, even for a
            // horizontal arm. Otherwise its outside edge gets a flat spot.
            if (strong) flex = upper ? 6 : 5;
            float invLength = (float)Math.Sqrt(inverse);
            int left = Math.Max(0, (int)((Math.Min(start.X, end.X) - r0 - flex - X - 1) * Scale));
            int right = Math.Min(data.Width, (int)((Math.Max(start.X, end.X) + r0 + flex - X + 1) * Scale));
            int top = Math.Max(0, (int)((Math.Min(start.Y, end.Y) - r0 - flex - Y - 1) * Scale));
            int bottom = Math.Min(data.Height, (int)((Math.Max(start.Y, end.Y) + r0 + flex - Y + 1) * Scale));
            for (int y = top; y < bottom; ++y)
            {
                byte* line = (byte*)data.Scan0 + data.Stride * y;
                float py = (y + .5f) / Scale + Y - start.Y;
                for (int x = left; x < right; ++x)
                {
                    float px = (x + .5f) / Scale + X - start.X;
                    float t = Saturate((px * dx + py * dy) * inverse);
                    float radius = r0 + (r1 - r0) * t * t * (3 - 2 * t);
                    radius += strong && upper ? UpperContour(t) : 4 * t * (1 - t) * flex;
                    float u = (px - dx * t) / radius, v = (py - dy * t) / radius;
                    float d = u * u + v * v;
                    if (d >= 1) continue;
                    float alpha = Saturate((1 - d) * radius * .85f);
                    // A single pixel of edge coverage. Model volume with light,
                    // not by letting the garment or the desktop show through.
                    // Ease the forearm normal into the upper arm at the elbow.
                    // This keeps the outside continuous without drawing a ball joint.
                    float join = 0;
                    if (!upper && t < .46f)
                    {
                        float along = Math.Min(0, upperAxis.X * u + upperAxis.Y * v);
                        join = 1 - t / .46f;
                        join *= join * Saturate(-along * 1.65f);
                        join *= 1 - .24f * raised;
                        u -= upperAxis.X * along * join;
                        v -= upperAxis.Y * along * join;
                    }
                    float z = (float)Math.Sqrt(Math.Max(0, 1 - u*u - v*v));
                    float light = Saturate(.18f + .75f * z - .15f * u - .37f * v);
                    // The inner upper arm is shaded by the chest and the bent forearm.
                    float shade = upper ? .91f + .09f * t : 1 - .04f * join;
                    if (upper) shade -= raised * (.085f + .21f * Saturate(-u - .12f)) * (1 - t*t);
                    else shade -= raised * .08f * join;
                    if (strong)
                    {
                        float cross = (u * dy - v * dx) * invLength;
                        float ridge = Ease(1 - Math.Abs(cross - .40f + .42f * t) * 3.8f);
                        float curve = 4 * t * (1 - t);
                        light = Saturate(light - curve * ridge * (upper ? .115f : .14f));
                        if (upper)
                        {
                            float crease = Ease(1 - Math.Abs(t - .38f + .15f * cross) * 6.6f) * Ease(-cross + .35f);
                            float along = (t - .62f) * 3.45f;
                            float side = 1.45f * (cross + .28f);
                            float bicep = Saturate(1 - along * along - side * side);
                            // A curved fold under the deltoid and a second, narrower
                            // outer highlight move in the arm's own coordinate system.
                            float foldLine = t - .43f + .13f * cross - .18f * cross * cross;
                            float fold = Ease(1 - Math.Abs(foldLine) * 7) * Ease((.58f - cross) * 1.6f);
                            float outer = Saturate(1 - 13 * (t - .54f) * (t - .54f)
                                - 7 * (cross - .52f) * (cross - .52f));
                            shade *= 1 - .15f * Ease((t - .65f) / .29f) - .055f * crease - .09f * fold;
                            light = Saturate(light + .27f * bicep + .16f * outer
                                - .085f * curve * (1 - bicep) - .09f * fold);
                        }
                        else
                        {
                            float furrow = cross - .16f + .46f * t - .18f * curve;
                            light = Saturate(light + curve * (.095f * Ease(1 - Math.Abs(furrow + .34f) * 3)
                                - .12f * Ease(1 - Math.Abs(furrow) * 5)));
                            shade *= 1 - .20f * (1 - z) - .06f * (1 - t);
                        }
                    }
                    float r = (157 + 98 * light) * shade;
                    float green = (82 + (strong ? 122 : 134) * light) * shade;
                    float b = (23 + (strong ? 58 : 91) * light) * shade;
                    if (strong && !upper)
                    {
                        float blend = Ease(1 - TypingRig.Length(new PointF(px-dx, py-dy)) / 22);
                        r += (70 + 97 * light - r) * blend;
                        green += (49 + 96 * light - green) * blend;
                        b += (30 + 77 * light - b) * blend;
                    }
                    else if (!upper && t > .74f)
                    {
                        float wrist = Saturate((t - .74f) * 2.7f);
                        r += (97 + 85 * light - r) * wrist;
                        green += (72 + 80 * light - green) * wrist;
                        b += (44 + 56 * light - b) * wrist;
                    }
                    byte* p = line + x * 4;
                    p[0] = (byte)(p[0] + (b - p[0]) * alpha);
                    p[1] = (byte)(p[1] + (green - p[1]) * alpha);
                    p[2] = (byte)(p[2] + (r - p[2]) * alpha);
                    p[3] = (byte)(p[3] + (255 - p[3]) * alpha);
                }
            }
        }

        // A smooth union keeps the base of each finger continuous with the
        // palm. Bake the lit surface once, then turn the hand at the wrist.
        private static float Finger(float skin, float x, float y, float x0, float y0,
            float x1, float y1, float radius)
        {
            float dx = x1 - x0, dy = y1 - y0;
            float t = Saturate(((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy));
            x -= x0 + dx * t;
            y -= y0 + dy * t;
            float finger = (float)Math.Sqrt(x * x + y * y) - radius - 1.4f * (1 - t);
            float h = Saturate(1 - Math.Abs(skin - finger) / 6);
            return Math.Min(skin, finger) - 1.5f * h * h;
        }

        private static float PalmHeight(float x, float y)
        {
            float v = (y + 12) * .88f;
            float d = (float)Math.Sqrt(x * x + v * v) - 17;
            d = Finger(d, x, y, -10, -14, -26, -26, 6.2f);
            d = Finger(d, x, y, -10, -22, -15, -44, 5.6f);
            d = Finger(d, x, y, 0, -23, .5f, -49, 5.8f);
            d = Finger(d, x, y, 11, -18, 17, -40, 5.5f);
            return (float)Math.Sqrt(Math.Max(0, -d * 9));
        }

        private static Bitmap OpenPalm()
        {
            const int size = 216;
            var result = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            var height = new float[size, size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    height[y, x] = PalmHeight(x / 3f - 36, y / 3f - 58);
            for (int y = 1; y < size - 1; y++)
                for (int x = 1; x < size - 1; x++)
                {
                    float z = height[y, x];
                    if (z == 0) continue;
                    float dx = 1.5f * (height[y, x + 1] - height[y, x - 1]);
                    float dy = 1.5f * (height[y + 1, x] - height[y - 1, x]);
                    float light = (.78f + .35f * dx + .31f * dy) / (float)Math.Sqrt(1 + dx * dx + dy * dy);
                    float tone = Saturate(.15f + .69f * light + .014f * z);
                    result.SetPixel(x, y, Color.FromArgb((int)(78 + 110 * tone), (int)(57 + 103 * tone), (int)(38 + 79 * tone)));
                }
            return result;
        }

        public void Dispose() { layer.Dispose(); forearmLayer.Dispose(); palm.Dispose(); }
    }
}

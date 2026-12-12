using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace NaiwaDesktop
{
    internal enum CharacterVariant
    {
        Original, Hold, ThinkRise, Think, Early, OopsRise, Oops, Sleep,
        Devil,
        Pink, Angel, Laugh, Sigma,
        Count
    }

    internal sealed class CharacterArtwork : IDisposable
    {
        private const string CharacterResource = "Naiwa.Front.png";
        private const int Width = 1018, Height = 1545;
        internal const int PoseCount = 4;
        internal static readonly Size AtlasSize = new Size(Width, Height);
        internal static readonly RectangleF Stage = new RectangleF(141, 3, 340, 516);
        private readonly Bitmap[] scaled = new Bitmap[(int)CharacterVariant.Count];
        private Size scaledSize;
        private readonly Bitmap[] identities = new Bitmap[(int)CharacterVariant.Count];
        private readonly Bitmap armPlate, devilArmPlate, pinkArmPlate, angelArmPlate, sigmaArmPlate;
        private readonly byte[] leftAlpha, rightAlpha, sigmaLeftAlpha, sigmaRightAlpha;
        internal readonly SigmaHand RightPaw;
        private readonly Bitmap paw, devilPaw, devilHorns;
        private readonly MouseArmArtwork mouseArm, sigmaLeftArm;
        private static readonly Point[] EyeCenters = { new Point(399, 203), new Point(614, 203) };
        internal static readonly Point[] PinkEyes = { new Point(400, 200), new Point(614, 200) };
        internal static readonly Point[] SigmaEyes = { new Point(421, 220), new Point(588, 220) };
        private static readonly Size[] SigmaIrises = { new Size(37, 35), new Size(37, 35) };
        private static readonly Size[] SigmaPupils = { new Size(17, 17), new Size(17, 17) };
        internal static readonly Point SigmaMouth = new Point(508, 314);
        internal static readonly Point[] AngelEyes = { new Point(400, 198), new Point(613, 198) };
        private readonly PortraitFace classicFace, pinkFace, angelFace, sigmaFace;
        private static readonly Rectangle PawBox = new Rectangle(690, 747, 159, 167);
        private static readonly PointF PawWrist = new PointF(813, 794);
        private static readonly PointF PawTip = new PointF(768, 892);

        internal static PointF StagePoint(float x, float y)
        {
            return new PointF(Stage.Left + Stage.Width * x / Width, Stage.Top + Stage.Height * y / Height);
        }

        internal CharacterArtwork()
        {
            identities[(int)CharacterVariant.Original] = Load(CharacterResource, true);
            var pink = Load("Naiwa.Pink.png", false, false);
            identities[(int)CharacterVariant.Pink] = pink;
            var angel = Load("Naiwa.WhiteAngel.png", false, false, true);
            identities[(int)CharacterVariant.Angel] = angel;
            var sigma = Load("Naiwa.Sigma.png", false, false);
            sigmaArmPlate = Load("Naiwa.SigmaPlate.png", true, false);
            using (Stream head = Assembly.GetExecutingAssembly().GetManifestResourceStream("Naiwa.SigmaFace.png"))
            using (var painted = new Bitmap(head))
            {
                ApplySigmaHead(sigma, painted);
                ApplySigmaHead(sigmaArmPlate, painted);
            }
            identities[(int)CharacterVariant.Sigma] = sigma;
            using (Bitmap asleep = Load("Naiwa.FrontSleep.png", true))
            {
                classicFace = new PortraitFace(identities[(int)CharacterVariant.Original], asleep, EyeCenters);
                pinkFace = new PortraitFace(pink, asleep, PinkEyes, EyeCenters);
                angelFace = new PortraitFace(angel, asleep, AngelEyes, EyeCenters);
                identities[(int)CharacterVariant.Sleep] = asleep.Clone(new Rectangle(0, 0, Width, Height), asleep.PixelFormat);
            }
            sigmaFace = new PortraitFace(sigma, null, SigmaEyes, null, SigmaIrises, SigmaPupils);
            armPlate = Load("Naiwa.FrontPlate.png");
            devilArmPlate = armPlate.Clone(new Rectangle(0, 0, Width, Height), armPlate.PixelFormat);
            AppearanceArtwork.TintSkin(devilArmPlate, Appearance.Devil);
            pinkArmPlate = armPlate.Clone(new Rectangle(0, 0, Width, Height), armPlate.PixelFormat);
            AppearanceArtwork.TintSkin(pinkArmPlate, Appearance.Pink);
            angelArmPlate = armPlate.Clone(new Rectangle(0, 0, Width, Height), armPlate.PixelFormat);
            AppearanceArtwork.TintSkin(angelArmPlate, Appearance.Angel);
            using (var arm = new GraphicsPath())
            {
                const int shoulderTop = 425;
                arm.AddRectangle(new Rectangle(0, shoulderTop, Width / 2 + 10, Height - shoulderTop));
                sigmaLeftAlpha = Mask(arm);
                arm.Reset();
                arm.AddRectangle(new Rectangle(Width / 2 - 10, shoulderTop, Width / 2 + 10, Height - shoulderTop));
                sigmaRightAlpha = Mask(arm);
            }
            sigmaLeftArm = new MouseArmArtwork(sigma, true);
            RightPaw = new SigmaHand(sigma);
            identities[(int)CharacterVariant.Devil] = Load("Naiwa.DevilGenerated.png", false, false);
            devilHorns = ForegroundHorns(identities[(int)CharacterVariant.Devil]);
            identities[(int)CharacterVariant.Hold] = Load("Naiwa.HoldGenerated.png", false, true);
            identities[(int)CharacterVariant.Think] = Load("Naiwa.Think.png", false, true);
            identities[(int)CharacterVariant.ThinkRise] = Load("Naiwa.ThinkRise.png", false, true);
            identities[(int)CharacterVariant.Early] = Load("Naiwa.Early.png", false, true);
            identities[(int)CharacterVariant.Oops] = Load("Naiwa.Oops.png", false, true);
            identities[(int)CharacterVariant.OopsRise] = Load("Naiwa.OopsRise.png", false, true);
            identities[(int)CharacterVariant.Laugh] = Load("Naiwa.SharedLaugh.png", false, false);
            using (Bitmap grip = Load("Naiwa.FrontMouse.png"))
            using (var left = new GraphicsPath())
            using (var right = new GraphicsPath())
            {
                // Replace only the pixels under a moving arm. The face, torso
                // outline and opposite arm remain sourced from the front-view PNG.
                Point[] outline = { new Point(0, 513), new Point(227, 477), new Point(303, 525),
                    new Point(319, 646), new Point(351, 780), new Point(360, 916),
                    new Point(292, 974), new Point(0, 944) };
                left.AddPolygon(outline);
                right.AddPolygon(Array.ConvertAll(outline, point => new Point(Width - point.X, point.Y)));
                leftAlpha = Mask(left);
                rightAlpha = Mask(right);
                mouseArm = new MouseArmArtwork(grip);
            }

            using (var path = new GraphicsPath())
            {
                path.AddBezier(696, 821, 699, 801, 718, 783, 745, 776);
                path.AddBezier(745, 776, 767, 772, 783, 762, 803, 763);
                path.AddBezier(803, 763, 826, 775, 843, 802, 840, 824);
                path.AddBezier(840, 824, 835, 847, 817, 876, 792, 898);
                path.AddBezier(792, 898, 777, 910, 764, 904, 764, 892);
                path.AddBezier(764, 892, 749, 898, 733, 885, 738, 873);
                path.AddBezier(738, 873, 723, 879, 709, 865, 715, 850);
                path.AddBezier(715, 850, 703, 845, 693, 839, 696, 821);
                path.CloseFigure();
                paw = CutPaw(identities[(int)CharacterVariant.Original], path);
                path.Reset();
                path.AddBezier(697, 818, 700, 797, 729, 777, 763, 769);
                path.AddBezier(763, 769, 786, 757, 837, 796, 841, 838);
                path.AddBezier(841, 838, 831, 861, 797, 905, 780, 905);
                path.AddBezier(780, 905, 769, 907, 765, 899, 766, 890);
                path.AddBezier(766, 890, 750, 898, 735, 887, 739, 870);
                path.AddBezier(739, 870, 718, 880, 704, 862, 718, 838);
                path.AddBezier(718, 838, 704, 841, 694, 832, 697, 818);
                path.CloseFigure();
                devilPaw = CutPaw(identities[(int)CharacterVariant.Devil], path);
            }
        }

        private static Bitmap CutPaw(Bitmap portrait, GraphicsPath path)
        {
            var cutout = new Bitmap(PawBox.Width, PawBox.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(cutout))
            using (var texture = new TextureBrush(portrait))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(-PawBox.X, -PawBox.Y);
                g.FillPath(texture, path);
            }
            return cutout;
        }

        internal static CharacterVariant RestPose(Appearance look)
        {
            switch (look)
            {
                case Appearance.Devil: return CharacterVariant.Devil;
                case Appearance.Pink: return CharacterVariant.Pink;
                case Appearance.Angel: return CharacterVariant.Angel;
                case Appearance.Sigma: return CharacterVariant.Sigma;
                default: return CharacterVariant.Original;
            }
        }

        internal void ResizeArms(float scale)
        {
            mouseArm.Resize(scale);
            sigmaLeftArm.Resize(scale);
        }

        internal Bitmap[,] PrepareFrames(Appearance look, Size size)
        {
            Bitmap plate = armPlate;
            if (look == Appearance.Devil) plate = devilArmPlate;
            if (look == Appearance.Pink) plate = pinkArmPlate;
            if (look == Appearance.Angel) plate = angelArmPlate;
            if (look == Appearance.Sigma) plate = sigmaArmPlate;
            if (size != scaledSize)
            {
                ClearScaled();
                scaledSize = size;
            }

            var frames = new Bitmap[(int)CharacterVariant.Count, PoseCount];
            try
            {
                CharacterVariant rest = RestPose(look);
                Bitmap neutral = Scaled(rest);
                bool muscular = look == Appearance.Sigma;
                byte[] left = muscular ? sigmaLeftAlpha : leftAlpha;
                byte[] right = muscular ? sigmaRightAlpha : rightAlpha;
                using (Bitmap underArm = ScaleBody(plate, size))
                {
                    for (int i = 0; i < (int)CharacterVariant.Count; i++)
                    {
                        CharacterVariant variant = (CharacterVariant)i;
                        if (variant != rest && (muscular || look == Appearance.Devil || !IsReaction(variant))) continue;
                        Bitmap source = Scaled(variant);
                        Bitmap portrait = variant == rest ? (Bitmap)source.Clone() :
                            RetargetReaction(source, neutral, variant, look);
                        frames[i, 0] = portrait;
                        for (int pose = 1; pose < PoseCount; pose++)
                        {
                            if (PoseFor(variant, pose, look) != pose) continue;
                            frames[i, pose] = RevealUnderArm(portrait, underArm, pose == 2 ? right : left,
                                pose == 3 ? right : null);
                        }
                    }
                }
                return frames;
            }
            catch
            {
                foreach (Bitmap frame in frames) if (frame != null) frame.Dispose();
                throw;
            }
        }

        // Filter each source once per DPI, before applying materials or exchanging arms.
        private Bitmap Scaled(CharacterVariant variant)
        {
            int i = (int)variant;
            if (scaled[i] == null) scaled[i] = ScaleBody(identities[i], scaledSize);
            return scaled[i];
        }

        private void ClearScaled()
        {
            foreach (Bitmap bitmap in scaled) if (bitmap != null) bitmap.Dispose();
            Array.Clear(scaled, 0, scaled.Length);
        }

        private static Bitmap ScaleBody(Bitmap source, Size size)
        {
            var body = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(body))
            using (var edges = new ImageAttributes())
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source, new Rectangle(Point.Empty, size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, edges);
            }
            return body;
        }

        private static bool IsReaction(CharacterVariant pose)
        {
            return pose >= CharacterVariant.Hold && pose <= CharacterVariant.Sleep || pose == CharacterVariant.Laugh;
        }

        private static Bitmap RetargetReaction(Bitmap source, Bitmap neutral, CharacterVariant pose, Appearance look)
        {
            bool quietHands = pose == CharacterVariant.Hold ||
                pose == CharacterVariant.Early || pose == CharacterVariant.Sleep;
            bool paintedPink = pose == CharacterVariant.Laugh;
            if (paintedPink ? look == Appearance.Pink : look == Appearance.Original)
                return PortraitMaterial.Match(source, neutral, look, quietHands);

            using (Bitmap shifted = source.Clone(new Rectangle(Point.Empty, source.Size), source.PixelFormat))
            {
                if (paintedPink) PortraitMaterial.PinkToGold(shifted, pose == CharacterVariant.Laugh);
                if (look != Appearance.Original) AppearanceArtwork.TintSkin(shifted, look);
                return PortraitMaterial.Match(shifted, neutral, look, quietHands);
            }
        }

        internal static PointF GazeOrigin { get { return StagePoint(506.5f, 203); } }

        internal void VerifySigmaFace(Bitmap[,] frames)
        {
            Bitmap neutral = frames[(int)CharacterVariant.Sigma, 0];
            foreach (Point eye in SigmaEyes)
            {
                Color pupil = neutral.GetPixel(eye.X * neutral.Width / Width, eye.Y * neutral.Height / Height);
                if (pupil.A < 240 || pupil.R > 75) throw new InvalidOperationException("A NaiGema pupil is misaligned.");
            }
            int x = SigmaMouth.X * neutral.Width / Width, y = SigmaMouth.Y * neutral.Height / Height;
            Color mouth = neutral.GetPixel(x, y);
            for (int pose = 1; pose < PoseCount; pose++)
                if (mouth != frames[(int)CharacterVariant.Sigma, pose].GetPixel(x, y))
                    throw new InvalidOperationException("NaiGema's moving arm changed its face.");
        }

        private static unsafe void ApplySigmaHead(Bitmap body, Bitmap head)
        {
            const int neckBlendStart = 384, neckBlendEnd = 426;
            var area = new Rectangle(0, 0, body.Width, head.Height);
            using (var normalized = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(normalized))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(head, area, 0, 0, head.Width, head.Height, GraphicsUnit.Pixel);
                }
                BitmapData target = body.LockBits(area, ImageLockMode.ReadWrite, body.PixelFormat);
                try
                {
                    BitmapData skin = normalized.LockBits(area, ImageLockMode.ReadOnly, normalized.PixelFormat);
                    try
                    {
                        for (int y = 0; y < area.Height; y++)
                        {
                            byte* to = (byte*)target.Scan0 + y * target.Stride;
                            byte* from = (byte*)skin.Scan0 + y * skin.Stride;
                            // Feather the new neck into the torso before the shoulder artwork begins.
                            float t = Math.Max(0, Math.Min(1, (neckBlendEnd - y) / (float)(neckBlendEnd - neckBlendStart)));
                            int weight = (int)(255 * t * t * (3 - 2 * t));
                            for (int x = 0; x < area.Width; x++, to += 4, from += 4)
                            {
                                if (weight == 255) *(uint*)to = from[3] >= 30 ? *(uint*)from : 0;
                                else for (int c = 0; c < 4; c++)
                                    to[c] = (byte)((to[c] * (255 - weight) + (from[3] >= 30 ? from[c] * weight : 0)) / 255);
                            }
                        }
                    }
                    finally { normalized.UnlockBits(skin); }
                }
                finally { body.UnlockBits(target); }
            }
        }

        internal static int PoseFor(CharacterVariant variant, int pose, Appearance look)
        {
            if (look == Appearance.Sigma) return pose;
            switch (variant)
            {
                case CharacterVariant.Oops:
                case CharacterVariant.OopsRise:
                case CharacterVariant.Laugh: return 0;
                case CharacterVariant.ThinkRise:
                case CharacterVariant.Think:
                case CharacterVariant.Early:
                case CharacterVariant.Sleep: return pose & 1;
                default: return pose;
            }
        }

        internal void DrawMouseArm(Graphics g, TypingPose body, PointF contact)
        {
            mouseArm.Draw(g, body, contact);
        }

        internal void DrawSigmaLeft(Graphics g, ArmPose arm)
        {
            sigmaLeftArm.DrawMuscular(g, arm);
        }

        internal void DrawExpression(Graphics g, PointF gaze, float closure, Appearance look)
        {
            PortraitFace face = classicFace;
            if (look == Appearance.Pink) face = pinkFace;
            if (look == Appearance.Angel) face = angelFace;
            if (look == Appearance.Sigma) face = sigmaFace;
            face.Draw(g, gaze, closure);
        }

        // Keep the original horns in front of the brim. Only the two tips and
        // their rounded bases need a second pass, even while a sleep cap fades in.
        private static readonly Rectangle HornBox = new Rectangle(255, 0, 508, 200);

        private static Bitmap ForegroundHorns(Bitmap portrait)
        {
            var horns = new Bitmap(HornBox.Width, HornBox.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(horns))
            using (var mask = new GraphicsPath())
            {
                mask.AddBezier(0, 0, 113, 0, 105, 81, 109, 119);
                mask.AddBezier(109, 119, 103, 148, 80, 184, 59, 192);
                mask.AddLine(59, 192, 0, 192);
                mask.CloseFigure();
                using (var mirrored = (GraphicsPath)mask.Clone())
                using (var flip = new Matrix(-1, 0, 0, 1, 504, 0))
                {
                    mirrored.Transform(flip);
                    mask.AddPath(mirrored, false);
                }
                using (var brush = new TextureBrush(portrait, HornBox))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.FillPath(brush, mask);
                }
            }
            return horns;
        }

        internal void DrawHorns(Graphics g, float opacity)
        {
            PointF a = StagePoint(HornBox.Left, HornBox.Top), b = StagePoint(HornBox.Right, HornBox.Bottom);
            DrawFaded(g, devilHorns, RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y), opacity);
        }

        internal static void DrawFaded(Graphics g, Bitmap layer, RectangleF target, float opacity)
        {
            if (opacity >= 1) { g.DrawImage(layer, target); return; }
            using (var tint = new ImageAttributes())
            {
                tint.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                g.DrawImage(layer, new[] { target.Location, new PointF(target.Right, target.Top),
                    new PointF(target.Left, target.Bottom) }, new RectangleF(PointF.Empty, layer.Size), GraphicsUnit.Pixel, tint);
            }
        }

        internal static void ExportCharacter(string path)
        {
            using (Bitmap source = Load(CharacterResource, true)) source.Save(path, ImageFormat.Png);
        }

        internal void DrawPaw(Graphics g, ArmPose pose, bool mirror, bool devil = false)
        {
            GraphicsState saved = g.Save();
            g.TranslateTransform(pose.Wrist.X, pose.Wrist.Y);
            g.RotateTransform((float)(-Math.Atan2(pose.Fingers.X - pose.Wrist.X,
                pose.Fingers.Y - pose.Wrist.Y) * 180 / Math.PI));
            PointF forward = TypingRig.Unit(TypingRig.Subtract(PawTip, PawWrist));
            float scale = TypingRig.Palm / TypingRig.Length(TypingRig.Subtract(PawTip, PawWrist));
            g.DrawImage(devil ? devilPaw : paw, new[] {
                PawProjection(new PointF(PawBox.Left, PawBox.Top), forward, scale, mirror),
                PawProjection(new PointF(PawBox.Right, PawBox.Top), forward, scale, mirror),
                PawProjection(new PointF(PawBox.Left, PawBox.Bottom), forward, scale, mirror)
            });
            g.Restore(saved);
        }

        private static PointF PawProjection(PointF point, PointF forward, float scale, bool mirror)
        {
            PointF distance = TypingRig.Subtract(point, PawWrist);
            float x = (distance.X * forward.Y - distance.Y * forward.X) * scale;
            float y = (distance.X * forward.X + distance.Y * forward.Y) * scale;
            return new PointF(mirror ? -x : x, y);
        }

        private static unsafe Bitmap Load(string resource, bool fitCanvas = false, bool calibrate = true, bool neutralEdges = false)
        {
            using (Stream bytes = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using (Image source = Image.FromStream(bytes))
            {
                bool nativeSize = source.Width == Width && source.Height == Height;
                if (!nativeSize && !fitCanvas)
                    throw new InvalidDataException("奶娃动画图层的尺寸不一致。");
                var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.InterpolationMode = nativeSize ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, new Rectangle(0, 0, Width, Height),
                        0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
                }
                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadWrite, bitmap.PixelFormat);
                try
                {
                    for (int y = 0; y < Height; y++)
                    {
                        byte* row = (byte*)data.Scan0 + y * data.Stride;
                        for (int x = 0; x < Width; x++)
                        {
                            byte* pixel = row + x * 4;
                            // Clean the transparent matte's faint flecks and pale fringe
                            // at arm boundaries for the desktop's transparent window.
                            if (pixel[3] < 30 || (!neutralEdges && pixel[3] < 240 && pixel[0] > pixel[2] * .90f))
                                *(uint*)pixel = 0;
                        }
                    }
                }
                finally { bitmap.UnlockBits(data); }
                if (calibrate) CharacterPalette.MatchStandingTexture(bitmap);
                return bitmap;
            }
        }

        private static unsafe byte[] Mask(GraphicsPath path)
        {
            using (var image = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(image)) g.FillPath(Brushes.White, path);
                BitmapData data = image.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, image.PixelFormat);
                try
                {
                    byte[] horizontal = new byte[Width * Height];
                    const int radius = 17, window = radius * 2 + 1;
                    for (int y = 0; y < Height; y++)
                    {
                        byte* row = (byte*)data.Scan0 + y * data.Stride;
                        int sum = 0;
                        for (int x = 0; x < radius; x++) sum += row[x * 4 + 3];
                        for (int x = 0; x < Width; x++)
                        {
                            if (x + radius < Width) sum += row[(x + radius) * 4 + 3];
                            if (x > radius) sum -= row[(x - radius - 1) * 4 + 3];
                            horizontal[y * Width + x] = (byte)(sum / window);
                        }
                    }
                    byte[] blurred = new byte[Width * Height];
                    for (int x = 0; x < Width; x++)
                    {
                        int sum = 0;
                        for (int y = 0; y < radius; y++) sum += horizontal[y * Width + x];
                        for (int y = 0; y < Height; y++)
                        {
                            if (y + radius < Height) sum += horizontal[(y + radius) * Width + x];
                            if (y > radius) sum -= horizontal[(y - radius - 1) * Width + x];
                            blurred[y * Width + x] = (byte)(sum / window);
                        }
                    }
                    return blurred;
                }
                finally { image.UnlockBits(data); }
            }
        }

        private static unsafe Bitmap RevealUnderArm(Bitmap original, Bitmap plate, byte[] firstMask, byte[] secondMask)
        {
            Rectangle area = new Rectangle(Point.Empty, original.Size);
            Bitmap composed = original.Clone(area, original.PixelFormat);
            BitmapData target = composed.LockBits(area, ImageLockMode.ReadWrite, composed.PixelFormat);
            BitmapData source = plate.LockBits(area, ImageLockMode.ReadOnly, plate.PixelFormat);
            try
            {
                for (int y = 0; y < area.Height; y++)
                {
                    int maskRow = (int)((y + .5f) * Height / area.Height) * Width;
                    byte* result = (byte*)target.Scan0 + y * target.Stride;
                    byte* clean = (byte*)source.Scan0 + y * source.Stride;
                    for (int x = 0; x < area.Width; x++)
                    {
                        int i = maskRow + (int)((x + .5f) * Width / area.Width);
                        int alpha = secondMask == null ? firstMask[i] : Math.Max(firstMask[i], secondMask[i]);
                        if (alpha == 0) continue;
                        int p = x * 4;
                        for (int c = 0; c < 4; c++)
                            result[p + c] = (byte)((result[p + c] * (255 - alpha) + clean[p + c] * alpha + 127) / 255);
                    }
                }
            }
            finally { composed.UnlockBits(target); plate.UnlockBits(source); }
            return composed;
        }

        public void Dispose()
        {
            ClearScaled();
            foreach (Bitmap identity in identities) if (identity != null) identity.Dispose();
            armPlate.Dispose();
            devilArmPlate.Dispose();
            pinkArmPlate.Dispose();
            angelArmPlate.Dispose();
            sigmaArmPlate.Dispose();
            classicFace.Dispose();
            pinkFace.Dispose();
            angelFace.Dispose();
            sigmaFace.Dispose();
            paw.Dispose();
            devilPaw.Dispose();
            devilHorns.Dispose();
            mouseArm.Dispose();
            sigmaLeftArm.Dispose();
            RightPaw.Dispose();
        }
    }
}

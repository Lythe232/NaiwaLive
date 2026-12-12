using System;
using System.Drawing;
using System.Collections.Generic;
using System.Drawing.Drawing2D;

namespace NaiwaDesktop
{
    // The last three entries of each list are painted in code by DrawnWardrobe
    // instead of being rendered from the vector wardrobe.
    internal enum Headwear { None, Santa, Sleep, Captain, Berry, Ranger, Wizard, Bear, Frog, Carrot, Pudding }
    internal enum NeckAccessory { None, RedScarf, GreenBow, Sailor, Ribbon, Kerchief, Mantle, Honey, Cloud, RainCape, MintBow, Custard }

    internal struct Outfit
    {
        internal Headwear Hat;
        internal NeckAccessory Neck;
        internal bool RoundGlasses;
        internal bool WearsHat { get { return Hat != Headwear.None; } }

        // Nothing is worn: such a look is never worth saving.
        internal bool Empty
        {
            get { return Hat == Headwear.None && Neck == NeckAccessory.None && !RoundGlasses; }
        }

        internal bool Matches(Outfit other)
        {
            return Hat == other.Hat && Neck == other.Neck && RoundGlasses == other.RoundGlasses;
        }
    }

    internal sealed class OutfitSet
    {
        internal readonly string Name, HatName, CollarName;
        internal readonly Headwear Hat;
        internal readonly NeckAccessory Collar;

        private OutfitSet(string name, Headwear hat, string hatName, NeckAccessory collar, string collarName)
        {
            Name = name;
            Hat = hat;
            HatName = hatName;
            Collar = collar;
            CollarName = collarName;
        }

        internal Outfit Wear() { return new Outfit { Hat = Hat, Neck = Collar }; }

        internal static readonly OutfitSet[] All =
        {
            new OutfitSet("圣诞套装", Headwear.Santa, "圣诞帽", NeckAccessory.RedScarf, "红围巾"),
            new OutfitSet("远洋船长", Headwear.Captain, "金锚船长帽", NeckAccessory.Sailor, "海军领巾"),
            new OutfitSet("草莓甜心", Headwear.Berry, "草莓贝雷帽", NeckAccessory.Ribbon, "爱心蝴蝶结"),
            new OutfitSet("森林游侠", Headwear.Ranger, "羽毛游侠帽", NeckAccessory.Kerchief, "金叶三角巾"),
            new OutfitSet("星夜魔法师", Headwear.Wizard, "星辉魔法帽", NeckAccessory.Mantle, "月牙斗篷"),
            new OutfitSet("蜂蜜小熊", Headwear.Bear, "小熊绒帽", NeckAccessory.Honey, "小蜜蜂格纹巾"),
            new OutfitSet("晚安云朵", Headwear.Sleep, "星月睡帽", NeckAccessory.Cloud, "云朵披肩"),
            new OutfitSet("雨后小蛙", Headwear.Frog, "蛙眼渔夫帽", NeckAccessory.RainCape, "柠檬雨披领"),
            new OutfitSet("胡萝卜兔", Headwear.Carrot, "折耳兔耳帽", NeckAccessory.MintBow, "薄荷蝴蝶结"),
            new OutfitSet("焦糖布丁", Headwear.Pudding, "焦糖布丁帽", NeckAccessory.Custard, "奶油花边领")
        };
    }

    // One-click looks assembled from the pieces that already exist, so the
    // wardrobe gains variety without adding artwork.
    internal sealed class CuratedSet
    {
        internal readonly string Name;
        internal readonly Outfit Outfit;

        private CuratedSet(string name, Headwear hat, NeckAccessory collar, bool glasses)
        {
            Name = name;
            Outfit = new Outfit { Hat = hat, Neck = collar, RoundGlasses = glasses };
        }

        internal static readonly CuratedSet[] All =
        {
            new CuratedSet("草莓奶糖", Headwear.Berry, NeckAccessory.Cloud, false),
            new CuratedSet("月光学者", Headwear.Wizard, NeckAccessory.Sailor, true),
            new CuratedSet("冬日小熊", Headwear.Bear, NeckAccessory.RedScarf, false),
            new CuratedSet("森林邮差", Headwear.Ranger, NeckAccessory.GreenBow, true),
            new CuratedSet("星夜派对", Headwear.Sleep, NeckAccessory.Mantle, false)
        };
    }

    // Names for saved looks: a known set keeps its own name, anything else is
    // spelled out from short piece labels so the flyout stays narrow.
    internal static class OutfitNames
    {
        internal static string Of(Outfit outfit)
        {
            foreach (OutfitSet set in OutfitSet.All)
                if (set.Wear().Matches(outfit)) return set.Name;
            foreach (CuratedSet set in CuratedSet.All)
                if (set.Outfit.Matches(outfit)) return set.Name;
            string name = "";
            if (outfit.WearsHat) name = HatName(outfit.Hat);
            if (outfit.Neck != NeckAccessory.None) name = Join(name, NeckName(outfit.Neck));
            if (outfit.RoundGlasses) name = Join(name, "眼镜");
            return name.Length == 0 ? "空搭配" : name;
        }

        private static string Join(string head, string part)
        {
            return head.Length == 0 ? part : head + "·" + part;
        }

        private static string HatName(Headwear hat)
        {
            switch (hat)
            {
                case Headwear.Santa: return "圣诞帽";
                case Headwear.Sleep: return "睡帽";
                case Headwear.Captain: return "船长帽";
                case Headwear.Berry: return "贝雷帽";
                case Headwear.Ranger: return "游侠帽";
                case Headwear.Wizard: return "魔法帽";
                case Headwear.Bear: return "小熊帽";
                case Headwear.Frog: return "蛙眼帽";
                case Headwear.Carrot: return "兔耳帽";
                case Headwear.Pudding: return "布丁帽";
            }
            return "";
        }

        private static string NeckName(NeckAccessory neck)
        {
            switch (neck)
            {
                case NeckAccessory.RedScarf: return "红围巾";
                case NeckAccessory.GreenBow: return "绿领结";
                case NeckAccessory.Sailor: return "海军领";
                case NeckAccessory.Ribbon: return "蝴蝶结";
                case NeckAccessory.Kerchief: return "三角巾";
                case NeckAccessory.Mantle: return "斗篷";
                case NeckAccessory.Honey: return "格纹巾";
                case NeckAccessory.Cloud: return "云朵披肩";
                case NeckAccessory.RainCape: return "雨披";
                case NeckAccessory.MintBow: return "薄荷结";
                case NeckAccessory.Custard: return "花边领";
            }
            return "";
        }
    }

    internal struct AccessoryPose
    {
        internal PointF Hat, Collar, FarEye, NearEye;
        internal float HatAngle, HatWidth, CollarAngle, CollarWidth, GlassesScale;

        internal static readonly AccessoryPose Front = new AccessoryPose
        {
            Hat = new PointF(310, 49), HatWidth = 128,
            Collar = new PointF(311, 138), CollarWidth = 156,
            GlassesScale = 1,
            FarEye = CharacterArtwork.StagePoint(399, 203), NearEye = CharacterArtwork.StagePoint(614, 203)
        };

        internal static readonly AccessoryPose Thinking = Front.WithEyes(428, 212, 626, 186);
        internal static readonly AccessoryPose Early = Front.WithEyes(388, 230, 582, 223);
        internal static readonly AccessoryPose Pink = Front.WithEyes(CharacterArtwork.PinkEyes[0].X,
            CharacterArtwork.PinkEyes[0].Y, CharacterArtwork.PinkEyes[1].X, CharacterArtwork.PinkEyes[1].Y);
        internal static readonly AccessoryPose WhiteAngel = Front.WithEyes(CharacterArtwork.AngelEyes[0].X,
            CharacterArtwork.AngelEyes[0].Y, CharacterArtwork.AngelEyes[1].X, CharacterArtwork.AngelEyes[1].Y);
        internal static readonly AccessoryPose Sigma = SigmaPose();
        internal static readonly AccessoryPose Laugh = Front.WithEyes(401, 184, 614, 174);

        private static AccessoryPose SigmaPose()
        {
            AccessoryPose pose = Front.WithEyes(CharacterArtwork.SigmaEyes[0].X, CharacterArtwork.SigmaEyes[0].Y,
                CharacterArtwork.SigmaEyes[1].X, CharacterArtwork.SigmaEyes[1].Y);
            pose.Hat = new PointF(310, 58);
            pose.HatWidth = 113;
            pose.GlassesScale = 1.12f;
            return pose;
        }

        // Preserve the artwork's aspect ratio. Adjust where the brim and
        // neckline sit independently of the eyes and of the angel's wings.
        internal void FitOutfit(Appearance look, Outfit outfit, float cap)
        {
            if (look == Appearance.Devil && outfit.RoundGlasses)
            {
                // The horned portrait has lower, slightly asymmetric lids.
                // Only move the lenses. The brim is seated against the horns.
                FarEye = CharacterArtwork.StagePoint(386, 222);
                NearEye = CharacterArtwork.StagePoint(600, 217);
            }
            if (cap > 0)
            {
                // The sculpted lower edge is at y=94 in the hat artwork.
                // Seat it above the eyes, with the ends wrapping the temples.
                bool sigma = look == Appearance.Sigma;
                float seat = sigma ? 52 : look == Appearance.Devil ? 48 : 45;
                float width = sigma ? 102 : 128;
                switch (outfit.Hat)
                {
                    case Headwear.Wizard: HatAngle -= 1.5f; width *= .96f; break;
                    case Headwear.Ranger: width *= .96f; break;
                    case Headwear.Captain: seat -= 1; break;
                    case Headwear.Berry: HatAngle += 2; width *= .97f; break;
                    case Headwear.Bear: width *= .97f; break;
                    case Headwear.Santa: seat -= 3; HatAngle -= 1.5f; break;
                    case Headwear.Sleep: seat -= 2; HatAngle += 1.5f; break;
                    case Headwear.Frog: width *= .94f; HatAngle -= 2; break;
                    case Headwear.Carrot: width *= .98f; HatAngle += 1.8f; break;
                    case Headwear.Pudding: width *= .94f; seat -= 3; HatAngle -= 1.5f; break;
                }
                // Keep a narrow gap above the frame when glasses are worn.
                if (outfit.RoundGlasses) seat -= sigma ? 2 : 4;
                HatWidth = width;
                Hat.Y += (seat - (sigma ? 58 : 49)) * cap;
            }
            if (outfit.Neck == NeckAccessory.None) return;
            CollarWidth = look == Appearance.Sigma ? 136 : 151;
            Collar.Y += look == Appearance.Devil ? 16 : look == Appearance.Sigma ? 11 : 7;
            if (outfit.Neck == NeckAccessory.Cloud) Collar.Y += 5;
            // The cape and the ruffled collar reach lower than the scarves, so
            // they need a little more room before the hem meets the chest.
            if (outfit.Neck == NeckAccessory.RainCape) Collar.Y += 2;
            if (outfit.Neck == NeckAccessory.Custard) Collar.Y += 3;
        }

        private AccessoryPose WithEyes(float farX, float farY, float nearX, float nearY)
        {
            AccessoryPose pose = this;
            pose.FarEye = CharacterArtwork.StagePoint(farX, farY);
            pose.NearEye = CharacterArtwork.StagePoint(nearX, nearY);
            // The shared reaction portraits shift and turn part of the head.
            float dx = (pose.NearEye.X + pose.FarEye.X - Front.NearEye.X - Front.FarEye.X) / 2;
            float dy = (pose.NearEye.Y + pose.FarEye.Y - Front.NearEye.Y - Front.FarEye.Y) / 2;
            pose.Hat.X += dx * .55f;
            pose.Hat.Y += dy * .33f;
            if (nearY < farY) pose.Hat.Y -= (farY - nearY) * .08f;
            pose.HatAngle = (nearY - farY) * .12f;
            return pose;
        }

        internal static AccessoryPose Interpolate(AccessoryPose a, AccessoryPose b, float t)
        {
            return new AccessoryPose {
                Hat = Between(a.Hat, b.Hat, t), Collar = Between(a.Collar, b.Collar, t),
                FarEye = Between(a.FarEye, b.FarEye, t), NearEye = Between(a.NearEye, b.NearEye, t),
                HatAngle = a.HatAngle + (b.HatAngle - a.HatAngle) * t,
                CollarAngle = a.CollarAngle + (b.CollarAngle - a.CollarAngle) * t,
                HatWidth = a.HatWidth + (b.HatWidth - a.HatWidth) * t,
                CollarWidth = a.CollarWidth + (b.CollarWidth - a.CollarWidth) * t,
                GlassesScale = a.GlassesScale + (b.GlassesScale - a.GlassesScale) * t
            };
        }

        private static PointF Between(PointF a, PointF b, float t)
        {
            return new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }
    }

    internal sealed class WardrobeArtwork : IDisposable
    {
        private readonly Dictionary<Headwear, Bitmap> hats = new Dictionary<Headwear, Bitmap>();
        private readonly Dictionary<Headwear, Bitmap> backBrims = new Dictionary<Headwear, Bitmap>();
        private readonly Dictionary<NeckAccessory, Bitmap> collars = new Dictionary<NeckAccessory, Bitmap>();

        internal Bitmap HatImage(Headwear hat) { return hats[hat]; }
        internal Bitmap CollarImage(NeckAccessory collar) { return collars[collar]; }

        internal WardrobeArtwork()
        {
            var christmas = new SvgArtwork("Naiwa.Christmas.svg");
            hats[Headwear.Santa] = christmas.Render(380, 224, "face-cap", null);
            collars[NeckAccessory.RedScarf] = christmas.Render(380, 224, "face-scarf", null);
            hats[Headwear.Sleep] = new SvgArtwork("Naiwa.SleepCap.svg").Render(380, 224, null, null);
            var designs = new SvgArtwork("Naiwa.Wardrobe.svg");
            backBrims.Add(Headwear.Frog, DrawnWardrobe.FrogBack());
            foreach (Headwear hat in new[] { Headwear.Wizard, Headwear.Ranger })
                backBrims.Add(hat, designs.Render(400, 224, "face-" + hat + "Back", null));
            foreach (OutfitSet set in OutfitSet.All)
            {
                // Painted pieces are created once and cached like the vector
                // ones; the fallback only runs for artwork that has an SVG.
                if (!hats.ContainsKey(set.Hat))
                    hats.Add(set.Hat, DrawnWardrobe.Hat(set.Hat) ??
                        designs.Render(400, 224, "face-" + set.Hat, null));
                if (!collars.ContainsKey(set.Collar))
                    collars.Add(set.Collar, DrawnWardrobe.Collar(set.Collar) ??
                        designs.Render(400, 224, "face-" + set.Collar, null));
            }
            foreach (var hat in hats)
                ShadeBrim(hat.Value, hat.Key == Headwear.Sleep || hat.Key == Headwear.Santa ? 81 : 100,
                    backBrims.ContainsKey(hat.Key) || hat.Key == Headwear.Captain);
        }

        // Cache a soft contact shadow following the actual bottom edge of the
        // vector brim. Taper it before the silhouette, clear of ears and pompoms.
        private static void ShadeBrim(Bitmap hat, int center, bool wide)
        {
            int depth = wide ? 26 : 18;
            for (int x = 2 * center - 106; x <= 2 * center + 106; x++)
            {
                int edge = hat.Height - 1;
                while (edge > 0 && hat.GetPixel(x, edge).A < 244) edge--;
                float falloff = Math.Min(1, (106 - Math.Abs(x - 2 * center)) / 24f);
                for (int i = 1; i <= depth && edge + i < hat.Height; i++)
                {
                    float light = 1 - (i - 1f) / depth;
                    int alpha = (int)((wide ? 97 : 75) * falloff * light * light);
                    Color old = hat.GetPixel(x, edge + i);
                    // Composite behind the antialiased edge to avoid a bright seam.
                    int shade = alpha * (255 - old.A) / 255;
                    if (shade == 0) continue;
                    int total = old.A + shade;
                    hat.SetPixel(x, edge + i, Color.FromArgb(total,
                        (old.R * old.A + 51 * shade) / total,
                        (old.G * old.A + 22 * shade) / total,
                        (old.B * old.A + 30 * shade) / total));
                }
            }
        }

        internal void DrawBehindHead(Graphics g, Headwear hat, AccessoryPose pose, float opacity)
        {
            Bitmap back;
            if (!backBrims.TryGetValue(hat, out back)) return;
            float scale = pose.HatWidth / 128;
            DrawAt(g, back, pose.Hat, pose.HatAngle, scale, scale,
                new RectangleF(-100, -94, 200, 112), opacity);
        }

        internal void DrawCollar(Graphics g, Outfit outfit, AccessoryPose pose)
        {
            if (outfit.Neck == NeckAccessory.RedScarf)
                DrawAt(g, collars[outfit.Neck], pose.Collar, pose.CollarAngle, pose.CollarWidth / 158, pose.CollarWidth / 158, new RectangleF(-95, -40, 190, 112));
            else if (outfit.Neck == NeckAccessory.GreenBow)
            {
                GraphicsState saved = g.Save();
                g.TranslateTransform(pose.Collar.X, pose.Collar.Y + 5);
                g.RotateTransform(pose.CollarAngle);
                g.ScaleTransform(pose.CollarWidth / 156, pose.CollarWidth / 156);
                g.TranslateTransform(-311, -145);
                DrawBow(g);
                g.Restore(saved);
            }
            else if (outfit.Neck != NeckAccessory.None)
            {
                float scale = pose.CollarWidth / 156;
                DrawAt(g, collars[outfit.Neck], pose.Collar, pose.CollarAngle, scale, scale,
                    new RectangleF(-100, -40, 200, 112));
            }
        }

        internal void DrawHeadwear(Graphics g, Outfit outfit, AccessoryPose pose, float hatOpacity)
        {
            if (outfit.WearsHat)
            {
                float size = pose.HatWidth / 128;
                bool classic = outfit.Hat == Headwear.Santa || outfit.Hat == Headwear.Sleep;
                RectangleF bounds = classic ? new RectangleF(-81, -94, 190, 112) : new RectangleF(-100, -94, 200, 112);
                DrawAt(g, hats[outfit.Hat], pose.Hat, pose.HatAngle, size, size, bounds, hatOpacity);
            }
            if (outfit.RoundGlasses) DrawGlasses(g, pose);
        }

        internal static void DrawAt(Graphics g, Bitmap layer, PointF at, float rotation, float scaleX, float scaleY,
            RectangleF bounds, float opacity = 1)
        {
            GraphicsState saved = g.Save();
            g.TranslateTransform(at.X, at.Y);
            g.RotateTransform(rotation);
            g.ScaleTransform(scaleX, scaleY);
            CharacterArtwork.DrawFaded(g, layer, bounds, opacity);
            g.Restore(saved);
        }

        private static void DrawGlasses(Graphics g, AccessoryPose pose)
        {
            PointF left = pose.FarEye, right = pose.NearEye;
            float spacing = TypingRig.Length(TypingRig.Subtract(right, left));
            float leftRadius = spacing * .257f, rightRadius = .70f * leftRadius + .30f * 18.5f;
            leftRadius *= pose.GlassesScale;
            rightRadius *= pose.GlassesScale;
            using (var frame = new Pen(Color.FromArgb(86, 61, 42), 2.7f))
            using (var reflection = new Pen(Color.FromArgb(170, 207, 155, 98), .85f))
            using (var lens = new SolidBrush(Color.FromArgb(22, 255, 247, 210)))
            {
                g.DrawBezier(frame, left.X + leftRadius, left.Y, left.X + spacing * .39f, left.Y - 7,
                    right.X - spacing * .39f, right.Y - 7, right.X - rightRadius, right.Y);
                var far = new RectangleF(left.X - leftRadius, left.Y - leftRadius, leftRadius * 2, leftRadius * 2);
                var near = new RectangleF(right.X - rightRadius, right.Y - rightRadius, rightRadius * 2, rightRadius * 2);
                g.FillEllipse(lens, far);
                g.FillEllipse(lens, near);
                g.DrawEllipse(frame, far);
                g.DrawEllipse(frame, near);
                g.DrawArc(reflection, far, 203, 103);
                g.DrawArc(reflection, near, 203, 103);
            }
        }

        private static void DrawBow(Graphics g)
        {
            using (var bow = new GraphicsPath())
            {
                bow.AddBezier(310, 143, 295, 134, 283, 131, 280, 138);
                bow.AddBezier(280, 138, 278, 147, 279, 156, 284, 158);
                bow.AddBezier(284, 158, 295, 158, 305, 153, 310, 152);
                bow.AddBezier(310, 152, 318, 153, 330, 158, 338, 158);
                bow.AddBezier(338, 158, 343, 157, 344, 138, 340, 135);
                bow.AddBezier(340, 135, 336, 131, 322, 138, 310, 143);
                bow.CloseFigure();
                using (var fabric = new LinearGradientBrush(new RectangleF(277, 130, 68, 31),
                    Color.FromArgb(149, 170, 105), Color.FromArgb(67, 91, 57), 69))
                using (var edge = new Pen(Color.FromArgb(142, 52, 72, 44), 1))
                using (var knot = new SolidBrush(Color.FromArgb(101, 125, 72)))
                {
                    g.FillPath(fabric, bow);
                    g.DrawPath(edge, bow);
                    g.FillEllipse(knot, 303, 140, 16, 15);
                    g.DrawEllipse(edge, 303, 140, 16, 15);
                }
            }
        }

        public void Dispose()
        {
            foreach (var back in backBrims.Values) back.Dispose();
            foreach (var hat in hats.Values) hat.Dispose();
            foreach (var collar in collars.Values) collar.Dispose();
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NaiwaDesktop
{
    // Three hats and three collars painted with GDI+ instead of shipped
    // artwork. Every piece is drawn once into the same 400x224 canvas and the
    // same 200x112 design box the vector wardrobe uses, so the hat seat line
    // (94 of 112) and the neck point (40 of 112) keep lining up with the
    // anchors in AccessoryPose without any extra offset.
    internal static class DrawnWardrobe
    {
        internal const int PixelWidth = 400;
        internal const int PixelHeight = 224;

        private delegate void Piece(Graphics g);

        internal static Bitmap Hat(Headwear hat)
        {
            switch (hat)
            {
                case Headwear.Frog: return Paint(RainFrogHat);
                case Headwear.Carrot: return Paint(RabbitHat);
                case Headwear.Pudding: return Paint(PuddingHat);
            }
            return null;
        }

        internal static Bitmap Collar(NeckAccessory neck)
        {
            switch (neck)
            {
                case NeckAccessory.RainCape: return Paint(RainCapeCollar);
                case NeckAccessory.MintBow: return Paint(MintBowCollar);
                case NeckAccessory.Custard: return Paint(CustardCollar);
            }
            return null;
        }

        // Points are in the wardrobe's 200 x 112 design space. Sample the
        // curves above the cache resolution to preserve fine edges at 21px.
        private static Bitmap Paint(Piece piece)
        {
            using (var surface = new Bitmap(PixelWidth * 2, PixelHeight * 2, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(surface))
                {
                    g.ScaleTransform(4, 4);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    piece(g);
                }
                var cache = new Bitmap(PixelWidth, PixelHeight, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(cache))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(surface, new Rectangle(0, 0, PixelWidth, PixelHeight));
                }
                return cache;
            }
        }

        private static Color C(int rgb, int a = 255)
        {
            return Color.FromArgb(a, rgb >> 16, (rgb >> 8) & 255, rgb & 255);
        }

        // One start point followed by three points per cubic segment.
        private static GraphicsPath Shape(params float[] p)
        {
            var path = new GraphicsPath();
            for (int i = 2; i < p.Length; i += 6)
                path.AddBezier(p[i-2], p[i-1], p[i], p[i+1], p[i+2], p[i+3], p[i+4], p[i+5]);
            path.CloseFigure();
            return path;
        }

        private static void Stroke(Graphics g, int rgb, int a, float width,
            float x, float y, float ax, float ay, float bx, float by, float endX, float endY)
        {
            using (var pen = new Pen(C(rgb, a), width))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawBezier(pen, x, y, ax, ay, bx, by, endX, endY);
            }
        }

        private static void Oval(Graphics g, int rgb, float x, float y, float rx, float ry, int a = 255)
        {
            using (var brush = new SolidBrush(C(rgb, a)))
                g.FillEllipse(brush, x-rx, y-ry, rx*2, ry*2);
        }

        private static void Bead(Graphics g, float x, float y, float rx, float ry, int lit, int baseTone, int rim)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(x-rx, y-ry, rx*2, ry*2);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(x-rx*.32f, y-ry*.46f);
                    brush.InterpolationColors = new ColorBlend {
                        Colors = new[] { C(rim), C(baseTone), C(lit) },
                        Positions = new[] { 0f, .46f, 1f }
                    };
                    g.FillPath(brush, path);
                }
            }
        }

        // Combine a broad side light with a secondary vertical gradient. The
        // lower edge turns away from the light, the upper edge catches it.
        private static void Plush(Graphics g, GraphicsPath path, int edge, int body, int light,
            float shadow = 1.6f, float turn = 0)
        {
            RectangleF b = path.GetBounds();
            b.Inflate(1, 1);
            if (shadow > 0)
            {
                var state = g.Save();
                g.TranslateTransform(.35f * shadow, shadow);
                using (var brush = new SolidBrush(C(0x41201c, 63))) g.FillPath(brush, path);
                for (int i = 1; i <= 3; ++i)
                    using (var p = new Pen(C(0x41201c, 14), shadow * i))
                    {
                        p.LineJoin = LineJoin.Round;
                        g.DrawPath(p, path);
                    }
                g.Restore(state);
            }
            using (var brush = new LinearGradientBrush(b, C(edge), C(body), turn))
            {
                brush.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .12f, .33f, .63f, .86f, 1f },
                    Colors = new[] { C(edge), C(body), C(light), C(body), C(body), C(edge) }
                };
                g.FillPath(brush, path);
            }
            using (var brush = new LinearGradientBrush(b, C(light), C(edge), 90f))
            {
                brush.InterpolationColors = new ColorBlend {
                    Positions = new[] { 0f, .18f, .48f, .77f, 1f },
                    Colors = new[] { C(light, 210), C(light, 82), C(body, 0), C(edge, 58), C(edge, 214) }
                };
                g.FillPath(brush, path);
            }
            using (var rim = new Pen(C(edge, 208), 1.15f))
            {
                rim.LineJoin = LineJoin.Round;
                g.DrawPath(rim, path);
            }
        }

        private static void Flower(Graphics g, float x, float y, float size)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size, size);
            Oval(g, 0x6b340b, .6f, 1.8f, 12, 12, 77);
            for (int i = 0; i < 7; i++)
            {
                Bead(g, 0, -7.6f, 4.5f, 6.4f, 0xffffff, 0xfffdf4, 0xdbc5a3);
                g.RotateTransform(360f/7);
            }
            Bead(g, 0, 0, 6.5f, 6.5f, 0xfff682, 0xffbc27, 0xd8690b);
            Oval(g, 0xffffff, -1.6f, -2.2f, 1.8f, 1.1f, 209);
            g.Restore(state);
        }

        internal static Bitmap FrogBack()
        {
            return Paint(delegate(Graphics g)
            {
                using (var under = Shape(12,89, 31,67,169,67,188,89, 176,111,24,111,12,89))
                    Plush(g, under, 0x135c49, 0x398758, 0xa1ce62, 0);
            });
        }

        private static void RainFrogHat(Graphics g)
        {
            using (var crown = Shape(31,79, 36,43,51,24,97,23, 144,21,163,40,169,79, 130,88,68,89,31,79))
                Plush(g, crown, 0x168254, 0x73cd59, 0xd6f579, 2);
            foreach (int x in new[] {62,138})
            {
                Bead(g, x, 33, 21, 22, 0xe6ff96, 0x8fdb58, 0x399853);
                Bead(g, x, 32, 16, 16.7f, 0xffffff, 0xfffedd, 0xe5d7a5);
                float iris = x < 100 ? x + 1.8f : x - 1.8f;
                Bead(g, iris, 33, 10, 11.5f, 0x6d6848, 0x342d27, 0x191b1a);
                Oval(g, 0xffffff, iris-3, 28, 3.1f, 3.2f);
                Oval(g, 0xfff7d3, iris+4, 37, 1.3f, 1.4f);
                Oval(g, 0xf09154, x, 55, 8, 3.8f, 193);
            }
            Stroke(g,0x36622c,245,2.9f,86,48,91,58,109,58,114,48);
            using (var brim = Shape(11,86, 22,73,51,63,99,63, 143,63,175,72,189,86,
                194,92,186,98,177,98, 124,89,76,89,23,98, 14,99,6,93,11,86))
                Plush(g, brim, 0x1e7845, 0x63bf4b, 0xc3f374, 1.4f);
            Stroke(g,0x246837,150,1.5f,19,86,54,69,146,69,181,86);
            Stroke(g,0xe6ffad,198,2.3f,17,91,51,78,146,78,182,91);
            Flower(g, 151, 69, .9f);
        }

        private static void RabbitHat(Graphics g)
        {
            // The far ear leans outwards. Its lining disappears under the crown.
            using (var ear = Shape(52,68, 30,53,12,15,32,6, 51,-4,73,22,83,54,
                83,68,66,74,52,68))
                Plush(g, ear, 0xbf8075, 0xffedde, 0xfffdf7, .7f, -26);
            using (var inner = Shape(54,59, 39,46,24,18,37,14, 49,10,66,38,69,53,
                69,61,61,64,54,59))
                Plush(g, inner, 0xd97882, 0xff96a7, 0xffc5bf, 0, -28);
            Stroke(g,0xffecdf,180,2.3f,38,18,42,15,51,23,55,32);
            // The near ear curves up from the crown and folds over it.
            using (var ear = Shape(110,55, 115,28,127,8,147,11, 164,14,166,32,155,44,
                146,54,143,59,141,65, 123,70,112,63,110,55))
                Plush(g, ear, 0xb67c71, 0xffe8d6, 0xfffcf2, .8f, 16);
            using (var fold = Shape(129,52,132,43,136,28,132,21,152,28,145,48,145,56,
                142,57,135,55,129,52))
                Plush(g,fold,0xc78676,0xeabfa4,0xffead7,0,14);
            using (var crown = Shape(31,85, 34,62,62,49,101,49, 145,49,165,63,170,85, 155,95,44,96,31,85))
                Plush(g, crown, 0xc39080, 0xffeddb, 0xfffdf8, 0);
            using (var tip = Shape(126,21, 136,7,153,8,164,17, 176,26,183,42,179,55,
                175,70,155,73,147,60, 141,51,144,37,140,29,137,23,131,21,126,21))
                Plush(g, tip, 0xc99080, 0xffefdb, 0xfffef8, 2, -15);
            using (var inner = Shape(145,24, 155,24,171,39,168,50, 166,59,156,59,153,50,
                151,43,152,33,145,24))
                Plush(g, inner, 0xe58993, 0xff9faa, 0xffc8bd, 0, -18);
            Stroke(g,0xffffff,198,2.3f,138,16,151,11,164,22,168,29);
            using (var cuff = Shape(31,74, 60,62,134,61,169,74, 181,79,179,101,166,100,
                123,91,72,91,34,100, 20,101,18,80,31,74))
                Plush(g, cuff, 0xc69883, 0xfff0d8, 0xffffff, 1.4f);
            Stroke(g,0xfffcf4,218,3,34,79,62,68,120,67,149,75);
            // A pink paw badge, large enough to read in the menu.
            Bead(g, 139,78,14,14,0xffb4b7,0xfa7782,0xba4057);
            Oval(g,0xfff8de,139,82,6.6f,5);
            for (int i=-1;i<=1;i++) Oval(g,0xfff8de,139+i*6,72+2*Math.Abs(i),2.5f,3);
        }

        private static void PuddingHat(Graphics g)
        {
            using (var baseRim = Shape(33,87,62,78,138,78,167,87,173,89,171,100,164,100,
                113,95,80,95,36,100,29,100,27,89,33,87))
                Plush(g,baseRim,0x92411d,0xd47529,0xffbc54,.8f);
            using (var custard = Shape(34,87,39,69,45,52,51,43,64,30,135,30,149,43,
                156,56,163,71,166,87,166,96,141,91,100,91,56,91,33,97,34,87))
                Plush(g,custard,0xc66622,0xffc753,0xfff6aa,1);
            Stroke(g,0xfffbe4,170,4,51,81,52,75,54,70,56,66);
            Stroke(g,0x9c4a1e,50,4,137,67,141,74,142,78,142,84);
            using (var syrup = Shape(43,62,45,34,68,31,100,31,134,31,152,34,157,62,
                146,69,140,54,136,63,132,78,121,76,121,63,120,53,110,65,99,61,
                84,56,90,81,77,79,65,77,77,53,60,63,53,67,47,66,43,62))
                Plush(g,syrup,0x702412,0xb44513,0xff9637,2.1f);
            Stroke(g,0xffda80,187,2.6f,53,50,62,40,80,40,93,39);
            Stroke(g,0xffc572,202,2.5f,75,68,75,72,76,75,78,75);
            Stroke(g,0xffdc94,144,2.2f,125,64,125,66,125,68,126,68);
            using (var cream = Shape(70,39,64,32,73,28,81,27,78,19,93,19,91,12,
                104,12,113,18,115,24,126,25,135,33,128,39,118,48,80,48,70,39))
                Plush(g,cream,0xce9057,0xfff1c8,0xffffff,1.6f);
            Stroke(g,0xce8b54,139,1.5f,80,28,90,29,100,24,101,20);
            Stroke(g,0xcf914d,152,1.8f,81,38,99,39,111,30,115,25);
            Stroke(g,0x634124,255,2.2f,113,17,114,11,119,6,126,5);
            using (var leaf = Shape(119,11,124,4,137,7,140,14,130,17,122,17,119,11))
                Plush(g,leaf,0x367536,0x73ae3d,0xc9ee61,0);
            Bead(g,112,24,13,12.5f,0xff8770,0xe71929,0x8b1030);
            Oval(g,0xfffcf4,108,19,3.5f,2.4f,235);
        }

        // Mirror the tailoring, but keep the light coming from screen left.
        private static void Pair(Graphics g, Piece side)
        {
            side(g);
            var state = g.Save();
            g.TranslateTransform(200, 0);
            g.ScaleTransform(-1, 1);
            side(g);
            g.Restore(state);
        }

        private static void RainCapeCollar(Graphics g)
        {
            using (var cape = Shape(27,20, 50,39,150,39,173,20, 178,36,194,51,194,65,
                191,85,130,90,100,90,70,90,9,85,6,65,6,51,22,36,27,20))
                Plush(g,cape,0xb85a0c,0xffb414,0xffeb50,2);
            Pair(g, delegate(Graphics d)
            {
                Stroke(d,0xb4550b,102,3,60,40,52,54,46,70,45,78);
                Stroke(d,0xfff689,162,2,57,40,49,54,43,70,42,77);
                Stroke(d,0xfff0a1,225,2.1f,11,66,24,78,63,82,97,82);
                using (var flap = Shape(25,15, 41,21,63,26,99,27, 105,40,87,55,69,56,
                    47,58,27,47,21,37,18,30,21,18,25,15))
                    Plush(d,flap,0xdb7e0e,0xffd32c,0xfff580,2.5f);
                Stroke(d,0xfffbd0,228,2,27,22,43,29,64,32,83,33);
            });
            Stroke(g,0xb46b11,188,2,100,46,100,59,100,74,100,87);
            Stroke(g,0xffef80,255,2,103,46,103,59,103,74,103,87);
            Bead(g,100,70,4,4,0xfffeee,0xffeb86,0xb2670c);
            Flower(g,100,43,1.32f);
        }

        private static void MintBowCollar(Graphics g)
        {
            using (var band = Shape(27,15,59,28,141,28,173,15,178,14,183,35,180,39,
                151,55,49,55,20,39,17,35,22,14,27,15))
                Plush(g,band,0x126a59,0x30ba96,0xa4ffce,2);
            Stroke(g,0xd3ffe4,190,2,28,20,69,32,127,32,172,20);
            Pair(g, delegate(Graphics d)
            {
                using (var tail = Shape(84,45,79,56,70,69,58,79,65,79,73,77,76,76,
                    79,80,80,85,81,90,90,82,99,63,100,49,94,48,90,46,84,45))
                    Plush(d,tail,0x14755c,0x45c698,0x97f3bb,1.4f,24);
                using (var loop = Shape(93,37,85,30,65,16,55,19,44,23,42,59,53,63,
                    64,68,84,58,94,51,96,46,96,42,93,37))
                    Plush(d,loop,0x12826a,0x56dca9,0xc5ffe1,2.3f);
                using (var fold = Shape(92,43,84,42,67,37,63,42,60,49,75,53,92,48))
                    Plush(d,fold,0x1f876c,0x39b58b,0x8debb6,0);
                Stroke(d,0xdfffea,203,2.1f,53,33,54,20,61,23,70,28);
            });
            Bead(g,100,45,17,16,0xb1fdd3,0x28ac86,0x186449);
            using (var carrot = Shape(87,43,86,32,113,30,114,40,115,50,107,69,103,71,
                98,72,88,52,87,43))
                Plush(g,carrot,0xb13e0b,0xff7a17,0xffc436,2);
            Stroke(g,0xb04411,178,2,88,45,92,45,95,45,97,44);
            Stroke(g,0xb04411,178,2,111,51,108,52,106,53,103,53);
            Stroke(g,0xffefa4,220,2.2f,93,40,95,38,98,37,102,38);
            Pair(g, delegate(Graphics d)
            {
                using (var leaf = Shape(100,36,84,36,80,23,86,22,94,19,99,30,100,36))
                    Plush(d,leaf,0x2e843d,0x71cb45,0xccf579,.7f);
            });
            Bead(g,100,26,5,9,0xebff99,0x9ce34b,0x39924b);
        }

        private static void CustardCollar(Graphics g)
        {
            // Seven overlapping ivory petals wrap the neck. Shorter outer
            // petals maintain a round silhouette even on the wider shoulders.
            Pair(g, delegate(Graphics d)
            {
                for (int i = 0; i < 3; i++)
                {
                    var state = d.Save();
                    d.TranslateTransform(i * 24, i * 6);
                    using (var petal = Shape(27,14,32,18,49,22,58,22,60,38,54,61,43,66,
                        28,75,5,65,10,49,13,39,20,22,27,14))
                        Plush(d,petal,0xc48c5b,0xffe2b3,0xfffdf1,1.4f);
                    Stroke(d,0xfffef4,219,2,14,53,15,60,24,65,33,64);
                    d.Restore(state);
                }
            });
            using (var center = Shape(88,28,95,29,105,29,112,28,115,44,123,63,116,76,
                110,88,90,88,84,76,77,63,85,44,88,28))
                Plush(g,center,0xd6a671,0xffe5bb,0xfffef5,1);
            using (var trim = Shape(29,12,61,26,139,26,171,12,176,14,177,21,177,25,
                148,43,52,43,23,25,23,21,24,14,29,12))
                Plush(g,trim,0x713016,0xb95422,0xf39246,1.6f);
            Stroke(g,0xffce78,228,1.8f,30,20,66,35,134,35,170,20);
            Pair(g, delegate(Graphics d)
            {
                using (var ribbon = Shape(92,43,88,58,77,68,72,73,76,73,81,72,84,70,
                    86,74,87,78,87,80,94,75,100,53,100,46,97,46,94,44,92,43))
                    Plush(d,ribbon,0x782719,0xbb4326,0xe48038,1.4f,23);
                using (var loop = Shape(97,38,86,28,66,19,64,32,61,50,66,59,78,55,
                    86,52,91,48,97,46,98,43,98,40,97,38))
                    Plush(d,loop,0x6f2410,0xc84e20,0xff984b,1.4f);
                Stroke(d,0x702317,154,2.5f,71,40,77,37,84,43,92,42);
            });
            Bead(g,100,41,12,12,0xfff4ab,0xffbe2b,0x9a480c);
            Bead(g,100,41,8,8,0xfffff8,0xfff6d8,0xe89c35);
            Oval(g,0xffffff,97,38,2.8f,2.2f);
        }
    }
}
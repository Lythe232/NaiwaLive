using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NaiwaDesktop
{
    internal sealed class DeskMouse
    {
        private static readonly PointF Home = new PointF(171, 291);
        private const float Width = 42;
        private const float TravelX = 14, TravelY = 10;
        private static readonly PointF[] TravelCorners = {
            new PointF(-TravelX, -TravelY), new PointF(TravelX, -TravelY),
            new PointF(TravelX, TravelY), new PointF(-TravelX, TravelY)
        };
        private PointF target, offset;
        private double leftFlash, rightFlash, middleFlash, scrollUntil;
        private bool leftDown, rightDown, middleDown;
        private float wheelPhase, wheelTarget;

        internal PointF Contact { get { return ContactAt(offset); } }
        internal static PointF[] ContactsAtTravelCorners()
        {
            return Array.ConvertAll(TravelCorners, ContactAt);
        }

        internal static PointF ContactAt(PointF offset)
        {
            return new PointF(Home.X + offset.X + Width / 2, Home.Y + offset.Y + 32);
        }

        internal void Move(int x, int y)
        {
            target = new PointF(Clamp(target.X + x * .16f, -TravelX, TravelX),
                Clamp(target.Y + y * .12f, -TravelY, TravelY));
        }

        internal void Apply(MouseTransitions events, short wheel, double now)
        {
            if ((events & MouseTransitions.LeftDown) != 0) { leftDown = true; leftFlash = now + .105; }
            if ((events & MouseTransitions.LeftUp) != 0) leftDown = false;
            if ((events & MouseTransitions.RightDown) != 0) { rightDown = true; rightFlash = now + .105; }
            if ((events & MouseTransitions.RightUp) != 0) rightDown = false;
            if ((events & MouseTransitions.MiddleDown) != 0) { middleDown = true; middleFlash = now + .105; }
            if ((events & MouseTransitions.MiddleUp) != 0) middleDown = false;
            if ((events & MouseTransitions.Wheel) != 0)
            {
                wheelTarget += Clamp(wheel / 120f, -5, 5) * 6;
                scrollUntil = now + .29;
            }
        }

        internal void Reset()
        {
            leftFlash = rightFlash = middleFlash = scrollUntil = 0;
            leftDown = rightDown = middleDown = false;
        }

        internal bool Advance(double now, float blend)
        {
            PointF next = new PointF(Approach(offset.X, target.X, blend), Approach(offset.Y, target.Y, blend));
            float nextWheel = Approach(wheelPhase, wheelTarget, blend * .75f);
            bool flash = leftFlash > 0 || rightFlash > 0 || middleFlash > 0 || scrollUntil > 0;
            bool changed = next != offset || nextWheel != wheelPhase || flash;
            offset = next;
            wheelPhase = nextWheel;
            if (now >= leftFlash) leftFlash = 0;
            if (now >= rightFlash) rightFlash = 0;
            if (now >= middleFlash) middleFlash = 0;
            if (now >= scrollUntil) scrollUntil = 0;
            return changed;
        }

        internal bool ButtonDown(MouseTransitions which, double now)
        {
            if (which == MouseTransitions.LeftDown) return leftDown || now < leftFlash;
            if (which == MouseTransitions.RightDown) return rightDown || now < rightFlash;
            return middleDown || now < middleFlash;
        }

        internal float WheelMovement { get { return wheelPhase; } }

        internal void Draw(Graphics g, double now, bool held, DeskStyle style)
        {
            GraphicsState saved = g.Save();
            g.TranslateTransform(Home.X + offset.X, Home.Y + offset.Y);
            using (var shadow = new GraphicsPath())
            {
                shadow.AddEllipse(-5, 44, 52, 25);
                using (var shade = new PathGradientBrush(shadow))
                {
                    shade.CenterColor = Color.FromArgb(135, 65, 36, 13);
                    shade.SurroundColors = new[] { Color.FromArgb(0, 65, 36, 13) };
                    g.FillPath(shade, shadow);
                }
            }

            using (var body = new GraphicsPath())
            {
                if (style.Angular)
                {
                    float inset = style.Look == Appearance.Devil ? 6 : 3;
                    body.AddPolygon(new[] { new PointF(4, 10), new PointF(12, 1), new PointF(30, 1),
                        new PointF(38, 10), new PointF(42, 32), new PointF(40, 55), new PointF(36 - inset, 63),
                        new PointF(6 + inset, 63), new PointF(2, 55), new PointF(0, 32) });
                }
                else
                {
                    body.AddBezier(21, 0, 37, 0, 44, 14, 42, 32);
                    body.AddBezier(42, 32, 40, 49, 42, 63, 21, 63);
                    body.AddBezier(21, 63, 0, 63, 2, 49, 0, 32);
                    body.AddBezier(0, 32, -2, 14, 5, 0, 21, 0);
                    body.CloseFigure();
                }
                using (var edge = new Pen(style.Edge, 1))
                using (var rim = new LinearGradientBrush(new PointF(-2, 0), new PointF(44, 0),
                    style.Trim, style.Angular ? style.Accent.Depth : style.Modifiers.Depth))
                using (var baseLayer = new SolidBrush(style.Edge))
                {
                    g.TranslateTransform(0, 1.8f);
                    g.FillPath(baseLayer, body);
                    g.TranslateTransform(0, -1.8f);
                    g.FillPath(rim, body);
                    g.DrawPath(edge, body);
                }
            }

            using (var back = new GraphicsPath())
            {
                back.AddBezier(2, 28, 1, 10, 7, 1, 21, 1);
                back.AddBezier(21, 1, 35, 1, 41, 10, 40, 28);
                back.AddBezier(40, 28, 34, 34, 8, 34, 2, 28);
                back.CloseFigure();
                using (var surface = new PathGradientBrush(back))
                {
                    surface.CenterPoint = new PointF(16, 11);
                    surface.CenterColor = style.Letters.Face;
                    surface.SurroundColors = new[] { style.Shell };
                    g.FillPath(surface, back);
                }
            }
            // The pet faces the viewer, so its left switch is on the right.
            DrawButton(g, false, ButtonDown(MouseTransitions.RightDown, now), style);
            DrawButton(g, true, ButtonDown(MouseTransitions.LeftDown, now), style);
            if (held)
            {
                using (var contact = new GraphicsPath())
                {
                    contact.AddEllipse(0, 10, 42, 31);
                    using (var shade = new PathGradientBrush(contact))
                    {
                        shade.CenterColor = Color.FromArgb(106, 102, 62, 19);
                        shade.SurroundColors = new[] { Color.FromArgb(0, 102, 62, 19) };
                        g.FillPath(shade, contact);
                    }
                }
            }
            DrawWheel(g, now < scrollUntil || ButtonDown(MouseTransitions.MiddleDown, now), style);
            g.Restore(saved);
        }

        private static void DrawButton(Graphics g, bool mirror, bool down, DeskStyle style)
        {
            GraphicsState saved = g.Save();
            if (mirror)
            {
                g.TranslateTransform(Width, 0);
                g.ScaleTransform(-1, 1);
            }
            using (var button = new GraphicsPath())
            {
                if (style.Angular)
                {
                    float tip = style.Look == Appearance.Devil ? 51 : 54;
                    button.AddPolygon(new[] { new PointF(2.4f, 29), new PointF(20.4f, 33),
                        new PointF(20.4f, 60), new PointF(12, 60), new PointF(4.3f, tip) });
                }
                else
                {
                    button.AddBezier(2.4f, 29, 7, 32, 14, 32.8f, 20.4f, 33);
                    button.AddLine(20.4f, 33, 20.4f, 59.7f);
                    button.AddBezier(20.4f, 59.7f, 11, 59.7f, 6.2f, 56.3f, 4.6f, 49);
                    button.AddBezier(4.6f, 49, 3.4f, 43, 2.6f, 36, 2.4f, 29);
                    button.CloseFigure();
                }
                Color high = down ? style.Pressed.Face : style.Letters.Face;
                Color low = down ? style.Pressed.Depth : style.Shell;
                using (var side = new SolidBrush(style.Edge))
                using (var surface = new LinearGradientBrush(new PointF(3, 31), new PointF(15, 59), low, high))
                using (var seam = new Pen(style.Edge, .75f))
                using (var highlight = new Pen(Color.FromArgb(style.Angular ? 90 : 228, Color.White), 1.25f))
                {
                    g.TranslateTransform(0, 1.5f);
                    g.FillPath(side, button);
                    if (!down) g.TranslateTransform(0, -1.5f);
                    g.FillPath(surface, button);
                    g.DrawPath(seam, button);
                    g.SetClip(button, CombineMode.Intersect);
                    if (style.Angular) g.DrawLines(highlight, new[] {
                        new PointF(5, 49), new PointF(12, 58), new PointF(19, 58) });
                    else g.DrawBezier(highlight, 5.9f, 48, 7, 55, 12, 58, 19, 58);
                    if (!down) DrawInlay(g, style);
                }
            }
            g.Restore(saved);
        }

        // Mirrored switch details sit below the fingers, even at the smallest scale.
        private static void DrawInlay(Graphics g, DeskStyle style)
        {
            if (style.Look == Appearance.Original) return;
            using (var path = new GraphicsPath())
            using (var fill = new SolidBrush(style.Trim))
            {
                switch (style.Look)
                {
                    case Appearance.Devil:
                        path.AddBezier(4, 36, 7, 43, 10, 44, 15, 45);
                        path.AddBezier(15, 45, 14, 49, 15, 52, 18, 56);
                        path.AddBezier(18, 56, 9, 52, 5, 46, 4, 36);
                        break;
                    case Appearance.Angel:
                        fill.Color = Color.FromArgb(116, 166, 222);
                        path.AddBezier(4, 36, 7, 42, 14, 43, 16, 55);
                        path.AddBezier(16, 55, 10, 55, 8, 51, 7, 47);
                        path.AddLine(7, 47, 11, 49);
                        path.AddBezier(11, 49, 6, 46, 5, 42, 4, 36);
                        break;
                    case Appearance.Pink:
                        fill.Color = style.Accent.Face;
                        path.AddBezier(10, 44, 4, 38, 3, 46, 11.5f, 51);
                        path.AddBezier(11.5f, 51, 19, 41, 12, 39, 10, 44);
                        break;
                    case Appearance.Sigma:
                        for (int i = 0; i < 2; i++)
                        {
                            float top = 37 + 8 * i;
                            path.AddPolygon(new[] { new PointF(4, top), new PointF(14, top + 5),
                                new PointF(14, top + 9), new PointF(4, top + 4) });
                        }
                        break;
                }
                g.FillPath(fill, path);
            }
        }

        private void DrawWheel(Graphics g, bool active, DeskStyle style)
        {
            using (var slot = new GraphicsPath())
            {
                slot.AddArc(15.7f, 31, 10.6f, 10.6f, 180, 180);
                slot.AddArc(15.7f, 41.5f, 10.6f, 10.6f, 0, 180);
                slot.CloseFigure();
                using (var well = new SolidBrush(style.Edge))
                using (var trim = new Pen(style.Trim, 1.1f))
                {
                    g.FillPath(well, slot);
                    g.DrawPath(trim, slot);
                }
            }
            using (var wheel = new GraphicsPath())
            {
                wheel.AddArc(17.3f, 32.8f, 7.4f, 7.4f, 180, 180);
                wheel.AddArc(17.3f, 43, 7.4f, 7.4f, 0, 180);
                wheel.CloseFigure();
                Color dark = active ? style.Pressed.Depth : style.Tread;
                Color light = active ? style.Pressed.Face : style.Wheel;
                using (var rubber = new LinearGradientBrush(new PointF(17, 0), new PointF(25, 0), dark, light))
                using (var tread = new Pen(Color.FromArgb(165, dark), 1.1f))
                {
                    rubber.SetSigmaBellShape(.4f);
                    g.FillPath(rubber, wheel);
                    float phase = (wheelPhase % 3 + 3) % 3;
                    for (float mark = 34.5f + phase; mark < 49; mark += 3)
                        g.DrawLine(tread, 18.2f, mark, 23.8f, mark);
                }
            }
        }

        private static float Approach(float from, float to, float blend)
        {
            return Math.Abs(from - to) < .12f ? to : from + (to - from) * blend;
        }

        private static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(max, value)); }
    }
}

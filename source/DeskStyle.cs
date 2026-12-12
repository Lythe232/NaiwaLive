using System.Drawing;

namespace NaiwaDesktop
{
    internal enum KeyGroup { Letter, Modifier, Accent, Action }

    internal struct KeyFinish
    {
        internal readonly Color Face, Depth, Ink;
        internal KeyFinish(int face, int depth, int ink)
        {
            Face = DeskStyle.Rgb(face);
            Depth = DeskStyle.Rgb(depth);
            Ink = DeskStyle.Rgb(ink);
        }
    }

    // A single finish set drives the physical keys, the key popup and the mouse.
    internal sealed class DeskStyle
    {
        internal readonly Appearance Look;
        internal readonly KeyFinish Letters, Modifiers, Accent, Action, Pressed;
        internal readonly Color Shell, Trim, Edge, Wheel, Tread;
        internal readonly bool Angular;

        internal static Color Rgb(int hex) { return Color.FromArgb(255, Color.FromArgb(hex)); }

        private DeskStyle(Appearance look, KeyFinish letters, KeyFinish modifiers, KeyFinish accent,
            KeyFinish action, KeyFinish pressed, int shell, int trim, int edge, int wheel, int tread)
        {
            Look = look;
            Letters = letters;
            Modifiers = modifiers;
            Accent = accent;
            Action = action;
            Pressed = pressed;
            Shell = Rgb(shell);
            Trim = Rgb(trim);
            Edge = Rgb(edge);
            Wheel = Rgb(wheel);
            Tread = Rgb(tread);
            Angular = look == Appearance.Devil || look == Appearance.Sigma;
        }

        internal KeyFinish Key(KeyGroup group)
        {
            switch (group)
            {
                case KeyGroup.Modifier: return Modifiers;
                case KeyGroup.Accent: return Accent;
                case KeyGroup.Action: return Action;
                default: return Letters;
            }
        }

        private static readonly DeskStyle Honey = new DeskStyle(Appearance.Original,
            new KeyFinish(0xfff9ec, 0xd4ae79, 0x4d3520), new KeyFinish(0xffe297, 0xd29946, 0x4d3520),
            new KeyFinish(0xcde49d, 0x819f53, 0x374225), new KeyFinish(0xffb077, 0xc6733c, 0x542c16),
            new KeyFinish(0xff9f54, 0xa85527, 0x4d2916), 0xffe7ae, 0xffce58, 0x9d6127, 0xc5d983, 0x58713c);

        private static readonly DeskStyle Halo = new DeskStyle(Appearance.Angel,
            new KeyFinish(0xfcfdff, 0x99b7d6, 0x354976), new KeyFinish(0xbaddff, 0x729bd0, 0x253f70),
            new KeyFinish(0xffdf8c, 0xc78b3d, 0x644325), new KeyFinish(0xc6c3ff, 0x9087cd, 0x433572),
            new KeyFinish(0x70caff, 0x4277ba, 0x102f62), 0xd2e9ff, 0xffdf85, 0x6381b4, 0xffecac, 0xba7c26);

        private static readonly DeskStyle Ember = new DeskStyle(Appearance.Devil,
            new KeyFinish(0x34303e, 0x130e1a, 0xffece6), new KeyFinish(0x862034, 0x400d22, 0xffefec),
            new KeyFinish(0xfa3d39, 0x881222, 0xfffafa), new KeyFinish(0xff9054, 0xc83c24, 0x44141c),
            new KeyFinish(0xffcc65, 0xef5223, 0x42121c), 0x382633, 0xff4238, 0x260f1f, 0xff754b, 0x990e20);

        private static readonly DeskStyle Blossom = new DeskStyle(Appearance.Pink,
            new KeyFinish(0xfff4f6, 0xd799ae, 0x66364f), new KeyFinish(0xffbfd3, 0xce7394, 0x6c304e),
            new KeyFinish(0xff94af, 0xb04571, 0x471329), new KeyFinish(0xd8c1ff, 0x9d74ca, 0x56306c),
            new KeyFinish(0xc21d57, 0x86113f, 0xffffff), 0xffcada, 0xff89af, 0xad4875, 0xff97bc, 0xb72f65);

        private static readonly DeskStyle Alloy = new DeskStyle(Appearance.Sigma,
            new KeyFinish(0x404957, 0x171c29, 0xf7fbff), new KeyFinish(0x202835, 0x0d141e, 0xffdb85),
            new KeyFinish(0xffc547, 0xb16b14, 0x332516), new KeyFinish(0xd4dce2, 0x697989, 0x20354a),
            new KeyFinish(0xffed98, 0xe7921c, 0x241c12), 0x414b59, 0xffc344, 0x111925, 0xffdc67, 0x9b601b);

        internal static DeskStyle For(Appearance look)
        {
            switch (look)
            {
                case Appearance.Angel: return Halo;
                case Appearance.Devil: return Ember;
                case Appearance.Pink: return Blossom;
                case Appearance.Sigma: return Alloy;
                default: return Honey;
            }
        }
    }
}

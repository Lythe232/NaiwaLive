using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using IconPath = System.Windows.Shapes.Path;

namespace NaiwaDesktop
{
    internal static class PetMenu
    {
        private static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>
        {
            { "大笑", "M1,8 A7,7 0 1 1 15,8 A7,7 0 1 1 1,8Z M4,6.6 Q5.4,4.4 6.7,6.6 M9.3,6.6 Q10.6,4.4 12,6.6 M4.5,9 L11.5,9 C10.5,13.6 5.5,13.6 4.5,9Z" },
            { "切换形象", "M2,5 L13,5 M10,2 L13,5 10,8 M14,11 L3,11 M6,8 L3,11 6,14" },
            { "装扮", "M5,3 L2,5 3,8 5,7 5,13 11,13 11,7 13,8 14,5 11,3 Q8,6 5,3Z" },
            { "大小", "M2,7 L2,2 7,2 M2,2 L6,6 M9,14 L14,14 14,9 M14,14 L10,10" },
            { "视线跟随", "M1.5,8 Q8,-1 14.5,8 Q8,17 1.5,8Z M8,5.7 A2.3,2.3 0 1 1 8,10.3 A2.3,2.3 0 1 1 8,5.7Z" },
            { "大笑音效", "M2,6 L5,6 8,3 8,13 5,10 2,10Z M10.5,6 Q13,8 10.5,10 M12.5,4 Q16,8 12.5,12" },
            { "总在最前面", "M6,2 L10,2 M6.5,2 L6.5,6 4,9 12,9 9.5,6 9.5,2 M8,9 L8,14" },
            { "回到屏幕右下角", "M2,8 L8,2.5 14,8 M4,7 L4,13.5 12,13.5 12,7 M7,13.5 L7,10 9,10 9,13.5" },
            { "隐藏", "M3,8 L13,8" },
            { "显示", "M3,8 L13,8 M8,3 L8,13" },
            { "退出", "M7,3 L3,3 3,13 7,13 M6,8 L14,8 M11,5 L14,8 11,11" },
            { "经典奶娃", "M4,7 C4,3 6,2 8,2 C10,2 12,3 12,7 C12,9 14,9 14,11 C14,14 2,14 2,11 C2,9 4,9 4,7Z M6,7 L6,7.4 M10,7 L10,7.4" },
            { "天使奶娃", "M8,3 A5,1.5 0 1 1 8,6 A5,1.5 0 1 1 8,3Z M8,8 L8,14 M5,11 L11,11" },
            { "恶魔奶娃", "M5,7 Q2,5 3,2 Q4,5 7,6 M11,7 Q14,5 13,2 Q12,5 9,6 M8,6 A4,4 0 1 1 8,14 A4,4 0 1 1 8,6Z" },
            { "奶粉", "M4,7 C4,3 6,2 8,2 C10,2 12,3 12,7 C12,9 14,9 14,11 C14,14 2,14 2,11 C2,9 4,9 4,7Z M6,7 L6,7.4 M10,7 L10,7.4 M7,9 Q8,10 9,9" },
            { "奶格玛", "M5.5,6 C5.5,2 10.5,2 10.5,6 C10.5,8 15,7 15,11 L12,13 L4,13 L1,11 C1,7 5.5,8 5.5,6Z M6.5,6 L6.5,6.4 M9.5,6 L9.5,6.4 M4,10 Q6,11 8,10 Q10,11 12,10" },
            { "套装", "M2,7 L14,7 14,14 2,14Z M1.5,4 L14.5,4 14.5,7 1.5,7Z M8,4 L8,14 M8,4 C2,-2 2,5 8,4 C14,-2 14,5 8,4Z" },
            { "单品", "M2,3 L7,3 14,10 10,14 3,7Z M5,5 L5.3,5" },
            { "绿领结", "M6,7 Q0,0 1,8 Q0,16 6,9 M10,7 Q16,0 15,8 Q16,16 10,9 M6,6 L10,6 10,10 6,10Z" },
            { "圆框眼镜", "M1,9 A3,3 0 1 0 7,9 A3,3 0 1 0 1,9 M9,9 A3,3 0 1 0 15,9 A3,3 0 1 0 9,9 M7,9 Q8,7 9,9 M1,9 L2,4 M15,9 L14,4" },
            { "全部卸下", "M8,2 A6,6 0 1 1 8,14 A6,6 0 1 1 8,2Z M4,12 L12,4" }
        };

        // Labels that borrow an existing outline instead of adding artwork.
        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
        {
            { "精选搭配", "套装" },
            { "我的搭配", "单品" },
            { "随机换装", "切换形象" }
        };

        internal static ContextMenu Create()
        {
            using (Stream markup = Assembly.GetExecutingAssembly().GetManifestResourceStream("Naiwa.PetMenu.xaml"))
            {
                var styles = (ResourceDictionary)XamlReader.Load(markup);
                return new ContextMenu { Resources = styles, Style = (Style)styles["PetContextMenu"], StaysOpen = false };
            }
        }

        internal static MenuItem Row(string label) { return new MenuItem { Header = label, Icon = IconFor(label) }; }

        internal static IconPath IconFor(string label)
        {
            string outline;
            string key;
            if (Aliases.TryGetValue(label, out key))
            {
                if (!Glyphs.TryGetValue(key, out outline)) return null;
            }
            else if (!Glyphs.TryGetValue(label, out outline)) return null;
            return new IconPath
            {
                Data = Geometry.Parse(outline), Stroke = Brushes.DarkOliveGreen, StrokeThickness = 1.35,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                Width = 15, Height = 15, Stretch = Stretch.Uniform, IsHitTestVisible = false
            };
        }
    }
}

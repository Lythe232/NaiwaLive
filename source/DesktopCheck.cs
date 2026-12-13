using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace NaiwaDesktop
{
    internal sealed partial class PetWindow
    {
        internal void QueueCheck(string output)
        {
            var ready = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            ready.Tick += delegate
            {
                ready.Stop();
                try
                {
                    CheckDesktop(output);
                    CheckDragCadence(output);
                }
                catch { Close(); throw; }
            };
            ready.Start();
        }

        private void CheckDesktop(string output)
        {
            D.Size normal = new D.Size(366, 340), large = new D.Size(549, 510);
            D.Point origin = new D.Point(-850, -164), press = new D.Point(-628, -34);
            D.Point scaled = ResizeDragOrigin(press, origin, normal, large);
            Require(scaled == new D.Point(-961, -229) && ResizeDragOrigin(press, scaled, large, normal) == origin,
                "drag anchor across 100% and 150% DPI");
            Require(FitWorkArea(new D.Point(-2000, -300), large, new D.Rectangle(-1920, -220, 1920, 1040))
                == new D.Point(-1920, -220), "left monitor at negative coordinates");
            Require(FitWorkArea(new D.Point(1240, -170), large, new D.Rectangle(0, -1080, 1440, 1040))
                == new D.Point(891, -550), "monitor above primary with taskbar");
            Require(FitWorkArea(scaled, normal, new D.Rectangle(0, 0, 1536, 816)) == D.Point.Empty,
                "secondary monitor disconnected");
            Require(IsVisible && keyboardOn && rawKeyboardOn && mouseOn, "desktop startup or input registration");
            if (!Topmost) ShowFromTray();
            D.Point initial = desktopOrigin;
            D.Size initialSize = animation.Size;
            var face = new D.Point(initial.X + initialSize.Width * 5 / 9, initial.Y + initialSize.Height * (TypingDesk.StageTop + 72) / TypingDesk.ArtHeight);
            var transparent = new D.Point(initial.X + 4, initial.Y + 4);
            Require(WindowAtPoint(face) == source.Handle && WindowAtPoint(transparent) != source.Handle,
                string.Format("opaque and transparent hit testing, pet={0} face={1} corner={2} foreground={3} active={4}",
                    source.Handle, WindowAtPoint(face), WindowAtPoint(transparent), GetForegroundWindow(), IsActive));

            CheckDragRecovery(face, output);
            CheckDirectDrag(output);
            bool pin = Topmost;
            TogglePin();
            Require(Topmost != pin && ((ReadStyles(source.Handle, -20) & 8) != 0) == Topmost, "topmost toggle");
            Require(picture.ContextMenu == petMenu, "the pet opens the complete settings menu");
            MenuItem sizes = petMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "大小"));
            MenuItem[] scaleOptions = sizes.Items.OfType<MenuItem>().ToArray();
            Require(scaleOptions.Select(item => item.Header).SequenceEqual(new object[] { "小", "中", "大" }),
                "the size submenu contains all three sizes");
            double newScale = preferences.Scale == .75 ? 1.3 : preferences.Scale == 1.3 ? 1 : .75;
            scaleOptions.Single(item => Equals(item.Tag, newScale)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(animation.Size != initialSize && surface.PixelHeight == animation.Size.Height, "resize and presentation");
            GoHome();
            D.Point corner = desktopOrigin;
            StartDrag(D.Point.Empty);
            ContinueDrag(new D.Point(-17, -19));
            FinishDrag(true);
            Require(desktopOrigin != corner && !animation.IsLaughing(clock.Elapsed.TotalSeconds) &&
                !animation.IsTapping(clock.Elapsed.TotalSeconds), "drag release does not trigger a gesture");
            StartDrag(D.Point.Empty);
            FinishDrag(false);
            Require(!animation.IsTapping(clock.Elapsed.TotalSeconds), "cancelled press does not tap");
            TapGesture? previousTap = null;
            for (int tap = 0; tap < 12; ++tap)
            {
                SendPetMessage(source.Handle, tap % 2 == 0 ? 0x0201 : 0x0203, new IntPtr(1), IntPtr.Zero);
                SendPetMessage(source.Handle, 0x0202, IntPtr.Zero, IntPtr.Zero);
                double now = clock.Elapsed.TotalSeconds;
                Require(animation.IsTapping(now) && !animation.IsLaughing(now) && !laughSound.Position.HasValue,
                    "single and repeated clicks give silent tap feedback");
                Require(animation.CurrentTap != previousTap, "consecutive taps should always be different");
                previousTap = animation.CurrentTap;
            }
            File.AppendAllText(output, "Click, double click, drag and cancelled press: OK\n");
            CheckWardrobeMigration(output);
            CheckDrawnPieces(output);
            // A hat, a pair of glasses and a collar belong to the form wearing
            // them. Dress the classic form first; the others start bare.
            SelectAppearance(Appearance.Original);
            Wear(new Outfit { Hat = Headwear.Santa, RoundGlasses = true, Neck = NeckAccessory.RedScarf });
            Require(animation.OutfitFor(Appearance.Original).Hat == Headwear.Santa && laughSound.Available,
                "outfit applied and embedded laugh loaded");
            ToggleLaughSound();
            SelectAppearance(Appearance.Devil);
            SelectAppearance(Appearance.Angel);
            MenuItem forms = petMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "切换形象"));
            MenuItem pink = forms.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "奶粉"));
            pink.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            MenuItem sigma = forms.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "奶格玛"));
            sigma.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            bool tracking = animation.FollowGaze;
            ToggleGaze();
            Require(animation.FollowGaze != tracking && animation.FollowGaze == preferences.FollowGaze, "gaze toggle");
            MenuItem wardrobeMenu = petMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "装扮"));
            Require(!petMenu.Items.OfType<MenuItem>().Any(item => Equals(item.Header, "关于与操作说明")),
                "the settings menu does not contain the help dialog");
            var removed = new object[] { "逗奶娃大笑", "绷住一下", "点头一下", "跟随键盘" };
            Require(!petMenu.Items.OfType<MenuItem>().Any(item => removed.Contains(item.Header)), "other expressions stay automatic");
            MenuItem[] wardrobeGroups = wardrobeMenu.Items.OfType<MenuItem>().ToArray();
            Require(wardrobeGroups.Length == 6 && wardrobeMenu.Items.Count == 7 &&
                Equals(wardrobeGroups[0].Header, "套装") &&
                wardrobeGroups[0].Items.OfType<MenuItem>().Any(item => Equals(item.Header, "圣诞套装")) &&
                Equals(wardrobeGroups[1].Header, "单品") &&
                wardrobeGroups[1].Items.OfType<MenuItem>().Any(item => Equals(item.Header, "圣诞帽")) &&
                wardrobeGroups[1].Items.OfType<MenuItem>().Any(item => Equals(item.Header, "星月睡帽")) &&
                Equals(wardrobeGroups[2].Header, "精选搭配") && Equals(wardrobeGroups[3].Header, "我的搭配") &&
                Equals(wardrobeGroups[4].Header, "随机换装") && Equals(wardrobeGroups[5].Header, "全部卸下"),
                "wardrobe groups, curated looks, saved looks and random wearing");
            // Five curated looks reuse the existing pieces, show a piece as the
            // preview and tick the combination that is actually worn.
            MenuItem[] curatedPicks = wardrobeGroups[2].Items.OfType<MenuItem>().ToArray();
            var curatedNames = new[] { "草莓奶糖", "月光学者", "冬日小熊", "森林邮差", "星夜派对" };
            var curatedLooks = new[]
            {
                new Outfit { Hat = Headwear.Berry, Neck = NeckAccessory.Cloud },
                new Outfit { Hat = Headwear.Wizard, Neck = NeckAccessory.Sailor, RoundGlasses = true },
                new Outfit { Hat = Headwear.Bear, Neck = NeckAccessory.RedScarf },
                new Outfit { Hat = Headwear.Ranger, Neck = NeckAccessory.GreenBow, RoundGlasses = true },
                new Outfit { Hat = Headwear.Sleep, Neck = NeckAccessory.Mantle }
            };
            Require(curatedPicks.Length == curatedNames.Length &&
                curatedPicks.Select(item => item.Header).SequenceEqual(curatedNames.Cast<object>()) &&
                curatedPicks.All(item => item.Icon != null), "five curated looks in order, each with a piece preview");
            Require(wardrobeGroups[1].Items.Count == 2 * OutfitSet.All.Length + 2,
                "curated looks do not add single pieces");
            // The three painted sets reach both lists once each and bring the
            // wardrobe to ten looks and twenty-two single pieces.
            var drawnSets = new[] { "雨后小蛙", "胡萝卜兔", "焦糖布丁" };
            var drawnPieces = new[] { "蛙眼渔夫帽", "柠檬雨披领", "折耳兔耳帽", "薄荷蝴蝶结", "焦糖布丁帽", "奶油花边领" };
            Require(wardrobeGroups[0].Items.Count == OutfitSet.All.Length &&
                drawnSets.All(name => wardrobeGroups[0].Items.OfType<MenuItem>()
                    .Single(row => Equals(row.Header, name)).Icon != null),
                "three painted sets appear in the gallery with a painted preview");
            Require(wardrobeGroups[1].Items.Count == 22 &&
                drawnPieces.All(name => wardrobeGroups[1].Items.OfType<MenuItem>()
                    .Count(row => Equals(row.Header, name)) == 1),
                "six painted single pieces appear once each in the pieces flyout");
            for (int i = 0; i < curatedPicks.Length; ++i)
            {
                curatedPicks[i].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Require(preferences.Outfit.Matches(curatedLooks[i]) &&
                    animation.OutfitFor(preferences.Appearance).Matches(curatedLooks[i]) &&
                    curatedPicks[i].IsChecked &&
                    curatedPicks.Where(item => item != curatedPicks[i]).All(item => !item.IsChecked),
                    "curated look worn and ticked: " + curatedNames[i]);
            }
            // Random wearing draws only from the ten sets and five curated
            // looks, and never hands back the look that is already on.
            var pool = new List<Outfit>();
            foreach (OutfitSet set in OutfitSet.All) pool.Add(set.Wear());
            foreach (CuratedSet set in CuratedSet.All) pool.Add(set.Outfit);
            Require(pool.Count == 15 && OutfitSet.All.Length == 10 && CuratedSet.All.Length == 5 &&
                pool.All(item => OutfitNames.Of(item).Length <= 12),
                "fifteen candidate looks named short enough for the narrow flyout");
            Outfit beforeRandom = preferences.Outfit;
            for (int i = 0; i < 24; ++i)
            {
                wardrobeGroups[4].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Outfit picked = preferences.Outfit;
                Require(!picked.Matches(beforeRandom) && pool.Any(item => item.Matches(picked)) &&
                    animation.OutfitFor(preferences.Appearance).Matches(picked),
                    "random wearing changes the look and stays among the fifteen");
                beforeRandom = picked;
            }
            // Independent wardrobe: the devil form wears, unloads and restores
            // its own set without disturbing the classic form's Santa set.
            MenuItem strip = wardrobeMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "全部卸下"));
            Outfit wizard = OutfitSet.All.Single(set => set.Hat == Headwear.Wizard).Wear();
            SelectAppearance(Appearance.Devil);
            Wear(wizard);
            Require(animation.OutfitFor(Appearance.Devil).Hat == Headwear.Wizard &&
                animation.OutfitFor(Appearance.Devil).Neck == NeckAccessory.Mantle, "the devil form wears its own set");
            Require(animation.OutfitFor(Appearance.Original).Hat == Headwear.Santa &&
                animation.OutfitFor(Appearance.Original).RoundGlasses &&
                animation.OutfitFor(Appearance.Original).Neck == NeckAccessory.RedScarf,
                "dressing one form leaves the classic set untouched");
            // Switching away and back must restore the stored set, and the
            // renderer must keep resolving clothes per displayed form.
            SelectAppearance(Appearance.Original);
            Require(animation.OutfitFor(Appearance.Original).Hat == Headwear.Santa &&
                animation.OutfitFor(Appearance.Devil).Hat == Headwear.Wizard,
                "a switch keeps both stored outfits apart");
            SelectAppearance(Appearance.Devil);
            Require(animation.OutfitFor(Appearance.Devil).Hat == Headwear.Wizard &&
                animation.OutfitFor(Appearance.Devil).Neck == NeckAccessory.Mantle, "switching back restores the devil set");
            strip.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(!animation.OutfitFor(Appearance.Devil).WearsHat && !animation.OutfitFor(Appearance.Devil).RoundGlasses &&
                animation.OutfitFor(Appearance.Devil).Neck == NeckAccessory.None, "unload clears only the current form");
            Require(animation.OutfitFor(Appearance.Original).Hat == Headwear.Santa &&
                animation.OutfitFor(Appearance.Original).Neck == NeckAccessory.RedScarf, "unload leaves the classic set");
            lastSave.GetAwaiter().GetResult();
            var reopened = new DesktopPreferences(profile);
            Require(reopened.OutfitFor(Appearance.Original).Hat == Headwear.Santa &&
                reopened.OutfitFor(Appearance.Original).RoundGlasses &&
                reopened.OutfitFor(Appearance.Original).Neck == NeckAccessory.RedScarf &&
                !reopened.HasOutfit(Appearance.Devil), "each form's wardrobe survives a restart");
            SelectAppearance(Appearance.Sigma);
            var selection = new Stopwatch();
            var previous = preferences.Outfit;
            foreach (OutfitSet set in OutfitSet.All)
            {
                var preset = wardrobeGroups[0].Items.OfType<MenuItem>().Single(item => Equals(item.Header, set.Name));
                selection.Start();
                preset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                selection.Stop();
                Require(redrawRequested && animation.OutfitFor(preferences.Appearance).Hat == set.Hat, "outfit queued for next frame");
                lastSave.GetAwaiter().GetResult();
                var saved = new DesktopPreferences(profile).Outfit;
                Require(preset.Icon != null && saved.Hat == set.Hat && saved.Neck == set.Collar, "preset saved: " + set.Name);
                var piece = wardrobeGroups[1].Items.OfType<MenuItem>().Single(item => Equals(item.Header, set.HatName));
                selection.Start();
                piece.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                selection.Stop();
                Require(!animation.OutfitFor(preferences.Appearance).WearsHat &&
                    animation.OutfitFor(preferences.Appearance).Neck == set.Collar, "individual hat removal");
            }
            wardrobeClickMs = selection.Elapsed.TotalMilliseconds / (2 * OutfitSet.All.Length);
            Wear(previous);
            lastSave.GetAwaiter().GetResult();
            var stored = new DesktopPreferences(profile);
            Require(stored.Location == desktopOrigin && stored.Pin == Topmost &&
                stored.Scale == preferences.Scale && stored.LaughWithSound == preferences.LaughWithSound && stored.FollowGaze == animation.FollowGaze &&
                stored.Appearance == Appearance.Sigma && Same(stored.OutfitFor(Appearance.Sigma), previous) &&
                stored.OutfitFor(Appearance.Original).Hat == Headwear.Santa && stored.OutfitFor(Appearance.Original).RoundGlasses &&
                stored.OutfitFor(Appearance.Original).Neck == NeckAccessory.RedScarf &&
                !stored.HasOutfit(Appearance.Devil), "preferences round trip with one wardrobe per form");
            CheckFavorites(output, wardrobeGroups[3], strip);
            ToggleLaughSound();
        }

        // Saved looks: three per form, no duplicates, kept across a form switch
        // and a restart, and removed one at a time. Unloading the outfit keeps
        // them, and every row the flyout shows stays a flat choice row.
        private void CheckFavorites(string output, MenuItem mine, MenuItem strip)
        {
            Func<MenuItem> collectRow = () => (MenuItem)mine.Items[0];
            // The isolated test profile can be seeded with existing favorites.
            SelectAppearance(Appearance.Original);
            while (preferences.Favorites(Appearance.Original).Count > 0)
                preferences.RemoveFavorite(Appearance.Original, 0);
            while (preferences.Favorites(Appearance.Devil).Count > 0)
                preferences.RemoveFavorite(Appearance.Devil, 0);
            FillFavorites();
            Wear(new Outfit());
            Require(mine.Items.Count == 1 && !collectRow().IsEnabled && Equals(collectRow().Header, "先选一套穿搭"),
                "an empty look cannot be saved");
            var santaSet = new Outfit { Hat = Headwear.Santa, Neck = NeckAccessory.RedScarf };
            var berrySet = new Outfit { Hat = Headwear.Berry, Neck = NeckAccessory.Cloud };
            var scholarSet = new Outfit { Hat = Headwear.Wizard, Neck = NeckAccessory.Sailor, RoundGlasses = true };
            Wear(santaSet);
            Require(collectRow().IsEnabled && Equals(collectRow().Header, "收藏当前穿搭"), "the worn look can be saved");
            collectRow().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Favorites(Appearance.Original).Count == 1 &&
                !collectRow().IsEnabled && Equals(collectRow().Header, "这套已经收藏"), "the same look is stored once");
            var firstSavedRow = (MenuItem)mine.Items[2];
            Wear(berrySet);
            Require(ReferenceEquals(firstSavedRow, mine.Items[2]) && !firstSavedRow.IsChecked &&
                collectRow().IsEnabled, "a change of clothes updates existing favorite controls");
            collectRow().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Wear(scholarSet);
            collectRow().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Favorites(Appearance.Original).Count == 3,
                "three looks are kept and named after the worn combination");
            Require(!collectRow().IsEnabled && Equals(collectRow().Header, "已满 3 套，先移除一套"),
                "a full shelf asks for a removal instead of overwriting");
            collectRow().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Favorites(Appearance.Original).Count == 3 && preferences.Outfit.Matches(scholarSet),
                "a refused save keeps the stored looks and the worn look");
            MenuItem[] rows = mine.Items.OfType<MenuItem>().ToArray();
            Require(mine.Items.Count == 9 && rows.Length == 7 &&
                Equals(rows[1].Header, "圣诞套装") && Equals(rows[2].Header, "草莓奶糖") && Equals(rows[3].Header, "月光学者") &&
                Equals(rows[4].Header, "移除 圣诞套装") && Equals(rows[6].Header, "移除 月光学者") &&
                !rows[1].IsChecked && rows[3].IsChecked && rows[3].Icon != null,
                "saved rows show the names, the worn tick and one removal each");
            // Each form keeps its own shelf.
            SelectAppearance(Appearance.Devil);
            Require(preferences.Favorites(Appearance.Devil).Count == 0 && mine.Items.Count == 1 && !collectRow().IsEnabled,
                "another form starts with an empty shelf");
            Wear(new Outfit { Hat = Headwear.Bear, Neck = NeckAccessory.Honey });
            collectRow().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Favorites(Appearance.Devil).Count == 1 && mine.Items.Count == 5,
                "the second form saves its own look");
            SelectAppearance(Appearance.Original);
            Require(preferences.Favorites(Appearance.Original).Count == 3 && mine.Items.Count == 9,
                "switching back restores the first form's shelf");
            lastSave.GetAwaiter().GetResult();
            var shelf = new DesktopPreferences(profile);
            var kept = shelf.Favorites(Appearance.Original);
            Require(kept.Count == 3 && Same(kept[0], santaSet) && Same(kept[1], berrySet) &&
                Same(kept[2], scholarSet) && shelf.Favorites(Appearance.Devil).Count == 1,
                "saved looks survive a restart in order");
            // Wearing a saved look and removing one are both single clicks.
            mine.Items.OfType<MenuItem>().First(item => Equals(item.Header, "圣诞套装"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Outfit.Matches(santaSet) &&
                mine.Items.OfType<MenuItem>().First(item => Equals(item.Header, "圣诞套装")).IsChecked,
                "clicking a saved look wears it and ticks it");
            mine.Items.OfType<MenuItem>().First(item => Equals(item.Header, "移除 草莓奶糖"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Favorites(Appearance.Original).Count == 2 &&
                !mine.Items.OfType<MenuItem>().Any(item => Equals(item.Header, "草莓奶糖")) &&
                mine.Items.OfType<MenuItem>().Any(item => Equals(item.Header, "圣诞套装")),
                "one saved look can be removed on its own");
            lastSave.GetAwaiter().GetResult();
            Require(new DesktopPreferences(profile).Favorites(Appearance.Original).Count == 2, "the removal survives a restart");
            strip.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(preferences.Outfit.Empty && preferences.Favorites(Appearance.Original).Count == 2 &&
                mine.Items.Count == 7, "unloading the outfit keeps the saved looks");
            SelectAppearance(Appearance.Sigma);
            File.AppendAllText(output, "Saved looks: save, duplicate, full, switch, restart and removal OK\n");
        }

        // The painted pieces arrive as real layers: a 400x224 premultiplied
        // canvas, a filled silhouette that stays inside it, and a brim that
        // stops above the eye line at v=116 so the face is never covered. Three
        // different silhouettes show they are drawn, not recycled vector art.
        private void CheckDrawnPieces(string output)
        {
            var hats = new[] { Headwear.Frog, Headwear.Carrot, Headwear.Pudding };
            var necks = new[] { NeckAccessory.RainCape, NeckAccessory.MintBow, NeckAccessory.Custard };
            var boxes = new List<D.Rectangle>();
            foreach (Headwear hat in hats)
            {
                using (D.Bitmap art = DrawnWardrobe.Hat(hat))
                {
                    Require(art != null && art.Width == DrawnWardrobe.PixelWidth &&
                        art.Height == DrawnWardrobe.PixelHeight &&
                        art.PixelFormat == D.Imaging.PixelFormat.Format32bppPArgb,
                        "a painted hat keeps the wardrobe canvas: " + hat);
                    int top, bottom, left, right, filled;
                    AlphaBounds(art, out top, out bottom, out left, out right, out filled);
                    boxes.Add(D.Rectangle.FromLTRB(left, top, right, bottom));
                    Require(top >= 2 && bottom <= 218 && left >= 4 && right <= 396 && filled > 3000,
                        string.Format("a painted hat fits its canvas: {0} top={1} bottom={2} left={3} right={4} filled={5}",
                            hat, top, bottom, left, right, filled));
                }
            }
            Require(!boxes[0].Equals(boxes[1]) && !boxes[1].Equals(boxes[2]) && !boxes[0].Equals(boxes[2]),
                "the three painted hats have three different silhouettes");
            foreach (NeckAccessory neck in necks)
            {
                using (D.Bitmap art = DrawnWardrobe.Collar(neck))
                {
                    Require(art != null && art.Width == DrawnWardrobe.PixelWidth &&
                        art.Height == DrawnWardrobe.PixelHeight,
                        "a painted collar keeps the wardrobe canvas: " + neck);
                    int top, bottom, left, right, filled;
                    AlphaBounds(art, out top, out bottom, out left, out right, out filled);
                    Require(top >= 2 && bottom <= 218 && left >= 4 && right <= 396 && filled > 3000,
                        string.Format("a painted collar fits its canvas: {0} top={1} bottom={2} left={3} right={4} filled={5}",
                            neck, top, bottom, left, right, filled));
                }
            }
            Require(DrawnWardrobe.Hat(Headwear.Santa) == null &&
                DrawnWardrobe.Collar(NeckAccessory.RedScarf) == null,
                "the painted wardrobe never stands in for a vector piece");
            File.AppendAllText(output, "Painted wardrobe: three hats and three collars inside their canvas OK\n");
        }

        // Sample every second pixel: the pieces are large smooth shapes, so a
        // quarter of the samples already pins the silhouette down.
        private static void AlphaBounds(D.Bitmap art, out int top, out int bottom,
            out int left, out int right, out int filled)
        {
            top = art.Height;
            bottom = -1;
            left = art.Width;
            right = -1;
            filled = 0;
            for (int y = 0; y < art.Height; y += 2)
            {
                for (int x = 0; x < art.Width; x += 2)
                {
                    if (art.GetPixel(x, y).A < 128) continue;
                    filled++;
                    if (y < top) top = y;
                    if (y > bottom) bottom = y;
                    if (x < left) left = x;
                    if (x > right) right = x;
                }
            }
        }

        // A 0.1.1 profile stored one outfit for the form in use. Upgrading must
        // keep that outfit on that form and leave the other four undressed.
        // The profile is written to a fresh folder beside the report and kept,
        // so the migrated settings.ini can be inspected after the run.
        private void CheckWardrobeMigration(string output)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(parent);
            string folder = Path.Combine(parent, "wardrobe-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "settings.ini"), new[]
            {
                "location=", "scale=1", "pin=True", "followGaze=True", "laughSound=True",
                "hat=Santa", "roundGlasses=True", "neck=RedScarf", "appearance=Devil"
            });
            var upgraded = new DesktopPreferences(folder);
            Require(upgraded.Appearance == Appearance.Devil &&
                upgraded.OutfitFor(Appearance.Devil).Hat == Headwear.Santa &&
                upgraded.OutfitFor(Appearance.Devil).RoundGlasses &&
                upgraded.OutfitFor(Appearance.Devil).Neck == NeckAccessory.RedScarf,
                "the first upgrade keeps the old outfit on the active form");
            foreach (Appearance look in new[] { Appearance.Original, Appearance.Angel, Appearance.Pink, Appearance.Sigma })
                Require(!upgraded.HasOutfit(look), "the first upgrade leaves " + look + " undressed");
            Action save = upgraded.PrepareSave();
            save();
            var restarted = new DesktopPreferences(folder);
            Require(restarted.Appearance == Appearance.Devil &&
                restarted.OutfitFor(Appearance.Devil).Hat == Headwear.Santa &&
                restarted.OutfitFor(Appearance.Devil).Neck == NeckAccessory.RedScarf &&
                !restarted.HasOutfit(Appearance.Original) && !restarted.HasOutfit(Appearance.Sigma),
                "the upgraded profile reloads one record per form");
            File.WriteAllLines(Path.Combine(folder, "settings.ini"), new[]
            {
                "appearance=Pink", "hat=Carrot", "neck=MintBow", "roundGlasses=True",
                "outfit.Pink.hat=Santa,Sleep", "outfit.Pink.neck=None", "outfit.Pink.glasses=broken"
            });
            var partial = new DesktopPreferences(folder);
            Require(partial.Outfit.Hat == Headwear.Carrot && partial.Outfit.Neck == NeckAccessory.None &&
                partial.Outfit.RoundGlasses && !partial.HasOutfit(Appearance.Devil),
                "a malformed field cannot clear other legacy clothing or combine enum values");
            File.AppendAllText(output, "Wardrobe migration and per-form storage: OK (" + folder + ")\n");
        }

        private static bool Same(Outfit a, Outfit b)
        {
            return a.Hat == b.Hat && a.Neck == b.Neck && a.RoundGlasses == b.RoundGlasses;
        }

        // Use a second non-topmost window and messages to the test pet only.
        // The real cursor and physical buttons never move during this check.
        private void CheckDragRecovery(D.Point face, string output)
        {
            bool pinned = Topmost;
            D.Point origin = desktopOrigin;
            var readButton = primaryHeld;
            var other = new Window { ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, Width = 64, Height = 64, Background = Brushes.Beige };
            try
            {
                if (Topmost) TogglePin();
                other.Show();
                IntPtr cover = new WindowInteropHelper(other).Handle;
                IntPtr pet = source.Handle;
                Action obscure = delegate
                {
                    Require(BringAbovePeers(cover, IntPtr.Zero, face.X - 30, face.Y - 30, 60, 60, 0x10) &&
                        WindowAtPoint(face) == cover, "a normal window covers the unpinned pet");
                };
                obscure();
                Require(SendPetMessage(pet, 0x21, pet, new IntPtr(0x02010001)).ToInt32() == 1,
                    "an unpinned click permits normal foreground activation");
                primaryHeld = () => true;
                SendPetMessage(pet, 0x0201, new IntPtr(1), IntPtr.Zero);
                Require(downAt.HasValue && WindowAtPoint(face) == pet && !Topmost && (ReadStyles(pet, -20) & 8) == 0,
                    "press raises an unpinned pet without pinning it");
                var press = downAt.Value;
                if (GetCapture() == pet) ReleaseCapture();
                SampleDrag(new D.Point(press.X - 28, press.Y - 17));
                Require(downAt.HasValue && wasDragged && desktopOrigin.X == origin.X - 28,
                    "drag survives losing capture outside the pet");
                primaryHeld = () => false;
                SampleDrag(new D.Point(press.X - 44, press.Y - 21));
                EndPointer(press);
                Require(!downAt.HasValue && !dragWatch.IsEnabled && !animation.IsLaughing(clock.Elapsed.TotalSeconds),
                    "a missed release ends once without starting laughter");
                Place(origin, true);
                obscure();
                ShowFromTray();
                Require(WindowAtPoint(face) == pet && desktopOrigin == origin && !Topmost,
                    "single tray click restores normal z-order and position");
                obscure();
                TogglePin();
                Require(SendPetMessage(pet, 0x21, pet, new IntPtr(0x02010001)).ToInt32() == 3,
                    "pinned clicks leave keyboard focus alone");
                for (int i = 0; i < 6; ++i)
                {
                    primaryHeld = () => true;
                    SendPetMessage(pet, i % 2 == 0 ? 0x0201 : 0x0203, new IntPtr(1), IntPtr.Zero);
                    Require(downAt.HasValue, "repeated mouse press starts a drag");
                    press = downAt.Value;
                    if (GetCapture() == pet) ReleaseCapture();
                    SampleDrag(new D.Point(press.X - 22, press.Y - 15));
                    EndPointer(new D.Point(press.X - 24, press.Y - 17));
                    Require(!downAt.HasValue && !dragWatch.IsEnabled && GetCapture() != pet &&
                        !animation.IsLaughing(clock.Elapsed.TotalSeconds), "subsequent drag after capture loss");
                    Place(origin, true);
                }
                File.WriteAllText(output, "Unpinned raise, re-cover, tray recovery, lost capture and repeated drags: OK\n");
            }
            finally
            {
                primaryHeld = readButton;
                FinishDrag(false);
                other.Close();
                if (Topmost != pinned) TogglePin();
            }
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendPetMessage(IntPtr target, int message, IntPtr wParam, IntPtr lParam);

        // Synchronous messages deliberately leave no opportunity for a render or timer tick.
        private void CheckDirectDrag(string output)
        {
            var readCursor = samplePointer;
            var readButton = primaryHeld;
            var origin = desktopOrigin;
            var press = new D.Point(origin.X + 90, origin.Y + 100);
            var pointer = press;
            var pet = source.Handle;
            try
            {
                samplePointer = () => pointer;
                primaryHeld = () => true;
                BeginPointer(press);
                int threshold = Math.Max(1, dragThreshold.Width / 2);
                pointer.X -= threshold - 1;
                SendPetMessage(pet, 0x0200, new IntPtr(1), IntPtr.Zero);
                Require(!wasDragged && desktopOrigin == origin, "click jitter stays below drag threshold");
                pointer.X--;
                SendPetMessage(pet, 0x0200, new IntPtr(1), IntPtr.Zero);
                Require(wasDragged && desktopOrigin.X == origin.X - threshold,
                    "first drag move updates position before the next animation frame");
                var watch = Stopwatch.StartNew();
                for (int i = 1; i <= 48; i++)
                {
                    pointer = new D.Point(press.X - 2 * i, press.Y - i);
                    SendPetMessage(pet, 0x0200, new IntPtr(1), IntPtr.Zero);
                    var corner = PointToScreen(new Point(0, 0));
                    Require(Math.Abs(corner.X - (origin.X - 2 * i)) < 1 &&
                        Math.Abs(corner.Y - (origin.Y - i)) < 1, "window stays anchored between frames");
                }
                watch.Stop();
                EndPointer(pointer);
                Require(!downAt.HasValue && !animation.IsTapping(clock.Elapsed.TotalSeconds),
                    "a quick drag never becomes a tap");
                Place(origin, true);
                BeginPointer(press);
                Require(wasDragged && desktopOrigin.X == origin.X - 96, "press catches up with cursor movement");
                FinishDrag(false);
                File.AppendAllText(output, string.Format("48 synchronous drag moves in {0:F2} ms, anchor OK\n",
                    watch.Elapsed.TotalMilliseconds));
            }
            finally
            {
                samplePointer = readCursor;
                primaryHeld = readButton;
                FinishDrag(false);
                Place(origin, true);
            }
        }

        // Exercise the actual composition callback and HWND, without moving the system cursor.
        private void CheckDragCadence(string output)
        {
            double start = clock.Elapsed.TotalSeconds;
            D.Point origin = desktopOrigin, current = D.Point.Empty;
            D.Size originalSize = animation.Size;
            int frames = 0;
            var readCursor = samplePointer;
            var readButton = primaryHeld;
            primaryHeld = () => true;
            StartDrag(D.Point.Empty);
            samplePointer = delegate
            {
                double phase = (clock.Elapsed.TotalSeconds - start) * 7;
                current = new D.Point(-105 + (int)(90 * Math.Cos(phase)), -55 + (int)(48 * Math.Sin(phase)));
                frames++;
                return current;
            };
            EventHandler check = null;
            check = delegate
            {
                double elapsed = clock.Elapsed.TotalSeconds - start;
                if (elapsed < .85) return;
                CompositionTarget.Rendering -= check;
                samplePointer = readCursor;
                primaryHeld = readButton;
                try
                {
                    Require(frames > 2 && wasDragged && originalSize == animation.Size &&
                        desktopOrigin.X == origin.X + current.X && desktopOrigin.Y == origin.Y + current.Y,
                        "drag follows latest sampled position without resizing");
                    ContinueDrag(new D.Point(-20, -30));
                    FinishDrag(true);
                    Require(desktopOrigin.X == origin.X - 20 && desktopOrigin.Y == origin.Y - 30 &&
                        !animation.IsLaughing(clock.Elapsed.TotalSeconds), "final release position");
                    File.AppendAllText(output, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Drag sampled {0} positions over {1:F2}s, final placement OK\n", frames, elapsed));
                    CheckAnimationCadence(output);
                }
                catch { Close(); throw; }
            };
            CompositionTarget.Rendering += check;
        }

        private void CheckAnimationCadence(string output)
        {
            int firstFrame = presentedFrames;
            double start = clock.Elapsed.TotalSeconds;
            var laugh = petMenu.Items.OfType<MenuItem>().Single(row => Equals(row.Header, "大笑"));
            bool sound = preferences.LaughWithSound;
            preferences.LaughWithSound = false;
            try { laugh.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
            finally { preferences.LaughWithSound = sound; }
            Require(animation.IsLaughing(clock.Elapsed.TotalSeconds) && !laughSound.Position.HasValue,
                "the laugh command works with sound off");
            File.AppendAllText(output, "Menu laughter with sound off: OK\n");
            var sample = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            sample.Tick += delegate
            {
                sample.Stop();
                try
                {
                    double seconds = clock.Elapsed.TotalSeconds - start;
                    Require(rendering && presentedFrames > firstFrame + 2, "display-synchronized animation frames");
                    Require(animation.Appearance == Appearance.Sigma, "NaiGema selected from the menu");
                    File.AppendAllText(output, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "NaiGema animation presented {0:F1} frames/s over {1:F2}s\n",
                        (presentedFrames - firstFrame) / seconds, seconds));
                    animation.CancelLaugh();
                    CheckBackgroundTyping(output);
                }
                catch { Close(); throw; }
            };
            sample.Start();
        }

        private async void CheckBackgroundTyping(string output)
        {
            bool pinned = Topmost;
            try
            {
                using (var host = new System.Windows.Forms.Form { ShowInTaskbar = false,
                    StartPosition = System.Windows.Forms.FormStartPosition.Manual,
                    Location = new D.Point(desktopOrigin.X + 12, desktopOrigin.Y + 12),
                    ClientSize = new D.Size(130, 72), Text = "Desktop check" })
                {
                    var list = new System.Windows.Forms.ListView { Dock = System.Windows.Forms.DockStyle.Fill,
                        View = System.Windows.Forms.View.LargeIcon };
                    host.Controls.Add(list);
                    var icon = list.Items.Add("Test");
                    host.Show();
                    foreach (bool pin in new[] { false, true })
                    {
                        if (Topmost != pin) TogglePin();
                        host.Activate();
                        list.Focus();
                        icon.Selected = icon.Focused = true;
                        await Task.Delay(80);
                        Require(list.Focused && icon.Selected && !IsActive, "focus on another window's icon");
                        Require(KeyboardInput.HasKeyboardSink(source.Handle), "background subscription present");
                        // Simulate lost registration and a compositor that has
                        // stopped giving a background window render callbacks.
                        Require(KeyboardInput.Subscribe(source.Handle, KeyboardInput.KeyboardUsage, false)
                            && !KeyboardInput.HasKeyboardSink(source.Handle), "test subscription interruption");
                        nextInputCheck = 0;
                        CompositionTarget.Rendering -= OnCompositionFrame;
                        try
                        {
                            await Task.Delay(100);
                            Require(KeyboardInput.HasKeyboardSink(source.Handle), "background keyboard restored");
                            int frames = presentedFrames;
                            int scan = pin ? 0x1e : 0x26;
                            ApplyInput(new InputChange { Key = scan });
                            await Task.Delay(95);
                            Require(animation.ShowsKeyReach(scan, clock.Elapsed.TotalSeconds),
                                "key is lit and hand has moved toward it");
                            Require(presentedFrames > frames && list.Focused && icon.Selected && !IsActive,
                                "background typing presents a frame without taking focus");
                        }
                        finally { if (rendering) CompositionTarget.Rendering += OnCompositionFrame; }
                        File.AppendAllText(output, "Icon focus, registration recovery, key light and hand motion OK, pinned=" + pin + "\n");
                    }
                }
                if (Topmost != pinned) TogglePin();
                CheckPetMenu(output);
            }
            catch { Close(); throw; }
        }

        private void CheckPetMenu(string output)
        {
            ContextMenu menu = picture.ContextMenu;
            // Keep the real pointer off the rows while the test supplies its own
            // enter/leave events. Exercise flyouts on either side of the menu.
            var work = System.Windows.Forms.Screen.FromPoint(samplePointer()).WorkingArea;
            menu.HorizontalOffset = (samplePointer().X < work.Left + work.Width / 2 ? 1 : -1) *
                work.Width / source.CompositionTarget.TransformToDevice.M11 * .75;
            menu.PlacementTarget = picture;
            menu.IsOpen = true;
            MenuItem sizes = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "大小"));
            var ready = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            ready.Tick += async delegate
            {
                ready.Stop();
                try
                {
                    Require(menu.IsOpen && PresentationSource.FromVisual(menu) != null, "full pet menu opened");
                    IntPtr top = ((HwndSource)PresentationSource.FromVisual(menu)).Handle;
                    bool pinned = Topmost;
                    foreach (bool pin in new[] { true, false })
                    {
                        if (Topmost != pin) TogglePin();
                        // Force an inverted order, as when the pet is raised
                        // just after WPF has opened the popup.
                        BringAbovePeers(top, new IntPtr(-2), 0, 0, 0, 0, 0x0213);
                        if (pin) BringAbovePeers(source.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0213);
                        CheckMenuOrder();
                        Require(WindowAbove(top, source.Handle) && ((ReadStyles(source.Handle, -20) & 8) != 0) == pin,
                            "popup order follows the pet without changing pin");
                    }
                    if (Topmost != pinned) TogglePin();
                    CheckMenuOrder();
                    File.AppendAllText(output, "Root menu z-order recovery pinned and unpinned OK\n");
                    await CheckMenuSweep(output);
                    sizes.IsSubmenuOpen = true;
                    var sizeReady = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                    sizeReady.Tick += delegate
                    {
                        sizeReady.Stop();
                        try
                        {
                            MenuItem[] selected = sizes.Items.OfType<MenuItem>().Where(item => item.IsChecked).ToArray();
                            Require(sizes.IsSubmenuOpen && selected.Length == 1 && Equals(selected[0].Tag, preferences.Scale),
                                string.Format("size submenu shows the current scale (open={0}, count={1}, active={2})",
                                    sizes.IsSubmenuOpen, selected.Length, string.Join(",", menu.Items.OfType<MenuItem>()
                                    .Where(row => row.IsSubmenuOpen).Select(row => row.Header.ToString()))));
                            var popup = (Popup)sizes.Template.FindName("PART_Popup", sizes);
                            Require(popup.IsOpen && !DismissForPointer(MouseTransitions.LeftDown, ScreenCenter((FrameworkElement)popup.Child)),
                                "clicking inside a detached submenu does not close its parent");
                            var outside = new D.Point(desktopOrigin.X - 2500, desktopOrigin.Y - 2500);
                            Require(DismissForPointer(MouseTransitions.RightDown, outside) && !menu.IsOpen && !sizes.IsSubmenuOpen,
                                "an outside click dismisses the pet menu and its submenu");
                            OpenTrayMenu();
                            CheckMenu(output);
                        }
                        catch { Close(); throw; }
                    };
                    sizeReady.Start();
                }
                catch { Close(); throw; }
            };
            ready.Start();
        }

        private async Task CheckMenuSweep(string output)
        {
            var originalPointer = samplePointer;
            MenuItem previous = null;
            Action<MenuItem> enter = delegate(MenuItem next)
            {
                if (previous != null)
                    previous.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                        { RoutedEvent = Mouse.MouseLeaveEvent });
                previous = next;
                if (next != null)
                    next.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                        { RoutedEvent = Mouse.MouseEnterEvent });
            };
            var root = petMenu.Items.OfType<MenuItem>().ToArray();
            var wardrobe = root.Single(row => Equals(row.Header, "装扮"));
            var groups = wardrobe.Items.OfType<MenuItem>().ToArray();
            try
            {
                var forms = root.Single(row => Equals(row.Header, "切换形象"));
                var sizes = root.Single(row => Equals(row.Header, "大小"));
                foreach (var target in new[] { wardrobe, groups[0], groups[1], groups[0], sizes, wardrobe, forms })
                {
                    var center = ScreenCenter(target);
                    samplePointer = () => center;
                    var popup = (Popup)target.Template.FindName("PART_Popup", target);
                    var ready = new TaskCompletionSource<double>();
                    var elapsed = Stopwatch.StartNew();
                    EventHandler opened = (sender, args) => ready.TrySetResult(elapsed.Elapsed.TotalMilliseconds);
                    popup.Opened += opened;
                    try
                    {
                        enter(target);
                        Require(pendingRow == target && menuHover.IsEnabled, "hover event schedules " + target.Header);
                        await Task.WhenAny(ready.Task, Task.Delay(1500));
                        Require(ready.Task.IsCompleted, "popup opened on hover: " + target.Header);
                        await Dispatcher.Yield(DispatcherPriority.Loaded);
                    }
                    finally { popup.Opened -= opened; }
                    Require(target.IsSubmenuOpen && popup.IsOpen && popup.Child.IsVisible, "hover shows " + target.Header);
                    var siblings = ItemsControl.ItemsControlFromItemContainer(target).Items.OfType<MenuItem>();
                    Require(siblings.Count(item => item.IsSubmenuOpen) == 1, "only the hovered submenu stays open");
                    File.AppendAllText(output, string.Format("Sweep {0} to visible popup: {1:F1} ms\n",
                        target.Header, ready.Task.Result));
                }

                var destination = ScreenCenter((FrameworkElement)((Popup)forms.Template.FindName("PART_Popup", forms)).Child);
                var at = ScreenCenter(wardrobe);
                samplePointer = () => at;
                enter(wardrobe);
                at.X += Math.Sign(destination.X - at.X) * 16;
                ApplyMenuHover(null, EventArgs.Empty);
                Require(forms.IsSubmenuOpen && pendingRow == wardrobe, "diagonal motion protects the open flyout");
                at = destination;
                ApplyMenuHover(null, EventArgs.Empty);
                Require(forms.IsSubmenuOpen && !wardrobe.IsSubmenuOpen, "entering the flyout cancels the switch");

                enter(null);
                at = ScreenCenter(wardrobe);
                enter(wardrobe);
                at = ScreenCenter(sizes);
                enter(sizes);
                var leaf = root.Single(row => Equals(row.Header, "视线跟随"));
                at = ScreenCenter(leaf);
                enter(leaf);
                ApplyMenuHover(null, EventArgs.Empty);
                Require(petMenu.IsOpen && !menuHover.IsEnabled && root.All(row => !row.IsSubmenuOpen),
                    "quick sweep to a leaf closes the old flyout without opening passed rows");
                await Task.Delay(Math.Min(1000, SystemParameters.MenuShowDelay) + 70);
                Require(petMenu.IsOpen && root.All(row => !row.IsSubmenuOpen),
                    "a delayed hover cannot reopen an old flyout");
                File.AppendAllText(output, "Vertical sweep, diagonal crossing and cancellation OK\n");
            }
            finally
            {
                enter(null);
                samplePointer = originalPointer;
                CancelMenuHover();
                CloseSubmenus(petMenu);
            }
        }

        private double wardrobeClickMs;

        private static void MeasurePopup(string output, MenuItem header)
        {
            var watch = Stopwatch.StartNew();
            header.IsSubmenuOpen = true;
            watch.Stop();
            File.AppendAllText(output, string.Format("Open {0}: {1:F2} ms on UI thread\n", header.Header, watch.Elapsed.TotalMilliseconds));
        }

        // Sample a pointer path in the test window only. Do not move the system cursor.
        private Action CheckMenuHover(string output, MenuItem header)
        {
            var actual = samplePointer;
            samplePointer = () => new D.Point(desktopOrigin.X - 2500, desktopOrigin.Y - 2500);
            StartMenuHover(header);
            ApplyMenuHover(null, EventArgs.Empty);
            Require(!header.IsSubmenuOpen && !menuHover.IsEnabled, "passing across a row cancels the pending open");

            D.Point target = ScreenCenter(header);
            samplePointer = () => target;
            var watch = Stopwatch.StartNew();
            RoutedEventHandler opened = (sender, args) =>
            {
                if (args.OriginalSource == header) watch.Stop();
            };
            header.SubmenuOpened += opened;
            StartMenuHover(header);
            Require(menuHover.IsEnabled && menuHover.Interval.TotalMilliseconds <= 50, "short hover delay");
            return delegate
            {
                samplePointer = actual;
                header.SubmenuOpened -= opened;
                Require(!watch.IsRunning && header.IsSubmenuOpen && !menuHover.IsEnabled, "hover opens the intended group");
                File.AppendAllText(output, string.Format("Hover {0} to submenu opened: {1:F2} ms\n", header.Header, watch.Elapsed.TotalMilliseconds));
            };
        }

        private void CheckMenu(string output, bool outsideClick = true, bool gallery = true)
        {
            Require(petMenu.IsOpen && PresentationSource.FromVisual(petMenu) != null, "themed tray menu opened");
            string folder = Path.GetDirectoryName(output);
            CaptureMenu(petMenu, Path.Combine(folder, "menu.png"));
            MenuItem wardrobe = petMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "装扮"));
            if (gallery && outsideClick)
                File.AppendAllText(output, string.Format("Scale {2}; system hover delay: {0} ms; mean wardrobe click handler: {1:F2} ms\n",
                    SystemParameters.MenuShowDelay, wardrobeClickMs, preferences.Scale));
            Action checkHover = null;
            if (outsideClick) MeasurePopup(output, wardrobe);
            else checkHover = CheckMenuHover(output, wardrobe);
            var ready = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            ready.Tick += delegate
            {
                ready.Stop();
                try
                {
                    if (checkHover != null) checkHover();
                    var popup = (Popup)wardrobe.Template.FindName("PART_Popup", wardrobe);
                    Require(popup.IsOpen && PresentationSource.FromVisual(popup.Child) != null,
                        string.Format("themed wardrobe submenu opened (menu={0}, pointer={1}, open={2})", petMenu.IsOpen,
                            Mouse.DirectlyOver, string.Join(",", petMenu.Items.OfType<MenuItem>().Where(row => row.IsSubmenuOpen)
                            .Select(row => row.Header.ToString()))));
                    var popupContent = (FrameworkElement)popup.Child;
                    var popupRoot = VisualTreeHelper.GetParent(popupContent) as FrameworkElement;
                    CaptureMenu(popupRoot ?? popupContent, Path.Combine(folder, "menu-wardrobe.png"));
                    if (gallery && outsideClick) CheckCollectionMenu(output, wardrobe);
                    else CheckNestedMenu(output, wardrobe, outsideClick);
                }
                catch { Close(); throw; }
            };
            ready.Start();
        }

        private void CheckCollectionMenu(string output, MenuItem wardrobe)
        {
            var sets = wardrobe.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "套装"));
            Action checkHover = CheckMenuHover(output, sets);
            var ready = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            ready.Tick += delegate
            {
                ready.Stop();
                try
                {
                    checkHover();
                    var popup = (Popup)sets.Template.FindName("PART_Popup", sets);
                    Require(popup.IsOpen && sets.Items.Count == OutfitSet.All.Length, "outfit gallery opened");
                    CaptureMenu((FrameworkElement)popup.Child, Path.Combine(Path.GetDirectoryName(output), "menu-sets.png"));
                    var choice = sets.Items.OfType<MenuItem>().Single(row => Equals(row.Header, "星夜魔法师"));
                    int before = presentedFrames;
                    var watch = Stopwatch.StartNew();
                    choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Require(!petMenu.IsOpen && animation.OutfitFor(preferences.Appearance).Hat == Headwear.Wizard,
                        "wear from the open gallery");
                    EventHandler painted = null;
                    painted = delegate
                    {
                        if (presentedFrames == before && watch.ElapsedMilliseconds < 1500) return;
                        CompositionTarget.Rendering -= painted;
                        try
                        {
                            Require(presentedFrames > before && !redrawRequested, "outfit frame submitted");
                            File.AppendAllText(output, string.Format("Gallery click to submitted frame: {0:F2} ms\n",
                                watch.Elapsed.TotalMilliseconds));
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                OpenTrayMenu();
                                CheckMenu(output, true, false);
                            }));
                        }
                        catch { Close(); throw; }
                    };
                    CompositionTarget.Rendering += painted;
                }
                catch { Close(); throw; }
            };
            ready.Start();
        }

        private void CheckNestedMenu(string output, MenuItem wardrobe, bool outsideClick)
        {
            MenuItem pieces = wardrobe.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "单品"));
            Action checkHover = null;
            if (outsideClick) MeasurePopup(output, pieces);
            else checkHover = CheckMenuHover(output, pieces);
            var ready = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            ready.Tick += delegate
            {
                ready.Stop();
                try
                {
                    if (checkHover != null) checkHover();
                    var popup = (Popup)pieces.Template.FindName("PART_Popup", pieces);
                    Require(popup.IsOpen && !DismissForPointer(MouseTransitions.LeftDown, ScreenCenter((FrameworkElement)popup.Child)),
                        "clicking inside a second-level submenu keeps the menu open");
                    // Twenty-two pieces make eleven rows of thirty-one pixels,
                    // which still fits the 410 pixel scroll box of the flyout.
                    // The shell can never pass 428: 410 plus the 7 pixel margin
                    // and the 1 pixel card border on both sides.
                    var shell = (FrameworkElement)popup.Child;
                    Require(shell.ActualHeight > 0 && shell.ActualHeight <= 428 &&
                        shell.ActualHeight <= SystemParameters.WorkArea.Height,
                        string.Format("the pieces flyout fits the screen ({0:F0} px)", shell.ActualHeight));
                    File.AppendAllText(output, string.Format("Pieces flyout: {0} rows in {1:F0} px\n",
                        (pieces.Items.Count + 1) / 2, shell.ActualHeight));
                    if (outsideClick)
                    {
                        CaptureMenu((FrameworkElement)popup.Child, Path.Combine(Path.GetDirectoryName(output), "menu-pieces.png"));
                        foreach (MenuItem piece in pieces.Items.OfType<MenuItem>())
                            Require(!DismissForPointer(MouseTransitions.LeftDown, ScreenCenter(piece)),
                                "both columns of pieces belong to the popup");
                        var outside = new D.Point(desktopOrigin.X - 2500, desktopOrigin.Y - 2500);
                        Require(!DismissForPointer(MouseTransitions.RightUp, outside) && petMenu.IsOpen,
                            "releasing the opening button does not dismiss the menu");
                        Require(DismissForPointer(MouseTransitions.LeftDown, outside) && !petMenu.IsOpen &&
                            !wardrobe.IsSubmenuOpen && !pieces.IsSubmenuOpen, "outside press closes all three levels");
                        OpenTrayMenu();
                        CheckMenu(output, false);
                        return;
                    }
                    IntPtr previous = menuForeground;
                    IntPtr child = ((HwndSource)PresentationSource.FromVisual(popup.Child)).Handle;
                    IntPtr root = ((HwndSource)PresentationSource.FromVisual(petMenu)).Handle;
                    IntPtr middle = ((HwndSource)PresentationSource.FromVisual(pieces)).Handle;
                    BringAbovePeers(root, new IntPtr(-1), 0, 0, 0, 0, 0x0213);
                    CheckMenuOrder();
                    Require(WindowAbove(root, source.Handle) && WindowAbove(middle, root) && WindowAbove(child, middle),
                        "pet, main menu, wardrobe and pieces z-order");
                    File.AppendAllText(output, "Nested menu z-order recovery OK\n");
                    menuForeground = GetDesktopWindow();
                    Require(!DismissForForeground(child, 0) && !DismissForForeground(IntPtr.Zero, .04) &&
                        !DismissForForeground(GetDesktopWindow(), .08) && !DismissForForeground(GetDesktopWindow(), .50) && petMenu.IsOpen && pieces.IsSubmenuOpen,
                        "returning from the pieces popup to the original foreground keeps the menu open");
                    Require(!DismissForForeground(source.Handle, .54) &&
                        !DismissForForeground(GetDesktopWindow(), .98), "return from the pet window");
                    menuForeground = source.Handle;
                    Require(!DismissForForeground(GetDesktopWindow(), 1) && !DismissForForeground(child, 1.1) &&
                        !DismissForForeground(GetDesktopWindow(), 1.5) && !DismissForForeground(source.Handle, 1.6),
                        "a momentary foreground change cannot dismiss the menu");
                    menuForeground = previous;
                    File.AppendAllText(output, "Wardrobe: both columns, outside click, reopen, popup focus round trip and transient foreground OK\n");
                    ApplyInput(new InputChange { Key = 0x01 });
                    Require(!petMenu.IsOpen && !wardrobe.IsSubmenuOpen && !pieces.IsSubmenuOpen, "Escape dismisses every open level");
                    OpenTrayMenu();
                    MenuItem pin = petMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "总在最前面"));
                    bool pinned = Topmost;
                    pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Require(Topmost != pinned && !petMenu.IsOpen, "choosing a setting applies it and closes the menu");
                    ToggleVisibility();
                    Require(!IsVisible && !keyboardOn && !mouseOn, "hide and suspend input");
                    OpenTrayMenu();
                    CheckTrayAndRelaunch(output);
                }
                catch { Close(); throw; }
            };
            ready.Start();
        }

        private static D.Point ScreenCenter(FrameworkElement visual)
        {
            Point center = visual.PointToScreen(new Point(visual.ActualWidth / 2, visual.ActualHeight / 2));
            return new D.Point((int)center.X, (int)center.Y);
        }

        private static void CaptureMenu(FrameworkElement visual, string path)
        {
            var image = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth * 2),
                (int)Math.Ceiling(visual.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
            image.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (FileStream output = File.Create(path)) png.Save(output);
        }

        private void CheckTrayAndRelaunch(string output)
        {
            try
            {
                Require(petMenu.IsOpen && PresentationSource.FromVisual(petMenu) != null, "tray menu with the pet hidden");
                Require(rawKeyboardOn && rawMouseOn && !keyboardOn && !mouseOn, "hidden menu receives input without waking the pet");
                menuForeground = source.Handle;
                Require(!DismissForForeground(GetDesktopWindow(), 0) &&
                    DismissForForeground(GetDesktopWindow(), ForegroundDelay + .01) && !petMenu.IsOpen, "switching away dismisses the hidden tray menu");
                Require(!rawKeyboardOn && !rawMouseOn && !menuWatch.IsEnabled, "closing the hidden menu releases its input subscriptions");
                var info = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--profile \"" + profile.TrimEnd('\\') + "\"")
                    { UseShellExecute = false };
                using (Process second = Process.Start(info))
                {
                    if (!second.WaitForExit(3000))
                    {
                        second.Kill();
                        throw new InvalidOperationException("Desktop check failed: a second process remained open.");
                    }
                    Require(second.ExitCode == 0, "secondary process exit");
                }

                var resumed = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                resumed.Tick += delegate
                {
                    resumed.Stop();
                    try
                    {
                        Require(IsVisible && keyboardOn && rawKeyboardOn && mouseOn, "relaunch restores the same window and input");
                        File.AppendAllText(output, "transparent window, click-through, drag, full pet and tray menus, nested menu dismissal by outside click, Escape, settings selection and foreground switch, preferences, automatic input, single-instance restore: OK");
                    }
                    finally { Close(); }
                };
                resumed.Start();
            }
            catch { Close(); throw; }
        }

        private static void Require(bool value, string operation)
        {
            if (!value) throw new InvalidOperationException("Desktop check failed: " + operation);
        }

        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")]
        private static extern IntPtr WindowAtPoint(D.Point location);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

    }
}

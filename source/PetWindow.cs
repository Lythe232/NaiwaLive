using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ControlImage = System.Windows.Controls.Image;
using D = System.Drawing;
using Tray = System.Windows.Forms;

namespace NaiwaDesktop
{
    internal sealed partial class PetWindow : Window
    {
        private readonly string profile, diagnostics;
        private readonly DesktopPreferences preferences;
        private readonly TypingDesk animation = new TypingDesk();
        private readonly LaughSound laughSound = new LaughSound();
        private readonly KeyboardInput.Compatibility keyboardCompatibility;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ControlImage picture = new ControlImage();
        private readonly ContextMenu petMenu = PetMenu.Create();
        private readonly DispatcherTimer menuWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        private readonly DispatcherTimer frameWatch = new DispatcherTimer(DispatcherPriority.Input)
            { Interval = TimeSpan.FromMilliseconds(20) };
        private double nextInputCheck;
        private readonly DispatcherTimer menuHover = new DispatcherTimer(DispatcherPriority.Input);
        private MenuItem pendingRow;
        private D.Point hoverStart;
        private bool deferredCrossing;
        private readonly Tray.NotifyIcon notification;
        private readonly D.Icon notificationImage;
        private HwndSource source;
        private WriteableBitmap surface;
        private D.Point desktopOrigin;
        private Func<D.Point> samplePointer = () => Tray.Cursor.Position;
        private D.Point? lastCursor;
        private D.Point? downAt;
        private Func<bool> primaryHeld = () => KeyboardInput.IsDown(Tray.SystemInformation.MouseButtonsSwapped ? 0x02 : 0x01);
        private readonly DispatcherTimer dragWatch = new DispatcherTimer(DispatcherPriority.Input)
            { Interval = TimeSpan.FromMilliseconds(16) };
        private double lastDragSample;
        private D.Point dragFrom;
        private D.Size dragThreshold, placedSize;
        private bool wasDragged, paused, disposing, keyboardOn, rawKeyboardOn, mouseOn, rawMouseOn, rendering, framePending, redrawRequested;
        private IntPtr menuForeground, pendingForeground;
        private double pendingForegroundSince;
        private const double ForegroundDelay = .24;
        private MouseTransitions menuButtons;
        private bool menuEscapeDown;
        private Task lastSave = Task.FromResult(0);
        private int presentedFrames;
        // The wardrobe rows rebuild their ticks from one action so an outfit
        // change never leaves a stale tick behind.
        private Action wardrobeChecks = delegate { };
        private MenuItem favoritesMenu;
        // Piece thumbnails are shared by every rebuild of the saved looks.
        private readonly Dictionary<D.Bitmap, BitmapSource> thumbnails = new Dictionary<D.Bitmap, BitmapSource>();
        private static readonly Random random = new Random();
        private double lastFrame, nextReport;
        private TimeSpan? compositionTime;
        private int keyEvents, mouseEvents;

        internal PetWindow(string profile, string diagnostics)
        {
            this.profile = profile;
            this.diagnostics = diagnostics;
            keyboardCompatibility = new KeyboardInput.Compatibility(animation.HasKey);
            preferences = new DesktopPreferences(profile);
            // Each form reads its own saved hat, glasses and collar. The desk
            // resolves the outfit of the form it is painting, including both
            // sides of an appearance transition.
            animation.Outfits = preferences.OutfitFor;
            animation.Appearance = preferences.Appearance;
            animation.FollowGaze = preferences.FollowGaze;
            Title = DesktopApp.ProductName;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = preferences.Pin;
            Width = TypingDesk.BaseWidth * preferences.Scale;
            Height = TypingDesk.BaseHeight * preferences.Scale;
            Content = picture;
            picture.Stretch = Stretch.Fill;
            picture.Cursor = Cursors.Hand;
            picture.ContextMenu = petMenu;
            picture.ContextMenuOpening += delegate
            {
                RememberMenuOwner();
                petMenu.ClearValue(ContextMenu.PlacementProperty);
                petMenu.ClearValue(ContextMenu.PlacementTargetProperty);
            };
            dragWatch.Tick += delegate
            {
                // Recover a missed release even if capture and composition are both lost.
                if (downAt.HasValue && clock.Elapsed.TotalSeconds - lastDragSample >= .012)
                    SampleDrag(samplePointer());
            };
            SetupMenus();
            frameWatch.Tick += CheckBackgroundFrames;

            notificationImage = D.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            notification = new Tray.NotifyIcon { Icon = notificationImage, Text = DesktopApp.ProductName + " · 单击显示，右键设置，双击回到右下角" };
            notification.MouseDoubleClick += delegate(object sender, Tray.MouseEventArgs e)
            {
                if (e.Button == Tray.MouseButtons.Left) GoHome();
            };
            notification.MouseUp += delegate(object sender, Tray.MouseEventArgs e)
            {
                if (e.Button == Tray.MouseButtons.Left) ShowFromTray();
                else if (e.Button == Tray.MouseButtons.Right) OpenTrayMenu();
            };
            notification.Visible = true;

            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayGeometryChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch += UserSessionChanged;
        }

        private void ShowFromTray()
        {
            DismissMenu();
            Reveal();
        }

        private void OpenTrayMenu()
        {
            if (disposing || paused) return;
            RememberMenuOwner();
            petMenu.PlacementTarget = null;
            petMenu.Placement = PlacementMode.MousePoint;
            petMenu.IsOpen = true;
        }

        private void RememberMenuOwner()
        {
            IntPtr foreground = GetForegroundWindow();
            menuForeground = foreground == IntPtr.Zero || OwnsMenuWindow(foreground) ? IntPtr.Zero : foreground;
        }

        private void SetupMenus()
        {
            MenuItem sizes = PetMenu.Row("大小");
            sizes.Items.Add(SizeItem("小", .75));
            sizes.Items.Add(SizeItem("中", 1));
            sizes.Items.Add(SizeItem("大", 1.3));
            sizes.SubmenuOpened += delegate
            {
                foreach (MenuItem amount in sizes.Items) amount.IsChecked = preferences.Scale == (double)amount.Tag;
            };

            MenuItem laugh = ActionItem("大笑", Laugh);
            MenuItem gaze = SwitchItem("视线跟随", ToggleGaze);
            MenuItem pin = SwitchItem("总在最前面", TogglePin);
            MenuItem sound = SwitchItem("大笑音效", ToggleLaughSound);
            sound.IsEnabled = laughSound.Available;
            petMenu.Items.Add(laugh);
            petMenu.Items.Add(AppearanceMenu());
            petMenu.Items.Add(WardrobeMenu());
            petMenu.Items.Add(sizes);
            petMenu.Items.Add(MenuDivider());
            petMenu.Items.Add(gaze);
            petMenu.Items.Add(sound);
            petMenu.Items.Add(pin);
            petMenu.Items.Add(MenuDivider());
            petMenu.Items.Add(ActionItem("回到屏幕右下角", GoHome));
            MenuItem visibility = ActionItem("隐藏", ToggleVisibility);
            petMenu.Items.Add(visibility);
            petMenu.Items.Add(MenuDivider());
            petMenu.Items.Add(ActionItem("退出", Close));
            menuHover.Tick += ApplyMenuHover;
            PrepareMenuLevel(petMenu);
            petMenu.Opened += delegate
            {
                laugh.IsEnabled = IsVisible;
                gaze.IsChecked = preferences.FollowGaze;
                pin.IsChecked = preferences.Pin;
                sound.IsChecked = preferences.LaughWithSound && laughSound.Available;
                visibility.Header = IsVisible ? "隐藏" : "显示";
                visibility.Icon = PetMenu.IconFor((string)visibility.Header);
                if (menuForeground == IntPtr.Zero) RememberMenuOwner();
                pendingForeground = IntPtr.Zero;
                menuButtons = ReadMenuButtons();
                menuEscapeDown = KeyboardInput.IsDown(0x1b);
                ConfigureInputSubscriptions();
                menuWatch.Start();
                CheckMenuOrder();
                QueueMenuOrderCheck();
            };
            petMenu.Closed += delegate
            {
                if (petMenu.IsOpen) return;
                CloseSubmenus(petMenu);
                StopMenuWatch();
            };
            petMenu.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                CancelMenuHover();
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                DismissMenu();
            };
            menuWatch.Tick += WatchMenu;
            petMenu.AddHandler(MenuItem.SubmenuOpenedEvent, new RoutedEventHandler(
                delegate { QueueMenuOrderCheck(); }), true);
        }

        private void DismissMenu()
        {
            CancelMenuHover();
            if (!petMenu.IsOpen) return;
            CloseSubmenus(petMenu);
            petMenu.IsOpen = false;
            StopMenuWatch();
        }

        private void StopMenuWatch()
        {
            CancelMenuHover();
            menuWatch.Stop();
            menuForeground = pendingForeground = IntPtr.Zero;
            ConfigureInputSubscriptions();
            lastCursor = null;
        }

        private static void CloseSubmenus(ItemsControl parent)
        {
            foreach (object entry in parent.Items)
            {
                var item = entry as MenuItem;
                if (item == null || !item.HasItems) continue;
                CloseSubmenus(item);
                if (item.IsSubmenuOpen) item.IsSubmenuOpen = false;
            }
        }

        private static bool InMenu(FrameworkElement visual, D.Point at)
        {
            return visual != null && PresentationSource.FromVisual(visual) != null &&
                new Rect(visual.RenderSize).Contains(visual.PointFromScreen(new Point(at.X, at.Y)));
        }

        private static bool MatchSubmenu(ItemsControl parent, Func<FrameworkElement, bool> match)
        {
            foreach (object entry in parent.Items)
            {
                var item = entry as MenuItem;
                if (item == null || !item.IsSubmenuOpen || item.Template == null) continue;
                var popup = item.Template.FindName("PART_Popup", item) as Popup;
                var content = popup == null ? null : popup.Child as FrameworkElement;
                if ((popup != null && popup.IsOpen && content != null && match(content)) || MatchSubmenu(item, match))
                    return true;
            }
            return false;
        }

        private const MouseTransitions MenuPresses = MouseTransitions.LeftDown | MouseTransitions.RightDown | MouseTransitions.MiddleDown;

        private bool DismissForPointer(MouseTransitions buttons, D.Point at)
        {
            if (!petMenu.IsOpen || (buttons & MenuPresses) == 0 || InMenu(petMenu, at) ||
                MatchSubmenu(petMenu, visual => InMenu(visual, at))) return false;
            DismissMenu();
            return true;
        }

        private static MouseTransitions ReadMenuButtons()
        {
            MouseTransitions buttons = 0;
            if (KeyboardInput.IsDown(0x01)) buttons |= MouseTransitions.LeftDown;
            if (KeyboardInput.IsDown(0x02)) buttons |= MouseTransitions.RightDown;
            if (KeyboardInput.IsDown(0x04)) buttons |= MouseTransitions.MiddleDown;
            return buttons;
        }

        private void WatchMenu(object sender, EventArgs e)
        {
            if (!petMenu.IsOpen) { StopMenuWatch(); return; }
            if (DismissForForeground(GetForegroundWindow(), clock.Elapsed.TotalSeconds)) return;
            CheckMenuOrder();

            // A menu opened without activation can miss WPF keyboard or mouse capture.
            bool escape = KeyboardInput.IsDown(0x1b);
            if (escape && !menuEscapeDown) { DismissMenu(); return; }
            menuEscapeDown = escape;
            // WM_INPUT is handled using the queued message position.
            // Poll only as a fallback: the pointer may already be on a different
            // row (or outside the popup) by the next timer tick.
            if (!rawMouseOn)
            {
                MouseTransitions buttons = ReadMenuButtons();
                DismissForPointer(buttons & ~menuButtons, Tray.Cursor.Position);
                menuButtons = buttons;
            }
        }

        private bool DismissForForeground(IntPtr foreground, double now)
        {
            if (!petMenu.IsOpen) return false;
            // A non-activating pet and its popup HWNDs can briefly take focus
            // and return it to the app that was active when the menu opened.
            // Never replace that app with one of our own transient windows.
            if (foreground == IntPtr.Zero || foreground == menuForeground || OwnsMenuWindow(foreground))
            {
                pendingForeground = IntPtr.Zero;
                return false;
            }
            if (menuForeground == IntPtr.Zero)
            {
                menuForeground = foreground;
                return false;
            }
            if (foreground != pendingForeground)
            {
                pendingForeground = foreground;
                pendingForegroundSince = now;
                return false;
            }
            if (now - pendingForegroundSince < ForegroundDelay) return false;
            DismissMenu();
            return true;
        }

        private bool OwnsMenuWindow(IntPtr window)
        {
            return (source != null && source.Handle == window) || HasWindow(petMenu, window) ||
                MatchSubmenu(petMenu, visual => HasWindow(visual, window));
        }

        private static bool HasWindow(Visual visual, IntPtr window)
        {
            var popupSource = PresentationSource.FromVisual(visual) as HwndSource;
            return popupSource != null && popupSource.Handle == window;
        }

        private MenuItem AppearanceMenu()
        {
            MenuItem menu = PetMenu.Row("切换形象");
            menu.Items.Add(AppearanceItem("经典奶娃", Appearance.Original));
            menu.Items.Add(AppearanceItem("天使奶娃", Appearance.Angel));
            menu.Items.Add(AppearanceItem("恶魔奶娃", Appearance.Devil));
            menu.Items.Add(AppearanceItem("奶粉", Appearance.Pink));
            menu.Items.Add(AppearanceItem("奶格玛", Appearance.Sigma));
            menu.SubmenuOpened += delegate
            {
                foreach (MenuItem item in menu.Items) item.IsChecked = preferences.Appearance == (Appearance)item.Tag;
            };
            return menu;
        }

        private MenuItem AppearanceItem(string label, Appearance appearance)
        {
            var item = ActionItem(label, () => SelectAppearance(appearance));
            item.Tag = appearance;
            item.IsCheckable = true;
            return item;
        }

        private void SelectAppearance(Appearance choice)
        {
            if (preferences.Appearance == choice) return;
            SetWardrobeOwner(choice);
            RefreshPortraits();
        }

        private void SetWardrobeOwner(Appearance choice)
        {
            preferences.Appearance = choice;
            Persist();
            wardrobeChecks();
            FillFavorites();
        }

        private async void RefreshPortraits()
        {
            Appearance choice = preferences.Appearance;
            try
            {
                if (!await animation.PrepareDisplayAsync(choice) || disposing || preferences.Appearance != choice) return;
                animation.ChangeAppearance(choice, clock.Elapsed.TotalSeconds, AppearanceTransition.Dip);
                redrawRequested = true;
            }
            catch (Exception error)
            {
                if (disposing) return;
                DesktopApp.Record(profile, error);
                if (preferences.Appearance == choice) SetWardrobeOwner(animation.Appearance);
            }
        }

        private MenuItem WardrobeMenu()
        {
            MenuItem menu = PetMenu.Row("装扮");
            MenuItem collections = PetMenu.Row("套装");
            MenuItem pieces = PetMenu.Row("单品");
            var grid = new FrameworkElementFactory(typeof(UniformGrid));
            grid.SetValue(UniformGrid.ColumnsProperty, 2);
            pieces.ItemsPanel = new ItemsPanelTemplate(grid);
            Action update = delegate { };
            foreach (OutfitSet set in OutfitSet.All)
            {
                MenuItem preset = ActionItem(set.Name, () => Wear(set.Wear()));
                MenuItem hat = ActionItem(set.HatName, delegate
                {
                    Outfit chosen = preferences.Outfit;
                    chosen.Hat = chosen.Hat == set.Hat ? Headwear.None : set.Hat;
                    Wear(chosen);
                });
                var preview = Thumbnail(animation.Wardrobe.HatImage(set.Hat));
                preset.Icon = IconImage(preview);
                hat.Icon = IconImage(preview);
                preset.IsCheckable = hat.IsCheckable = true;
                collections.Items.Add(preset);
                pieces.Items.Add(hat);
                MenuItem collar = NeckOption(set.CollarName, set.Collar);
                collar.Icon = IconImage(Thumbnail(animation.Wardrobe.CollarImage(set.Collar)));
                pieces.Items.Add(collar);
                update += delegate
                {
                    Outfit worn = preferences.Outfit;
                    collar.IsChecked = worn.Neck == set.Collar;
                    hat.IsChecked = worn.Hat == set.Hat;
                    preset.IsChecked = hat.IsChecked && worn.Neck == set.Collar && !worn.RoundGlasses;
                };
            }
            MenuItem bow = NeckOption("绿领结", NeckAccessory.GreenBow);
            pieces.Items.Add(bow);
            MenuItem glasses = ActionItem("圆框眼镜", delegate
            {
                Outfit chosen = preferences.Outfit;
                chosen.RoundGlasses = !chosen.RoundGlasses;
                Wear(chosen);
            });
            glasses.IsCheckable = true;
            pieces.Items.Add(glasses);
            // Curated looks reuse the pieces above; no extra hat or collar rows.
            MenuItem curated = PetMenu.Row("精选搭配");
            foreach (CuratedSet set in CuratedSet.All)
            {
                Outfit look = set.Outfit;
                MenuItem pick = ActionItem(set.Name, delegate { Wear(look); });
                pick.Icon = IconImage(Thumbnail(animation.Wardrobe.HatImage(look.Hat)));
                pick.IsCheckable = true;
                curated.Items.Add(pick);
                update += delegate { pick.IsChecked = look.Matches(preferences.Outfit); };
            }
            menu.Items.Add(collections);
            menu.Items.Add(pieces);
            menu.Items.Add(curated);
            menu.Items.Add(FavoritesMenu());
            menu.Items.Add(ActionItem("随机换装", WearRandom));
            menu.Items.Add(MenuDivider());
            menu.Items.Add(ActionItem("全部卸下", delegate { Wear(new Outfit()); }));
            wardrobeChecks = delegate
            {
                update();
                glasses.IsChecked = preferences.Outfit.RoundGlasses;
                bow.IsChecked = preferences.Outfit.Neck == NeckAccessory.GreenBow;
            };
            wardrobeChecks();
            menu.SubmenuOpened += delegate(object sender, RoutedEventArgs e)
            {
                if (e.OriginalSource != menu) return;
                wardrobeChecks();
            };
            return menu;
        }

        private MenuItem FavoritesMenu()
        {
            favoritesMenu = PetMenu.Row("我的搭配");
            FillFavorites();
            return favoritesMenu;
        }

        // Changing clothes only affects the ticks and save action. Keep the
        // existing controls and their measured templates while the list is stable.
        private void UpdateFavoriteState()
        {
            Outfit current = preferences.Outfit;
            bool full = preferences.Favorites(preferences.Appearance).Count >= DesktopPreferences.FavoriteLimit;
            bool duplicate = false;
            foreach (object entry in favoritesMenu.Items)
            {
                MenuItem item = entry as MenuItem;
                if (item == null || !(item.Tag is Outfit)) continue;
                item.IsChecked = ((Outfit)item.Tag).Matches(current);
                duplicate |= item.IsChecked;
            }
            string label = "收藏当前穿搭";
            bool allowed = true;
            if (current.Empty) { label = "先选一套穿搭"; allowed = false; }
            else if (full) { label = "已满 3 套，先移除一套"; allowed = false; }
            else if (duplicate) { label = "这套已经收藏"; allowed = false; }
            var collect = (MenuItem)favoritesMenu.Items[0];
            collect.Header = label;
            collect.IsEnabled = allowed;
        }

        private void FillFavorites()
        {
            favoritesMenu.Items.Clear();
            List<Outfit> saved = preferences.Favorites(preferences.Appearance);
            MenuItem collect = ActionItem("收藏当前穿搭", CollectOutfit);
            collect.Style = (Style)petMenu.Resources["ChoiceRow"];
            favoritesMenu.Items.Add(collect);
            if (saved.Count > 0) favoritesMenu.Items.Add(MenuDivider());
            for (int i = 0; i < saved.Count; i++)
            {
                Outfit look = saved[i];
                MenuItem row = ActionItem(OutfitNames.Of(look), delegate { Wear(look); });
                row.Style = (Style)petMenu.Resources["ChoiceRow"];
                row.IsCheckable = true;
                row.Tag = look;
                BitmapSource preview = FavoriteIcon(look);
                if (preview != null) row.Icon = IconImage(preview);
                else row.Icon = PetMenu.IconFor(look.Neck == NeckAccessory.GreenBow ? "绿领结" : "圆框眼镜");
                favoritesMenu.Items.Add(row);
            }
            UpdateFavoriteState();
            if (saved.Count > 0) favoritesMenu.Items.Add(MenuDivider());
            for (int i = 0; i < saved.Count; i++)
            {
                int index = i;
                MenuItem remove = ActionItem("移除 " + OutfitNames.Of(saved[i]), delegate { RemoveFavorite(index); });
                remove.Style = (Style)petMenu.Resources["ChoiceRow"];
                favoritesMenu.Items.Add(remove);
            }
        }

        private BitmapSource FavoriteIcon(Outfit look)
        {
            if (look.WearsHat) return Thumbnail(animation.Wardrobe.HatImage(look.Hat));
            if (look.Neck != NeckAccessory.None && look.Neck != NeckAccessory.GreenBow)
                return Thumbnail(animation.Wardrobe.CollarImage(look.Neck));
            return null;
        }

        private BitmapSource Thumbnail(D.Bitmap artwork)
        {
            BitmapSource image;
            if (thumbnails.TryGetValue(artwork, out image)) return image;
            image = WardrobeIcon(artwork);
            thumbnails.Add(artwork, image);
            return image;
        }

        private void CollectOutfit()
        {
            if (!preferences.AddFavorite(preferences.Appearance, preferences.Outfit)) return;
            Persist();
            FillFavorites();
        }

        private void RemoveFavorite(int index)
        {
            if (!preferences.RemoveFavorite(preferences.Appearance, index)) return;
            Persist();
            FillFavorites();
        }

        // Only the ten sets and the five curated looks are drawn, and never
        // the look that is already worn.
        private void WearRandom()
        {
            Outfit current = preferences.Outfit;
            var choices = new List<Outfit>();
            foreach (OutfitSet set in OutfitSet.All)
            {
                Outfit candidate = set.Wear();
                if (!candidate.Matches(current)) choices.Add(candidate);
            }
            foreach (CuratedSet set in CuratedSet.All)
                if (!set.Outfit.Matches(current)) choices.Add(set.Outfit);
            if (choices.Count == 0) return;
            Wear(choices[random.Next(choices.Count)]);
        }

        private void PrepareMenuLevel(ItemsControl parent)
        {
            bool hasGroups = false;
            foreach (object entry in parent.Items)
                if (entry is MenuItem && ((MenuItem)entry).HasItems) hasGroups = true;
            foreach (object entry in parent.Items)
            {
                var row = entry as MenuItem;
                if (row == null) continue;
                if (hasGroups)
                {
                    row.MouseEnter += delegate { StartMenuHover(row); };
                    row.MouseLeave += delegate { if (pendingRow == row) CancelMenuHover(); };
                }
                if (row.ReadLocalValue(StyleProperty) == DependencyProperty.UnsetValue)
                    row.Style = (Style)petMenu.Resources[hasGroups ? "PetRow" : "ChoiceRow"];
                if (row.HasItems) PrepareMenuLevel(row);
                // Materialize templates while idle without ever opening a popup.
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
                {
                    if (!disposing && !petMenu.IsOpen)
                        row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                }));
            }
        }

        private static MenuItem OpenSibling(MenuItem row)
        {
            var parent = ItemsControl.ItemsControlFromItemContainer(row);
            if (parent != null)
                foreach (object entry in parent.Items)
                {
                    var other = entry as MenuItem;
                    if (other != null && other != row && other.IsSubmenuOpen) return other;
                }
            return null;
        }

        private void StartMenuHover(MenuItem row)
        {
            CancelMenuHover();
            if (!petMenu.IsOpen || row.IsSubmenuOpen || !row.IsEnabled) return;
            if (!row.HasItems && OpenSibling(row) == null) return;
            pendingRow = row;
            hoverStart = samplePointer();
            deferredCrossing = false;
            menuHover.Interval = TimeSpan.FromMilliseconds(Math.Min(SystemParameters.MenuShowDelay, 45));
            menuHover.Start();
        }

        private void CancelMenuHover()
        {
            menuHover.Stop();
            pendingRow = null;
        }

        private static bool HeadingIntoPopup(MenuItem sibling, D.Point start, D.Point current)
        {
            var popup = sibling.Template.FindName("PART_Popup", sibling) as Popup;
            var content = popup == null ? null : popup.Child as FrameworkElement;
            if (content == null || !content.IsVisible || PresentationSource.FromVisual(content) == null) return false;
            // Use the actual popup side. Windows flips it near the monitor edge.
            Point from = content.PointFromScreen(new Point(start.X, start.Y));
            Point to = content.PointFromScreen(new Point(current.X, current.Y));
            double dx = to.X - from.X;
            if (Math.Abs(dx) < 5 || Math.Abs(dx) < Math.Abs(to.Y - from.Y)) return false;
            return from.X < content.ActualWidth / 2 ? dx > 0 : dx < 0;
        }

        private void ApplyMenuHover(object sender, EventArgs args)
        {
            menuHover.Stop();
            var row = pendingRow;
            pendingRow = null;
            if (row == null || !petMenu.IsOpen || !row.IsVisible || !row.IsEnabled || row.IsSubmenuOpen) return;
            var pointer = samplePointer();
            if (!InMenu(row, pointer)) return;
            var sibling = OpenSibling(row);
            if (sibling != null)
            {
                // Only protect diagonal travel to an open submenu. Vertical
                // motion should not incur the extra delay on every row.
                if (!deferredCrossing && HeadingIntoPopup(sibling, hoverStart, pointer))
                {
                    deferredCrossing = true;
                    pendingRow = row;
                    menuHover.Interval = TimeSpan.FromMilliseconds(105);
                    menuHover.Start();
                    return;
                }
                CloseSubmenus(sibling);
                sibling.IsSubmenuOpen = false;
            }
            if (row.HasItems) row.IsSubmenuOpen = true;
        }

        private static BitmapSource WardrobeIcon(D.Bitmap artwork)
        {
            var area = new D.Rectangle(D.Point.Empty, artwork.Size);
            var bits = artwork.LockBits(area, System.Drawing.Imaging.ImageLockMode.ReadOnly, artwork.PixelFormat);
            try
            {
                var image = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Pbgra32, null,
                    bits.Scan0, bits.Stride * area.Height, bits.Stride);
                image.Freeze();
                // A 21-DIP menu thumbnail needs at most 63 pixels at 300% DPI.
                // Filter it once and share the frozen pixels between both lists.
                double scale = 63.0 / area.Width;
                var small = new CachedBitmap(new TransformedBitmap(image, new ScaleTransform(scale, scale)),
                    BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                small.Freeze();
                return small;
            }
            finally { artwork.UnlockBits(bits); }
        }

        private static ControlImage IconImage(BitmapSource source)
        {
            var icon = new ControlImage { Source = source, Width = 21, Height = 21, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.Linear);
            return icon;
        }

        private MenuItem NeckOption(string label, NeckAccessory accessory)
        {
            MenuItem option = ActionItem(label, delegate
            {
                Outfit chosen = preferences.Outfit;
                chosen.Neck = chosen.Neck == accessory ? NeckAccessory.None : accessory;
                Wear(chosen);
            });
            option.IsCheckable = true;
            return option;
        }

        private void Wear(Outfit chosen)
        {
            // Dressing a form changes only that form. Other forms keep their
            // own clothes, and the desk reads this record through Outfits.
            preferences.Outfit = chosen;
            // Let the next composition tick paint the latest outfit once,
            // together with any gaze or pose change after the popup closes.
            redrawRequested = true;
            Persist();
            wardrobeChecks();
            UpdateFavoriteState();
        }

        private void ToggleLaughSound()
        {
            preferences.LaughWithSound = !preferences.LaughWithSound;
            if (!preferences.LaughWithSound) laughSound.Stop();
            Persist();
        }

        private void ToggleGaze()
        {
            preferences.FollowGaze = !preferences.FollowGaze;
            animation.FollowGaze = preferences.FollowGaze;
            Persist();
            DrawFrame(clock.Elapsed.TotalSeconds);
        }

        private MenuItem SizeItem(string label, double scale)
        {
            MenuItem item = ActionItem(label, delegate { ResizePet(scale); });
            item.IsCheckable = true;
            item.Tag = scale;
            return item;
        }

        private MenuItem ActionItem(string label, Action invoke)
        {
            MenuItem item = PetMenu.Row(label);
            item.Click += delegate
            {
                DismissMenu();
                invoke();
            };
            return item;
        }

        private MenuItem SwitchItem(string label, Action invoke)
        {
            MenuItem item = ActionItem(label, invoke);
            item.IsCheckable = true;
            item.Style = (Style)petMenu.Resources["SwitchRow"];
            return item;
        }

        private Separator MenuDivider()
        {
            return new Separator { Style = (Style)petMenu.Resources["PetDivider"] };
        }

        internal void Reveal()
        {
            if (disposing) return;
            bool userRequest = source != null;
            if (source == null)
            {
                IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
                source = HwndSource.FromHwnd(hwnd);
                source.AddHook(ReceiveNative);
                source.DpiChanged += delegate
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SyncDpi));
                };
                UpdateSurface();
                D.Point location = preferences.Location ?? Home();
                if (preferences.Location.HasValue && preferences.LocationHeight != TypingDesk.BaseHeight)
                {
                    double scale = preferences.Scale * source.CompositionTarget.TransformToDevice.M11;
                    location.Y += (int)Math.Round(preferences.LocationHeight * scale) - animation.Size.Height;
                }
                Place(location, true);
            }
            if (!IsVisible) Show();
            RaisePet(userRequest);
            ConfigureInput();
            DrawFrame(clock.Elapsed.TotalSeconds);
            Report();
        }

        private void RaisePet(bool userRequest = true)
        {
            if (!IsVisible || source == null || disposing) return;
            const uint keepBoundsAndFocus = 0x0013; // NOSIZE | NOMOVE | NOACTIVATE
            IntPtr hwnd = source.Handle;
            if (!Topmost && userRequest && GetForegroundWindow() != hwnd) Activate();
            BringAbovePeers(hwnd, IntPtr.Zero, 0, 0, 0, 0, keepBoundsAndFocus);
            // Windows may keep a background process below the active app even
            // after Activate(). On explicit recall, move to the top of the
            // normal band synchronously, without changing the saved pin flag.
            if (!Topmost && userRequest && GetForegroundWindow() != hwnd &&
                BringAbovePeers(hwnd, new IntPtr(-1), 0, 0, 0, 0, keepBoundsAndFocus))
            {
                if (!BringAbovePeers(hwnd, new IntPtr(-2), 0, 0, 0, 0, keepBoundsAndFocus))
                    DesktopApp.Record(profile, new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
            }
        }

        private void ToggleVisibility()
        {
            DismissMenu();
            if (!IsVisible) { Reveal(); return; }
            Hide();
            ConfigureInput();
            Report();
        }

        private void GoHome()
        {
            DismissMenu();
            Reveal();
            Place(Home(), true);
            Persist();
            Report();
        }

        private void TogglePin()
        {
            preferences.Pin = !preferences.Pin;
            Topmost = preferences.Pin;
            Persist();
        }

        private void ResizePet(double scale)
        {
            D.Size before = animation.Size;
            preferences.Scale = scale;
            UpdateSurface();
            D.Size after = animation.Size;
            Place(new D.Point(desktopOrigin.X + (before.Width - after.Width) / 2,
                desktopOrigin.Y + before.Height - after.Height), true);
            DrawFrame(clock.Elapsed.TotalSeconds);
            Persist();
        }

        private void SyncDpi()
        {
            if (disposing) return;
            D.Size before = animation.Size;
            UpdateSurface();
            if (downAt.HasValue && wasDragged)
            {
                // Keep the grabbed point under the pointer when Windows
                // changes the pixel size in the middle of a cross-screen drag.
                D.Point pointer = samplePointer();
                D.Point anchor = ResizeDragOrigin(downAt.Value, dragFrom, before, animation.Size);
                dragFrom = anchor;
                ContinueDrag(pointer);
            }
            else Place(desktopOrigin, true);
            DrawFrame(clock.Elapsed.TotalSeconds);
        }

        private void UpdateSurface()
        {
            double factor = source.CompositionTarget.TransformToDevice.M11;
            if (surface != null && surface.DpiX == 96 * factor &&
                surface.PixelWidth == Math.Round(TypingDesk.BaseWidth * preferences.Scale * factor) &&
                surface.PixelHeight == Math.Round(TypingDesk.BaseHeight * preferences.Scale * factor)) return;
            bool updating = surface != null;
            animation.Resize(preferences.Scale * factor, updating);
            if (updating) RefreshPortraits();
            D.Size dimensions = animation.Size;
            surface = new WriteableBitmap(dimensions.Width, dimensions.Height, 96 * factor, 96 * factor, PixelFormats.Pbgra32, null);
            picture.Source = surface;
            Width = dimensions.Width / factor;
            Height = dimensions.Height / factor;
        }

        private D.Point Home()
        {
            D.Rectangle work = Tray.Screen.FromPoint(Tray.Cursor.Position).WorkingArea;
            return new D.Point(work.Right - animation.Size.Width - 28, work.Bottom - animation.Size.Height - 8);
        }

        private static D.Point ResizeDragOrigin(D.Point press, D.Point origin, D.Size before, D.Size after)
        {
            if (before == after || before.Width <= 0 || before.Height <= 0) return origin;
            return new D.Point(press.X - (int)Math.Round((press.X - origin.X) * (double)after.Width / before.Width),
                press.Y - (int)Math.Round((press.Y - origin.Y) * (double)after.Height / before.Height));
        }

        private static D.Point FitWorkArea(D.Point location, D.Size size, D.Rectangle limits)
        {
            return new D.Point(Math.Max(limits.Left, Math.Min(limits.Right - size.Width, location.X)),
                Math.Max(limits.Top, Math.Min(limits.Bottom - size.Height, location.Y)));
        }

        private void Place(D.Point location, bool clamp)
        {
            D.Size size = animation.Size;
            if (clamp)
            {
                D.Rectangle limits = Tray.Screen.FromRectangle(new D.Rectangle(location, size)).WorkingArea;
                location = FitWorkArea(location, size, limits);
            }
            bool resize = size != placedSize;
            if (!resize && location == desktopOrigin && !clamp) return;
            // A drag moves the existing layered window. Never resize it on a pointer update.
            if (BringAbovePeers(source.Handle, IntPtr.Zero, location.X, location.Y, size.Width, size.Height,
                resize ? 0x0014u : 0x0015u))
            {
                desktopOrigin = location;
                placedSize = size;
            }
        }

        private void DrawFrame(double now)
        {
            if (!IsVisible || disposing) return;
            // Do all scene work before locking the compositor's buffer. A missed
            // swap is retried without recalculating the same scene.
            animation.DrawScene(now);
            redrawRequested = false;
            framePending = true;
            PresentFrame();
        }

        private void PresentFrame()
        {
            if (!surface.TryLock(new Duration(TimeSpan.Zero))) return;
            try
            {
                animation.ResolveScene(surface.BackBuffer, surface.BackBufferStride, surface.PixelHeight);
                surface.AddDirtyRect(new Int32Rect(0, 0, surface.PixelWidth, surface.PixelHeight));
                framePending = false;
                presentedFrames++;
            }
            finally { surface.Unlock(); }
        }

        private void OnCompositionFrame(object sender, EventArgs args)
        {
            var frameTime = ((RenderingEventArgs)args).RenderingTime;
            if (compositionTime == frameTime) return;
            compositionTime = frameTime;
            AdvanceFrame(clock.Elapsed.TotalSeconds);
        }

        private void CheckBackgroundFrames(object sender, EventArgs args)
        {
            if (!rendering || disposing || paused || !IsVisible) return;
            double now = clock.Elapsed.TotalSeconds;
            if (now >= nextInputCheck)
            {
                nextInputCheck = now + 1;
                // Registration is process-wide and may change independently
                // of our cached flags. Only repair a missing subscription.
                if (rawKeyboardOn && !KeyboardInput.HasKeyboardSink(source.Handle))
                    rawKeyboardOn = false;
                if (!rawKeyboardOn || !rawMouseOn) ConfigureInputSubscriptions();
            }
            // WPF may suspend composition after the shell takes focus. Keep
            // the existing animation and key-state fallback alive without
            // activating this window or stealing focus from Explorer.
            if (now - lastFrame >= .030) AdvanceFrame(now);
        }

        private void AdvanceFrame(double now)
        {
            if (!rendering || paused || disposing || !IsVisible) return;
            // High-refresh displays can otherwise spend nearly every UI tick
            // drawing the pet behind the menu. Leave time for input and popups.
            if (petMenu.IsOpen && !downAt.HasValue && !redrawRequested && !framePending &&
                now - lastFrame < .015) return;
            double delta = Math.Min(.1, now - lastFrame);
            lastFrame = now;
            if (IsVisible && !paused)
            {
                // Also catch up before drawing if a move was coalesced or capture was lost.
                D.Point cursor = samplePointer();
                if (downAt.HasValue) SampleDrag(cursor);
                if (keyboardOn)
                    foreach (int scan in keyboardCompatibility.Poll(now)) ApplyKey(scan, now);
                if (lastCursor.HasValue && cursor != lastCursor.Value && !downAt.HasValue && !petMenu.IsOpen)
                    animation.MovePointer(cursor.X - lastCursor.Value.X, cursor.Y - lastCursor.Value.Y, now);
                lastCursor = cursor;
                D.Size size = animation.Size;
                var lookAt = new D.PointF((cursor.X - desktopOrigin.X) * TypingDesk.ArtWidth / (float)size.Width,
                    (cursor.Y - desktopOrigin.Y) * TypingDesk.ArtHeight / (float)size.Height - TypingDesk.StageTop);
                double? audioPosition = laughSound.Position;
                if (audioPosition.HasValue) animation.SyncLaugh(now, audioPosition.Value);
                bool changed = animation.Advance(now, delta, lookAt, !downAt.HasValue && !petMenu.IsOpen);
                if (changed || redrawRequested) DrawFrame(now);
                else if (framePending) PresentFrame();
                if (!animation.IsLaughing(now)) laughSound.Stop();
            }
            if (diagnostics != null && now >= nextReport)
            {
                Report();
                nextReport = now + .21;
            }
        }

        private void BeginPointer(D.Point point)
        {
            if (downAt.HasValue) FinishDrag(false);
            if (!Topmost) RaisePet();
            StartDrag(point);
            // Capture improves event delivery but is optional. Only a press on
            // our HWND starts a drag. Crossing another app must not cancel it.
            SetCapture(source.Handle);
            // Activation or a busy paint can delay delivery of the press. Keep
            // its original anchor but catch up without waiting for another move.
            if (downAt.HasValue && primaryHeld()) ContinueDrag(samplePointer());
        }

        private void SampleDrag(D.Point pointer)
        {
            if (primaryHeld()) ContinueDrag(pointer);
            else EndPointer(pointer);
        }

        private void EndPointer(D.Point pointer)
        {
            if (!downAt.HasValue) return;
            ContinueDrag(pointer);
            FinishDrag(true);
        }

        private void StartDrag(D.Point pointer)
        {
            downAt = pointer;
            dragFrom = desktopOrigin;
            dragThreshold = Tray.SystemInformation.DragSize;
            wasDragged = false;
            lastDragSample = clock.Elapsed.TotalSeconds;
            dragWatch.Start();
        }

        private void ContinueDrag(D.Point pointer)
        {
            lastDragSample = clock.Elapsed.TotalSeconds;
            D.Point start = downAt.Value;
            int dx = pointer.X - start.X, dy = pointer.Y - start.Y;
            bool starting = !wasDragged;
            if (starting)
            {
                if (Math.Abs(dx) < Math.Max(1, dragThreshold.Width / 2) &&
                    Math.Abs(dy) < Math.Max(1, dragThreshold.Height / 2)) return;
                wasDragged = true;
            }
            Place(new D.Point(dragFrom.X + dx, dragFrom.Y + dy), false);
            if (starting)
            {
                animation.MovePointer(0, 0, lastDragSample);
                animation.CancelLaugh();
                laughSound.Stop();
            }
        }

        private void FinishDrag(bool released)
        {
            if (!downAt.HasValue) return;
            downAt = null;
            dragWatch.Stop();
            if (source != null && GetCapture() == source.Handle) ReleaseCapture();
            lastCursor = null;
            // A captured release can arrive before the raw button-up packet.
            animation.PointerButtons(MouseTransitions.LeftUp, 0, clock.Elapsed.TotalSeconds);
            if (!disposing && wasDragged)
            {
                Place(desktopOrigin, true);
                Persist();
            }
            else if (!disposing && released)
            {
                laughSound.Stop();
                animation.Tap(clock.Elapsed.TotalSeconds);
                redrawRequested = true;
            }
        }

        private void Laugh()
        {
            if (preferences.LaughWithSound) laughSound.Play();
            double now = clock.Elapsed.TotalSeconds;
            animation.Laugh(now);
            animation.Advance(now, 0, null, false);
            DrawFrame(now);
        }

        private static D.Point MessagePoint()
        {
            int packed = GetMessagePos();
            return new D.Point((short)packed, (short)(packed >> 16));
        }

        private IntPtr ReceiveNative(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x001c) nextInputCheck = 0; // WM_ACTIVATEAPP
            if (message == 0x0021) // WM_MOUSEACTIVATE
            {
                handled = true;
                return new IntPtr(Topmost ? 3 : 1); // MA_NOACTIVATE when pinned, otherwise MA_ACTIVATE
            }
            // Start at the queued screen coordinate, even if the pointer has
            // already moved off the animated silhouette by the next WPF frame.
            if ((message == 0x0201 || message == 0x0203) && rendering && !petMenu.IsOpen)
            {
                BeginPointer(MessagePoint()); // WM_LBUTTONDOWN / WM_LBUTTONDBLCLK
                handled = true;
                return IntPtr.Zero;
            }
            if (message == 0x0200 && downAt.HasValue && (wParam.ToInt64() & 1) != 0) // WM_MOUSEMOVE + MK_LBUTTON
            {
                // Read screen coordinates, not client coordinates relative to
                // the moving window. Place skips duplicate native moves.
                ContinueDrag(samplePointer());
                handled = true;
                return IntPtr.Zero;
            }
            if (message == 0x0202 && downAt.HasValue) // WM_LBUTTONUP
            {
                EndPointer(MessagePoint());
                handled = true;
                return IntPtr.Zero;
            }
            if (message == 0x001f && downAt.HasValue) FinishDrag(false); // WM_CANCELMODE
            if (message == KeyboardInput.Message && (rawKeyboardOn || rawMouseOn))
            {
                InputChange input = KeyboardInput.Read(lParam);
                // Raw moves can arrive before WM_MOUSEMOVE, or be the only
                // ones delivered outside the window. Bound work on high-Hz mice.
                if (downAt.HasValue && input.MouseMotion &&
                    (!wasDragged || clock.Elapsed.TotalSeconds - lastDragSample >= .004) && primaryHeld())
                    ContinueDrag(samplePointer());
                // Release outside the window can reach raw input first when
                // another window took capture. Use the event's screen point.
                if (downAt.HasValue && (input.Mouse & (Tray.SystemInformation.MouseButtonsSwapped ?
                    MouseTransitions.RightUp : MouseTransitions.LeftUp)) != 0 && GetCapture() != window)
                {
                    EndPointer(MessagePoint());
                    return IntPtr.Zero;
                }
                if (petMenu.IsOpen && (input.Mouse & MenuPresses) != 0)
                {
                    if (DismissForPointer(input.Mouse, MessagePoint()))
                        return IntPtr.Zero;
                }
                ApplyInput(input);
            }
            return IntPtr.Zero;
        }

        private void ApplyInput(InputChange input)
        {
            if (input.Key == 0 && input.Mouse == 0) return;
            if (petMenu.IsOpen && input.Key == 0x01) { DismissMenu(); return; }
            double now = clock.Elapsed.TotalSeconds;
            if (keyboardOn && input.Key != 0 && keyboardCompatibility.ObserveRaw(input.Key, now))
                ApplyKey(input.Key, now);
            if (mouseOn && !petMenu.IsOpen && !downAt.HasValue && input.Mouse != 0)
            {
                animation.PointerButtons(input.Mouse, input.WheelDelta, now);
                if (diagnostics != null) mouseEvents++;
            }
        }

        private void ApplyKey(int scan, double now)
        {
            if (KeyboardInput.IsNativePasswordField()) { animation.ClearInput(); return; }
            if (!animation.Press(scan, now)) return;
            redrawRequested = true;
            laughSound.Stop();
            if (diagnostics != null) keyEvents++;
        }

        private void ConfigureInput()
        {
            bool presentation = IsVisible && !paused && !disposing;
            if (!presentation && downAt.HasValue) FinishDrag(false);
            if (presentation != rendering)
            {
                rendering = presentation;
                if (rendering)
                {
                    compositionTime = null;
                    lastFrame = clock.Elapsed.TotalSeconds;
                    CompositionTarget.Rendering += OnCompositionFrame;
                    nextInputCheck = 0;
                    frameWatch.Start();
                }
                else
                {
                    frameWatch.Stop();
                    CompositionTarget.Rendering -= OnCompositionFrame;
                }
            }
            if (keyboardOn != presentation) keyboardCompatibility.Reset(presentation);
            keyboardOn = presentation;
            ConfigureInputSubscriptions();
            if (!keyboardOn) animation.ClearInput();
            if (!mouseOn) { animation.ClearPointer(); lastCursor = null; }
            if (!presentation) { animation.CancelLaugh(); animation.CancelHold(); laughSound.Stop(); }
        }

        private void ConfigureInputSubscriptions()
        {
            if (source == null) return;
            bool watchingMenu = petMenu.IsOpen && !paused && !disposing;
            SetSubscription(ref rawKeyboardOn, KeyboardInput.KeyboardUsage, keyboardOn || watchingMenu);
            SetSubscription(ref rawMouseOn, KeyboardInput.MouseUsage, rendering || watchingMenu);
            mouseOn = rendering && rawMouseOn;
        }

        private void SetSubscription(ref bool actual, ushort device, bool desired)
        {
            if (actual == desired) return;
            if (KeyboardInput.Subscribe(source.Handle, device, desired)) actual = desired;
            else DesktopApp.Record(profile, new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        }

        private void DisplayGeometryChanged(object sender, EventArgs args)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (disposing || source == null) return;
                DismissMenu();
                SyncDpi();
                Persist();
            }));
        }

        private void UserSessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs args)
        {
            if (args.Reason != Microsoft.Win32.SessionSwitchReason.SessionLock && args.Reason != Microsoft.Win32.SessionSwitchReason.SessionUnlock) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (disposing || source == null) return;
                paused = args.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock;
                if (paused) DismissMenu();
                ConfigureInput();
            }));
        }

        private void Persist()
        {
            preferences.Location = desktopOrigin;
            preferences.LocationHeight = TypingDesk.BaseHeight;
            Action save = preferences.PrepareSave();
            // Serialize atomic file replacements, even for rapid successive picks.
            lastSave = lastSave.ContinueWith(completed =>
            {
                try { save(); }
                catch (IOException error) { DesktopApp.Record(profile, error); }
                catch (UnauthorizedAccessException error) { DesktopApp.Record(profile, error); }
            }, TaskScheduler.Default);
        }

        private void Report()
        {
            if (diagnostics == null || source == null) return;
            try
            {
                var position = desktopOrigin;
                File.WriteAllText(diagnostics, string.Format(CultureInfo.InvariantCulture,
                    "{{\"pid\":{0},\"handle\":{1},\"x\":{2},\"y\":{3},\"width\":{4},\"height\":{5},\"subscribed\":{6},\"inputTicks\":{7},\"mouseSubscribed\":{8},\"mouseTicks\":{9},\"visible\":{10},\"topmost\":{11}}}",
                    Process.GetCurrentProcess().Id, source.Handle.ToInt64(), position.X, position.Y, animation.Size.Width, animation.Size.Height,
                    JsonBool(keyboardOn), keyEvents, JsonBool(mouseOn), mouseEvents, JsonBool(IsVisible), JsonBool(Topmost)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string JsonBool(bool value) { return value ? "true" : "false"; }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) return;
            disposing = true;
            if (source != null)
            {
                Persist();
                lastSave.GetAwaiter().GetResult();
            }
            DesktopInstance.GuardShutdown();
            dragWatch.Stop();
            DismissMenu();
            menuWatch.Stop();
            if (source != null)
            {
                ConfigureInput();
                source.RemoveHook(ReceiveNative);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayGeometryChanged;
            Microsoft.Win32.SystemEvents.SessionSwitch -= UserSessionChanged;
            notification.Dispose();
            notificationImage.Dispose();
            laughSound.Dispose();
            animation.Dispose();
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowPos", SetLastError = true)]
        private static extern bool BringAbovePeers(IntPtr window, IntPtr order, int left, int top, int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();


        [DllImport("user32.dll")]
        private static extern int GetMessagePos();

        [DllImport("user32.dll")]
        private static extern IntPtr SetCapture(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr GetCapture();

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
    }
}

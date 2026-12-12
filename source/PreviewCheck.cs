using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace NaiwaDesktop
{
    internal static class PreviewCheck
    {
        internal static int Run(string folder, bool sequence)
        {
            Directory.CreateDirectory(folder);
            if (KeyboardInput.ScanCode(0x1E, 0) != 0x1E || KeyboardInput.ScanCode(0x1E, 1) != 0 ||
                KeyboardInput.ScanCode(0x48, 2) != 0xE048 || KeyboardInput.ScanCode(0x48, 0) != 0x48 ||
                KeyboardInput.ScanCode(0x45, 2) != 0x45 || KeyboardInput.ScanCode(0x45, 4) != 0 ||
                KeyboardInput.ScanCode(0x45, 4, 0x13) != 0xe11d45 ||
                KeyboardInput.ScanCode(0x54, 0, 0x2c) != 0xe037) return 1;
            CharacterArtwork.ExportCharacter(Path.Combine(folder, "character.png"));
            using (var desk = new TypingDesk())
            {
                desk.VerifyReach();
                desk.VerifyReach(true);
                desk.Resize(1.6);
                desk.VerifyPointer();
                desk.VerifyNumberPad();
                desk.VerifyNavigation();
                desk.Advance(1.5, .10, null, true);
                Bitmap idle = desk.Render(1.5);
                int formerMatX = 145 * idle.Width / TypingDesk.ArtWidth;
                int formerMatY = (373 + TypingDesk.StageTop) * idle.Height / TypingDesk.ArtHeight;
                if (idle.GetPixel(formerMatX, formerMatY).A != 0)
                    throw new InvalidOperationException("The area next to the mouse should be transparent.");
                idle.Save(Path.Combine(folder, "idle.png"), ImageFormat.Png);
                if (!desk.Press(0x1E, 2)) return 1; // A
                desk.Advance(2.07, .10, new PointF(460, 347), true);
                desk.Render(2.07).Save(Path.Combine(folder, "key-a.png"), ImageFormat.Png);
                desk.ClearInput();
                if (!desk.Press(0x26, 3)) return 1; // L
                desk.Advance(3.07, .10, new PointF(163, 347), true);
                desk.Render(3.07).Save(Path.Combine(folder, "key-l.png"), ImageFormat.Png);
                desk.ClearInput();
                if (!desk.Press(0x4c, 3.4)) return 1; // Number-pad 5
                desk.Advance(3.47, .10, new PointF(523, 75), true);
                desk.Render(3.47).Save(Path.Combine(folder, "key-numpad.png"), ImageFormat.Png);
                desk.ClearInput();
                if (!desk.Press(0xe048, 3.7)) return 1;
                desk.Advance(3.77, .10, new PointF(523, 75), true);
                desk.Render(3.77).Save(Path.Combine(folder, "key-navigation.png"), ImageFormat.Png);
                if (sequence)
                {
                    string frames = Path.Combine(folder, "frames");
                    Directory.CreateDirectory(frames);
                    int[] sample = { 0x1e, 0x26, 0xe048, 0xe04d, 0xe047, 0x45, 0x47, 0x4c, 0x52, 0xe01c };
                    Point[] track = { new Point(280, 160), new Point(126, 65), new Point(465, 65),
                        new Point(465, 265), new Point(126, 265), new Point(280, 160) };
                    desk.ClearInput();
                    Point cursor = track[0];
                    const int typingStart = 94, keyInterval = 8;
                    int typingEnd = typingStart + sample.Length * keyInterval;
                    for (int i = 0; i < typingEnd + 20; i++)
                    {
                        double now = 6 + i / 25.0;
                        if (i >= typingStart && i < typingEnd && (i - typingStart) % keyInterval == 0)
                            desk.Press(sample[(i - typingStart) / keyInterval], now);
                        if (i == 49) desk.Press(0x1e, now);
                        if (i == 24) desk.PointerButtons(MouseTransitions.LeftDown, 0, now);
                        if (i == 28) desk.PointerButtons(MouseTransitions.LeftUp, 0, now);
                        if (i == 56) desk.PointerButtons(MouseTransitions.RightDown, 0, now);
                        if (i == 60) desk.PointerButtons(MouseTransitions.RightUp, 0, now);
                        if (i == 70 || i == 73) desk.PointerButtons(MouseTransitions.Wheel, 120, now);
                        if (i == 80 || i == 83) desk.PointerButtons(MouseTransitions.Wheel, -120, now);
                        if (i >= 8 && i <= 88)
                        {
                            float segment = (i - 8) / 16f;
                            int start = Math.Min((int)segment, track.Length - 2);
                            float amount = segment - start;
                            amount = amount * amount * (3 - 2 * amount);
                            Point from = track[start], to = track[start + 1];
                            var next = new Point((int)(from.X + (to.X - from.X) * amount),
                                (int)(from.Y + (to.Y - from.Y) * amount));
                            if (next != cursor) desk.MovePointer(next.X - cursor.X, next.Y - cursor.Y, now);
                            cursor = next;
                        }
                        if (i == typingStart)
                        {
                            var besideHead = new Point(523, 75);
                            desk.MovePointer(besideHead.X - cursor.X, besideHead.Y - cursor.Y, now);
                            cursor = besideHead;
                        }
                        desk.Advance(now, .04, new PointF(cursor.X, cursor.Y), true);
                        Bitmap frame = desk.Render(now);
                        DrawPreviewCursor(frame, cursor);
                        frame.Save(Path.Combine(frames, i.ToString("D3") + ".png"), ImageFormat.Png);
                        if (i == 25) frame.Save(Path.Combine(folder, "mouse-left.png"), ImageFormat.Png);
                        if (i == 57) frame.Save(Path.Combine(folder, "mouse-right.png"), ImageFormat.Png);
                        if (i == 72) frame.Save(Path.Combine(folder, "mouse-wheel.png"), ImageFormat.Png);
                    }
                }
                PreviewSleep(desk, folder, sequence);
                PreviewWardrobeAndLaugh(desk, folder, sequence);
                desk.VerifySleep();
                desk.VerifyGazeControls();
                PreviewAppearances(desk, folder, sequence);
                PreviewExpressions(desk, folder, sequence);
                desk.VerifyIdleReactions(300);
                PreviewIdleReactions(desk, folder, sequence);
                desk.VerifyPink(520);
                PreviewPink(desk, folder, sequence);
                PreviewSharedReactions(desk, folder, sequence);
                PreviewDeskStyles(desk, folder);
                PreviewCollections(desk, folder);
            }
            return 0;
        }

        // Capture every set at the exact same instant. Changing the clothes
        // must not advance the simulation or leave glasses on the next test.
        private static void OutfitSheet(TypingDesk desk, double now, string folder, string pose)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--outfits") < 0) return;
            Outfit previous = desk.Outfit;
            const int width = 240, height = 216;
            try
            {
                using (var page = new Bitmap(width * OutfitSet.All.Length, 2 * height))
                using (var g = Graphics.FromImage(page))
                {
                    g.Clear(Color.FromArgb(240, 237, 230));
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    for (int col = 0; col < OutfitSet.All.Length; col++)
                    for (int row = 0; row < 2; row++)
                    {
                        Outfit outfit = OutfitSet.All[col].Wear();
                        outfit.RoundGlasses = row == 1;
                        desk.Outfit = outfit;
                        Bitmap frame = desk.Render(now);
                        for (int x = 0; x < frame.Width; x++)
                            if (frame.GetPixel(x, 0).A >= 24)
                                throw new InvalidOperationException("Clipped headwear: " + desk.Appearance +
                                    " " + pose + " " + outfit.Hat + " glasses=" + outfit.RoundGlasses);
                        g.DrawImage(frame, new Rectangle(col * width, row * height, width, height));
                    }
                    page.Save(Path.Combine(folder, "sets-" + desk.Appearance + "-" + pose + ".png"), ImageFormat.Png);
                }
            }
            finally { desk.Outfit = previous; }
        }

        private static void PreviewCollections(TypingDesk desk, string folder)
        {
            desk.ClearInput();
            desk.ClearPointer();
            desk.CancelLaugh();
            desk.CancelHold();
            double now = 1600;
            foreach (Appearance look in Enum.GetValues(typeof(Appearance)))
            {
                desk.Appearance = look;
                desk.Advance(now, .2, null, false);
                foreach (OutfitSet set in OutfitSet.All)
                {
                    desk.Outfit = set.Wear();
                    desk.Render(now).Save(Path.Combine(folder, "wear-" + look + "-" + set.Hat + ".png"), ImageFormat.Png);
                }
                desk.Outfit = OutfitSet.All[(1 + (int)look) % OutfitSet.All.Length].Wear();
                desk.Press(0x1e, now);
                desk.Press(0x1f, now + .12);
                desk.Press(0x20, now + .24);
                desk.Advance(now + .30, .06, null, true);
                OutfitSheet(desk, now + .30, folder, "Typing");
                desk.Render(now + .30).Save(Path.Combine(folder, "typing-" + look + ".png"), ImageFormat.Png);
                desk.Advance(now + 3.02, .1, null, true);
                desk.Render(now + 3.02).Save(Path.Combine(folder, "think-" + look + ".png"), ImageFormat.Png);
                desk.Laugh(now + 7);
                desk.Advance(now + 8.2, .1, null, true);
                desk.Render(now + 8.2).Save(Path.Combine(folder, "laugh-" + look + ".png"), ImageFormat.Png);
                desk.CancelLaugh();
                desk.ClearInput();
                desk.MovePointer(0, 0, now + 11);
                desk.Outfit = new Outfit { Hat = Headwear.Sleep, Neck = NeckAccessory.Cloud };
                double asleep = now + 11 + TypingDesk.SleepAfter + TypingDesk.DrowseFor + 1;
                for (int i = 0; i < 8; i++) desk.Advance(asleep + i * .1, .1, null, true);
                OutfitSheet(desk, asleep + .7, folder, "Sleeping");
                desk.Render(asleep + .7).Save(Path.Combine(folder, "cloud-" + look + ".png"), ImageFormat.Png);
                desk.MovePointer(1, 0, asleep + 1);
                for (int i = 0; i < 8; i++) desk.Advance(asleep + 1 + i * .1, .1, null, true);
                desk.ClearPointer();
                now = asleep + 2;
            }
            desk.Outfit = new Outfit();
        }

        private static void PreviewDeskStyles(TypingDesk desk, string folder)
        {
            double start = 1400;
            desk.Outfit = new Outfit();
            desk.ClearInput();
            desk.ClearPointer();
            desk.CancelHold();
            desk.CancelLaugh();
            desk.Appearance = Appearance.Original;
            desk.Resize(1.6);
            foreach (Appearance look in Enum.GetValues(typeof(Appearance)))
            {
                desk.ClearInput();
                desk.MovePointer(0, 0, start);
                desk.Advance(start, .2, null, true);
                // Compare a function-row key and the exposed front of the mouse.
                Bitmap before = desk.Render(start);
                int keyY = before.Height - 39, mouseY = before.Height - 97;
                Color previous = before.GetPixel(233, keyY);
                Color mouseBefore = before.GetPixel(194, mouseY);
                desk.ChangeAppearance(look, start, AppearanceTransition.Dip);
                desk.Advance(start + .10, .10, null, true);
                Bitmap first = desk.Render(start + .10);
                if (first.GetPixel(233, keyY) != previous || first.GetPixel(194, mouseY) != mouseBefore)
                    throw new InvalidOperationException("Desk changed before the character.");
                desk.Advance(start + .20, .10, null, true);
                Bitmap second = desk.Render(start + .20);
                Color next = second.GetPixel(233, keyY);
                Color mouseAfter = second.GetPixel(194, mouseY);
                desk.Advance(start + .40, .20, null, true);
                string name = Path.Combine(folder, "desk-" + look);
                Bitmap ready = desk.Render(start + .40);
                if (ready.GetPixel(233, keyY) != next || (look != Appearance.Original && next == previous))
                    throw new InvalidOperationException("Keyboard out of sync for " + look);
                if (ready.GetPixel(194, mouseY) != mouseAfter || (look != Appearance.Original && mouseBefore == mouseAfter))
                    throw new InvalidOperationException("Mouse out of sync for " + look);
                ready.Save(name + ".png", ImageFormat.Png);
                desk.Press(0x1e, start + .45);
                desk.PointerButtons(MouseTransitions.LeftDown, 0, start + .45);
                desk.Advance(start + .53, .13, null, true);
                desk.Render(start + .53).Save(name + "-press.png", ImageFormat.Png);
                desk.PointerButtons(MouseTransitions.LeftUp, 0, start + .54);
                start += 2;
            }
        }

        private static void PreviewSleep(TypingDesk desk, string folder, bool sequence)
        {
            const double quietSince = 40;
            string frames = Path.Combine(folder, "sleep-frames");
            if (sequence) Directory.CreateDirectory(frames);
            desk.ClearInput();
            desk.MovePointer(1, 0, quietSince);
            const int wakeAt = 163, sleepStill = 116;
            for (int i = 0; i < 193; i++)
            {
                double now = quietSince + TypingDesk.SleepAfter - .42 + i / 25.0;
                if (i == wakeAt) desk.MovePointer(100, -25, now);
                Point? cursor = i >= wakeAt ? new Point(462, 73) : (Point?)null;
                desk.Advance(now, .04, cursor.HasValue ? (PointF)cursor.Value : (PointF?)null, true);
                if (!sequence && i != sleepStill) continue;
                Bitmap image = desk.Render(now);
                if (cursor.HasValue) DrawPreviewCursor(image, cursor.Value);
                if (i == sleepStill) image.Save(Path.Combine(folder, "sleep.png"), ImageFormat.Png);
                if (sequence) image.Save(Path.Combine(frames, i.ToString("D3") + ".png"), ImageFormat.Png);
            }
        }

        private static void PreviewWardrobeAndLaugh(TypingDesk desk, string folder, bool sequence)
        {
            const double start = 90;
            desk.MovePointer(0, 0, start);
            desk.Advance(start, .10, new PointF(323, 66), true);
            desk.Outfit = new Outfit { RoundGlasses = true, Neck = NeckAccessory.GreenBow };
            desk.Render(start).Save(Path.Combine(folder, "outfit-green-bow.png"), ImageFormat.Png);
            desk.Outfit = new Outfit { Hat = Headwear.Santa, Neck = NeckAccessory.RedScarf };
            desk.Render(start).Save(Path.Combine(folder, "outfit-christmas.png"), ImageFormat.Png);

            desk.Outfit = new Outfit();
            desk.Laugh(start);
            desk.Advance(start + .70, .04, new PointF(80, 68), false);
            desk.Render(start + .70).Save(Path.Combine(folder, "laugh.png"), ImageFormat.Png);
            desk.CancelLaugh();
            if (!sequence) return;
            string frames = Path.Combine(folder, "laugh-frames");
            string dressedFrames = Path.Combine(folder, "wardrobe-laugh-frames");
            Directory.CreateDirectory(frames);
            Directory.CreateDirectory(dressedFrames);
            for (int i = 0; i < 102; i++)
            {
                double now = start + i / 25.0;
                if (i == 8) desk.Laugh(now);
                desk.Advance(now, .04, null, false);
                string file = i.ToString("D3") + ".png";
                desk.Outfit = new Outfit();
                desk.Render(now).Save(Path.Combine(frames, file), ImageFormat.Png);
                desk.Outfit = new Outfit { Hat = Headwear.Santa, Neck = NeckAccessory.RedScarf };
                desk.Render(now).Save(Path.Combine(dressedFrames, file), ImageFormat.Png);
            }
            desk.Outfit = new Outfit();
        }

        private static void PreviewAppearances(TypingDesk desk, string folder, bool sequence)
        {
            const double start = 220;
            desk.ClearInput();
            desk.ClearPointer();
            desk.Outfit = new Outfit();
            string frames = Path.Combine(folder, "appearance-frames");
            if (sequence) Directory.CreateDirectory(frames);
            int frameCount = sequence ? 176 : 111;
            for (int i = 0; i < frameCount; i++)
            {
                double now = start + i / 25.0;
                if (i == 13) desk.ChangeAppearance(Appearance.Angel, now, AppearanceTransition.Dip);
                if (i == 31 || i == 80) desk.Press(0x1e, now);
                if (i == 61) desk.ChangeAppearance(Appearance.Devil, now, AppearanceTransition.Dip);
                if (i == 92) desk.Laugh(now);
                desk.Advance(now, .04, new PointF(524, 67), false);
                if (i == 20 && desk.Appearance != Appearance.Original) throw new InvalidOperationException("The appearance was committed before the transition ended.");
                if (i == 26 && desk.Appearance != Appearance.Angel) throw new InvalidOperationException("The angel form did not appear.");
                if (i == 75 && desk.Appearance != Appearance.Devil) throw new InvalidOperationException("The devil form did not appear.");
                if (i == 26) desk.Render(now).Save(Path.Combine(folder, "appearance-angel.png"), ImageFormat.Png);
                if (i == 34) desk.Render(now).Save(Path.Combine(folder, "angel-typing.png"), ImageFormat.Png);
                if (i == 75) desk.Render(now).Save(Path.Combine(folder, "appearance-devil.png"), ImageFormat.Png);
                if (i == 110) desk.Render(now).Save(Path.Combine(folder, "appearance-devil-laugh.png"), ImageFormat.Png);
                if (sequence) desk.Render(now).Save(Path.Combine(frames, i.ToString("D3") + ".png"), ImageFormat.Png);
            }
        }

        private static void DrawPreviewCursor(Bitmap frame, Point cursor)
        {
            using (Graphics g = Graphics.FromImage(frame))
            using (var ink = new Pen(Color.FromArgb(38, 44, 35), 1.6f))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(cursor.X * frame.Width / (float)TypingDesk.ArtWidth,
                    (cursor.Y + TypingDesk.StageTop) * frame.Height / (float)TypingDesk.ArtHeight);
                Point[] outline = { new Point(0, 0), new Point(0, 20), new Point(5, 14),
                    new Point(9, 21), new Point(12, 19), new Point(8, 12), new Point(16, 12) };
                g.FillPolygon(Brushes.WhiteSmoke, outline);
                g.DrawPolygon(ink, outline);
            }
        }

        private static void PreviewExpressions(TypingDesk desk, string folder, bool sequence)
        {
            const double start = 250;
            desk.ClearInput();
            desk.ClearPointer();
            desk.CancelLaugh();
            desk.Appearance = Appearance.Original;
            TypeFastBurst(desk, start - 1.25);
            string frames = Path.Combine(folder, "hold-frames");
            if (sequence) Directory.CreateDirectory(frames);
            int frameCount = sequence ? 61 : 15;
            for (int i = 0; i < frameCount; i++)
            {
                double now = start + i / 25.0;
                if (i == 23) desk.Press(0x1e, now);
                if (i == 34) desk.Press(0x4f, now);
                desk.Advance(now, .04, null, true);
                if (i == 14) desk.Render(now).Save(Path.Combine(folder, "expression-hold.png"), ImageFormat.Png);
                if (sequence) desk.Render(now).Save(Path.Combine(frames, i.ToString("D3") + ".png"), ImageFormat.Png);
            }
            desk.CancelHold();
            desk.Outfit = new Outfit { Hat = Headwear.Sleep };
            desk.Advance(start + 3, .10, null, false);
            desk.Render(start + 3).Save(Path.Combine(folder, "outfit-sleep-cap.png"), ImageFormat.Png);
            desk.Outfit = new Outfit();
            desk.Appearance = Appearance.Devil;
            double asleep = start + 6 + TypingDesk.SleepAfter + TypingDesk.DrowseFor;
            for (int i = 0; i <= 4; i++) desk.Advance(asleep + .1 * i, .1, null, true);
            desk.Render(asleep + .4).Save(Path.Combine(folder, "sleep-devil.png"), ImageFormat.Png);
        }

        private static void PreviewIdleReactions(TypingDesk desk, string folder, bool sequence)
        {
            const double start = 420;
            desk.ClearInput();
            desk.Outfit = new Outfit();
            desk.Appearance = Appearance.Original;
            desk.MovePointer(0, 0, start);
            desk.Press(0x1e, start);
            desk.Press(0x1f, start + .12);
            desk.Press(0x20, start + .24);
            for (int i = 0; i < 140; i++)
            {
                double now = start + .25 + i / 25.0;
                if (i == 77) desk.Press(0x26, now);
                desk.Advance(now, .04, null, true);
                if (i == 70) desk.Render(now).Save(Path.Combine(folder, "reaction-thinking.png"), ImageFormat.Png);
                if (i == 58) desk.Render(now).Save(Path.Combine(folder, "reaction-thinking-transition.png"), ImageFormat.Png);
                if (sequence) SaveReactionFrame(desk, folder, "thinking", i, now);
            }

            desk.ClearInput();
            desk.MovePointer(0, 0, start + 22);
            for (int i = 0; i < 118; i++)
            {
                double now = start + 22 + TypingDesk.SleepAfter - .4 + i / 25.0;
                if (i == 95) desk.MovePointer(8, 0, now);
                desk.Advance(now, .04, null, true);
                if (i == 34) desk.Render(now).Save(Path.Combine(folder, "reaction-early.png"), ImageFormat.Png);
                if (sequence) SaveReactionFrame(desk, folder, "early", i, now);
            }

            desk.ClearInput();
            desk.MovePointer(0, 0, start + 65);
            for (int i = 0; i < 43; i++)
            {
                double now = start + 65 + i / 25.0;
                if (i == 5) desk.PointerButtons(MouseTransitions.Wheel, 120, now);
                if (i == 10) desk.PointerButtons(MouseTransitions.Wheel, 120, now);
                desk.Advance(now, .04, null, true);
                if (i == 18) desk.Render(now).Save(Path.Combine(folder, "reaction-oops.png"), ImageFormat.Png);
                if (i == 8) desk.Render(now).Save(Path.Combine(folder, "reaction-oops-transition.png"), ImageFormat.Png);
                if (sequence) SaveReactionFrame(desk, folder, "oops", i, now);
            }
        }

        private static void PreviewPink(TypingDesk desk, string folder, bool sequence)
        {
            const double start = 590;
            desk.ClearInput();
            desk.ClearPointer();
            desk.Appearance = Appearance.Original;
            desk.Outfit = new Outfit();
            desk.MovePointer(0, 0, start);
            for (int i = 0; i < 215; i++)
            {
                double now = start + i / 25.0;
                if (i == 5) desk.ChangeAppearance(Appearance.Pink, now, AppearanceTransition.Dip);
                if (i == 37) desk.MovePointer(-27, 7, now);
                if (i == 47) desk.Press(0x1e, now);
                if (i == 75) desk.Press(0x1c, now);
                if (i == 135) desk.Laugh(now);
                PointF? cursor = i >= 36 && i < 65 ? new PointF(187, 66) : (PointF?)null;
                desk.Advance(now, .04, cursor, true);
                if (i == 30) desk.Render(now).Save(Path.Combine(folder, "pink.png"), ImageFormat.Png);
                if (i == 40) desk.Render(now).Save(Path.Combine(folder, "pink-mouse.png"), ImageFormat.Png);
                if (i == 50) desk.Render(now).Save(Path.Combine(folder, "pink-typing.png"), ImageFormat.Png);
                if (i == 86) desk.Render(now).Save(Path.Combine(folder, "pink-nod.png"), ImageFormat.Png);
                if (i == 162) desk.Render(now).Save(Path.Combine(folder, "pink-laugh.png"), ImageFormat.Png);
                if (sequence) SaveReactionFrame(desk, folder, "pink", i, now);
            }

            desk.ClearInput();
            desk.Outfit = new Outfit { RoundGlasses = true, Neck = NeckAccessory.GreenBow };
            desk.MovePointer(0, 0, start + 10);
            desk.Advance(start + 10.2, .16, null, true);
            desk.Render(start + 10.2).Save(Path.Combine(folder, "pink-outfit.png"), ImageFormat.Png);
            for (int i = 0; i < 105; i++)
            {
                double now = start + 10 + TypingDesk.SleepAfter - .25 + i / 25.0;
                if (i == 87) desk.MovePointer(18, 7, now);
                desk.Advance(now, .04, null, true);
                if (i == 80) desk.Render(now).Save(Path.Combine(folder, "pink-sleep.png"), ImageFormat.Png);
                if (sequence) SaveReactionFrame(desk, folder, "pink-sleep", i, now);
            }
        }

        private static void SaveReactionFrame(TypingDesk desk, string folder, string reaction, int index, double now)
        {
            string path = Path.Combine(folder, reaction + "-frames");
            if (index == 0) Directory.CreateDirectory(path);
            desk.Render(now).Save(Path.Combine(path, index.ToString("D3") + ".png"), ImageFormat.Png);
        }

        private static void PreviewSharedReactions(TypingDesk desk, string folder, bool sequence)
        {
            double start = 700;
            foreach (Appearance appearance in (Appearance[])Enum.GetValues(typeof(Appearance)))
            {
                desk.Appearance = appearance;
                desk.Outfit = new Outfit();
                desk.ClearInput();
                desk.ClearPointer();
                desk.CancelLaugh();
                desk.CancelHold();
                desk.MovePointer(0, 0, start);
                if (appearance == Appearance.Devil)
                {
                    desk.Advance(start + .04, .04, null, true);
                    desk.Render(start + .04).Save(Path.Combine(folder, "devil-ready.png"), ImageFormat.Png);
                }
                if (appearance == Appearance.Sigma)
                {
                    desk.VerifySigmaFace();
                    desk.Advance(start + .04, .04, null, true);
                    desk.Render(start + .04).Save(Path.Combine(folder, "sigma-ready.png"), ImageFormat.Png);
                    desk.Advance(start + .08, .04, new PointF(195, 99), true);
                    desk.Render(start + .08).Save(Path.Combine(folder, "sigma-gaze.png"), ImageFormat.Png);
                    desk.Outfit = new Outfit { RoundGlasses = true, Hat = Headwear.Santa };
                    desk.Advance(start + .12, .04, new PointF(195, 99), true);
                    desk.Render(start + .12).Save(Path.Combine(folder, "sigma-outfit.png"), ImageFormat.Png);
                    desk.Outfit = new Outfit();
                }
                desk.Press(0x1e, start);
                desk.Press(0x1f, start + .12);
                desk.Press(0x20, start + .24);
                if (appearance == Appearance.Sigma)
                {
                    desk.Advance(start + .29, .05, null, true);
                    desk.Render(start + .29).Save(Path.Combine(folder, "sigma-typing.png"), ImageFormat.Png);
                }
                double thinking = start + (appearance == Appearance.Sigma ? 3.02 : 2.87);
                if (appearance == Appearance.Sigma)
                    desk.VerifySigmaMotion(start);
                desk.Advance(thinking, .1, null, true);
                if (desk.Reaction != DeskReaction.Thinking)
                    throw new InvalidOperationException("Typing did not trigger thinking for " + appearance);
                SaveSharedStill(desk, thinking, folder, appearance, DeskReaction.Thinking);
                if (appearance == Appearance.Sigma) desk.VerifySigmaThinkingRelease(thinking + .06);
                if (appearance == Appearance.Devil)
                {
                    desk.Press(0x26, thinking + .01);
                    desk.Advance(thinking + .09, .08, null, true);
                    desk.Render(thinking + .09).Save(Path.Combine(folder, "devil-release.png"), ImageFormat.Png);
                    desk.Advance(thinking + .21, .12, null, true);
                    desk.Render(thinking + .21).Save(Path.Combine(folder, "devil-resume-key.png"), ImageFormat.Png);
                }

                desk.Press(0xe01c, start + 7);
                desk.Advance(start + 7.22, .1, null, true);
                RequireSharedReaction(desk, start + 7.48, folder, appearance, DeskReaction.Nod);

                PreviewTaps(desk, start + 8.35, folder, appearance, sequence);

                TypeFastBurst(desk, start + 15);
                desk.Advance(start + 16.19, .1, null, true);
                RequireSharedReaction(desk, start + 16.49, folder, appearance, DeskReaction.Hold);
                desk.Press(0x1e, start + 16.60);
                desk.Advance(start + 16.67, .07, null, true);
                if (desk.Reaction != DeskReaction.Hold)
                    throw new InvalidOperationException("The held expression was lost while typing for " + appearance);

                desk.PointerButtons(MouseTransitions.Wheel, -120, start + 19);
                desk.PointerButtons(MouseTransitions.Wheel, -120, start + 19.16);
                RequireSharedReaction(desk, start + 19.4, folder, appearance, DeskReaction.Oops);

                desk.Advance(start + 25, .1, null, true);
                if (desk.IsLaughing(start + 25))
                    throw new InvalidOperationException("An input gesture started laughter for " + appearance);
                desk.Laugh(start + 25);
                RequireSharedReaction(desk, start + 26.2, folder, appearance, DeskReaction.Laugh);

                desk.CancelLaugh();
                double bedtime = start + 32;
                desk.MovePointer(0, 0, bedtime);
                double drowsy = bedtime + TypingDesk.SleepAfter + .72;
                desk.Advance(drowsy, .1, null, true);
                if (desk.Reaction != DeskReaction.Early)
                    throw new InvalidOperationException("The tired face did not appear for " + appearance);
                SaveSharedStill(desk, drowsy, folder, appearance, DeskReaction.Early);
                if (appearance == Appearance.Angel)
                {
                    desk.Outfit = new Outfit { RoundGlasses = true };
                    drowsy = bedtime + TypingDesk.SleepAfter + TypingDesk.DrowseFor;
                    for (int step = 1; step <= 4; step++)
                        desk.Advance(drowsy + .1 * step, .1, null, true);
                    drowsy += .4;
                    desk.Render(drowsy).Save(Path.Combine(folder, "angel-sleep.png"), ImageFormat.Png);
                }
                desk.Press(0x1e, drowsy + .08);
                desk.Advance(drowsy + .24, .16, null, true);
                for (int n = 0; n < 4; n++) desk.VerifyTapTyping(start + 75 + 2 * n);
                if (appearance == Appearance.Sigma) desk.VerifySigmaHandoffs(start + 83);
                start += 90;
            }
        }

        private static void PreviewTaps(TypingDesk desk, double start, string folder, Appearance appearance, bool sequence)
        {
            var seen = new System.Collections.Generic.HashSet<TapGesture>();
            var gestures = Enum.GetValues(typeof(TapGesture));
            for (int i = 0; i < gestures.Length; i++)
            {
                double at = start + 1.6 * i;
                desk.Tap(at);
                TapGesture gesture = desk.CurrentTap;
                if (!seen.Add(gesture)) throw new InvalidOperationException("Tap repeated before completing a round");
                float peak = 0;
                for (int frame = 0; frame < 80; frame++)
                {
                    double now = at + frame * .02;
                    desk.Advance(now, .02, null, true);
                    if (desk.IsLaughing(now)) throw new InvalidOperationException("Tap triggered laughter");
                    if (frame == 12 || frame == 21 || frame == 24 || frame == 29 || frame == 42 || frame == 54)
                        desk.VerifyTapCoverage(now);
                    float distance = desk.VerifyTapPose();
                    peak = Math.Max(peak, distance);
                    if (sequence && appearance == Appearance.Original)
                    {
                        desk.Outfit = new Outfit { Hat = Headwear.Wizard, Neck = NeckAccessory.Mantle };
                        SaveReactionFrame(desk, folder, "tap", i * 80 + frame, now);
                        desk.Outfit = new Outfit();
                    }
                    if (appearance == Appearance.Original && (gesture == TapGesture.Wave || gesture == TapGesture.RubEye)
                        && (frame == 3 || frame == 6 || frame == 9 || frame == 12 || frame == 21 || frame == 29))
                        desk.Render(now).Save(Path.Combine(folder, "tap-" + gesture + "-" + frame + ".png"), ImageFormat.Png);
                    if (frame == (gesture == TapGesture.Wave || gesture == TapGesture.RubEye ? 24 : 13))
                    {
                        OutfitSheet(desk, now, folder, gesture.ToString());
                        string name = Path.Combine(folder, "tap-" + appearance + "-" + gesture);
                        desk.Render(now).Save(name + ".png", ImageFormat.Png);
                        if (gesture == TapGesture.Wave || gesture == TapGesture.RubEye)
                        {
                            desk.Outfit = new Outfit { Hat = Headwear.Wizard, Neck = NeckAccessory.Mantle };
                            desk.Render(now).Save(name + "-wizard.png", ImageFormat.Png);
                            desk.Outfit = new Outfit();
                        }
                    }
                }
                if (peak < 10 || desk.IsTapping(at + 1.58) || desk.VerifyTapPose() > .1f)
                    throw new InvalidOperationException("Tap travel or settling failed: " + appearance + " " + gesture + " " + peak);
            }
        }

        private static void TypeFastBurst(TypingDesk desk, double start)
        {
            int[] keys = { 0x1e, 0x1f, 0x20, 0x21, 0x22, 0x23 };
            for (int i = 0; i < keys.Length; i++) desk.Press(keys[i], start + .1 * i);
        }

        private static void RequireSharedReaction(TypingDesk desk, double now, string folder, Appearance appearance, DeskReaction reaction)
        {
            desk.Advance(now, .1, null, true);
            if (desk.Reaction != reaction)
                throw new InvalidOperationException(reaction + " did not respond to its input for " + appearance);
            SaveSharedStill(desk, now, folder, appearance, reaction);
        }

        private static void SaveSharedStill(TypingDesk desk, double now, string folder, Appearance appearance, DeskReaction reaction)
        {
            OutfitSheet(desk, now, folder, reaction.ToString());
            string name = appearance.ToString().ToLowerInvariant() + "-" + reaction.ToString().ToLowerInvariant() + ".png";
            desk.Render(now).Save(Path.Combine(folder, "shared-" + name), ImageFormat.Png);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Xml;
using System.Threading.Tasks;

namespace NaiwaDesktop
{
    internal sealed class DeskKey
    {
        internal readonly int Row;
        internal readonly float Column, Width, Height;
        internal readonly string Label;
        internal readonly bool OnNumberPad;
        internal readonly KeyGroup Group;
        internal double LitUntil;

        internal DeskKey(int row, float column, float width, float height, string label, bool onNumberPad, KeyGroup group)
        {
            Row = row;
            Column = column;
            Width = width;
            Height = height;
            Label = label;
            OnNumberPad = onNumberPad;
            Group = group;
        }
    }

    internal sealed class TypingDesk : IDisposable
    {
        internal const int StageTop = 104;
        internal const int ArtWidth = 582, ArtHeight = 438 + StageTop;
        internal const int BaseWidth = 366, BaseHeight = 340;
        internal const double SleepAfter = 28;
        internal const double DrowseFor = 2.35;
        internal const double LaughFor = 3.12;
        internal const double HoldFor = 2.05;
        internal const double NodFor = .62;
        private readonly TapArm tapArm = new TapArm();
        private readonly TapMotion tap = new TapMotion();
        private const int Awake = 0, Laughing = 1, Sleeping = 2, Drowsy = 3;
        private static readonly double[] DrowsyTimes = { 0, .50, .78, .99, 1.53, 1.78, 2.08, DrowseFor };
        private static readonly float[] DrowsyLids = { 0, .77f, .93f, .26f, .92f, .56f, .94f, 1f };
        private static readonly float[] DrowsyNods = { 0, .022f, .043f, .009f, .054f, .025f, .032f, .022f };
        private const float KeyboardUnits = 22.5f;
        private static readonly PointF LeftRest = TypingRig.LeftRest;
        private static readonly PointF RightRest = TypingRig.RightRest;
        private static readonly RectangleF KeyboardCase = new RectangleF(202, 318, 368, 108);
        private static readonly RectangleF Character = CharacterArtwork.Stage;
        private readonly Dictionary<int, DeskKey> keys = new Dictionary<int, DeskKey>();
        private readonly List<DeskKey> layout = new List<DeskKey>();
        private readonly CharacterArtwork character = new CharacterArtwork();
        private readonly ExpressionArtwork expressions = new ExpressionArtwork();
        private readonly FaceRig faceRig = new FaceRig();
        private readonly IdleReactions reactions = new IdleReactions();
        private readonly WardrobeArtwork wardrobe = new WardrobeArtwork();
        private readonly AppearanceArtwork forms = new AppearanceArtwork();
        private readonly Dictionary<Appearance, Bitmap[,]> characterFrames = new Dictionary<Appearance, Bitmap[,]>();
        private Size frameSize, desiredFrameSize;
        private readonly object sourceLock = new object();
        private volatile int preparation;
        private Appearance appearance;
        private readonly SvgArtwork keyboardSvg = new SvgArtwork("Naiwa.Keyboard.svg");
        private readonly Dictionary<Appearance, Bitmap> keyboards = new Dictionary<Appearance, Bitmap>();
        private readonly Font keyFont = new Font("Segoe UI", 7.6f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font shortCapFont = new Font("Segoe UI", 5.6f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font badgeFont = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        private Bitmap canvas, scene;
        private PointF left = LeftRest, right = RightRest;
        private PointF leftTarget = LeftRest, rightTarget = RightRest;
        private readonly DeskMouse mouse = new DeskMouse();
        private PointF gaze, typingLookAt;
        private bool mouseGrip;
        private bool followGaze = true;
        private DeskKey leftKey, rightKey;
        private double leftUntil, rightUntil, laughUntil, lastInput, typingLookUntil;
        private double sleepStarted;
        private double holdUntil, nodUntil, blinkAt;
        private float sleepBlend, breathing, headNod, holdAmount, automaticSleepCap;
        private float nodAmount, blinkAmount;
        private float sigmaThink, sigmaDrowsy;
        private float sigmaLeftReach, sigmaRightReach;
        private float devilThink, devilOops, devilLaugh, devilTired;
        private float sigmaThinkReleaseFrom;
        private double? sigmaThinkReleaseAt;
        private int breathingFrame = -1;
        private int previousPose = -1;
        private AppearanceTransition appearanceTransition;
        private Appearance fromAppearance, nextAppearance;
        private double appearanceStart;
        internal Size Size { get { return canvas.Size; } }
        private Outfit sharedOutfit;
        // A single outfit for every form, used by the preview renderer.
        internal Outfit Outfit
        {
            get { return sharedOutfit; }
            set { sharedOutfit = value; }
        }
        // The window owns one outfit per form. While an appearance transition
        // shows both forms in the same frame, each one is painted with its own
        // clothes instead of briefly wearing the other form's set.
        internal Func<Appearance, Outfit> Outfits { get; set; }
        internal Outfit OutfitFor(Appearance look) { return Outfits == null ? sharedOutfit : Outfits(look); }
        internal WardrobeArtwork Wardrobe { get { return wardrobe; } }
        internal Appearance Appearance
        {
            get { return appearance; }
            set { PrepareAppearance(value); appearance = value; }
        }
        internal DeskReaction Reaction
        {
            get
            {
                if (previousPose == Laughing) return DeskReaction.Laugh;
                if (nodAmount > 0) return DeskReaction.Nod;
                if (holdAmount > 0) return DeskReaction.Hold;
                return reactions.Current;
            }
        }
        internal bool FollowGaze
        {
            get { return followGaze; }
            set { followGaze = value; if (!value) gaze = PointF.Empty; }
        }

        internal TypingDesk()
        {
            // Physical scan codes and cap geometry are authored in the standalone keyboard SVG.
            foreach (XmlElement element in keyboardSvg.Keys())
            {
                int code = int.Parse(element.GetAttribute("data-scan"), NumberStyles.HexNumber);
                int row = int.Parse(element.GetAttribute("data-row"), CultureInfo.InvariantCulture);
                float column = float.Parse(element.GetAttribute("data-column"), CultureInfo.InvariantCulture);
                float width = float.Parse(element.GetAttribute("data-width"), CultureInfo.InvariantCulture);
                string heightAttribute = element.GetAttribute("data-height");
                float height = heightAttribute.Length == 0 ? 1 : float.Parse(heightAttribute, CultureInfo.InvariantCulture);
                var key = new DeskKey(row, column, width, height, element.GetAttribute("aria-label"),
                    element.GetAttribute("data-block") == "numpad", (KeyGroup)Enum.Parse(typeof(KeyGroup), element.GetAttribute("data-group")));
                keys.Add(code, key);
                layout.Add(key);
            }
        }

        internal void Resize(double scale, bool deferPortraits = false)
        {
            if (canvas != null) canvas.Dispose();
            if (scene != null) scene.Dispose();
            foreach (Bitmap keyboard in keyboards.Values) keyboard.Dispose();
            keyboards.Clear();
            canvas = new Bitmap((int)Math.Round(BaseWidth * scale), (int)Math.Round(BaseHeight * scale), PixelFormat.Format32bppPArgb);
            scene = new Bitmap(canvas.Width * 2, canvas.Height * 2, PixelFormat.Format32bppPArgb);
            forms.Resize(scene.Size);
            character.ResizeArms(canvas.Width / (float)ArtWidth);
            preparation++;
            desiredFrameSize = new Size((int)Math.Ceiling(ArtworkWidth(Character) * 1.55),
                (int)Math.Ceiling(ArtworkHeight(Character) * 1.55));
            // Display the existing portraits at the new window size until the filtered set is ready.
            if (frameSize.IsEmpty || !deferPortraits) SetFrameSize(desiredFrameSize);
            PrepareAppearance(Appearance);
            if (appearanceTransition != null)
            {
                PrepareAppearance(fromAppearance);
                PrepareAppearance(nextAppearance);
            }
            previousPose = -1;
        }

        private Bitmap BuildKeyboard(DeskStyle style)
        {
            var keyboard = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppPArgb);
            // Resolve small legends and rounded bevels together before scaling to desktop size.
            const int samples = 3;
            using (Bitmap deck = keyboardSvg.Render(ArtworkWidth(KeyboardCase) * samples,
                ArtworkHeight(KeyboardCase) * samples, "face-" + style.Look, "keycaps"))
            using (Graphics paint = Graphics.FromImage(deck))
            using (Graphics g = Graphics.FromImage(keyboard))
            {
                paint.SmoothingMode = SmoothingMode.AntiAlias;
                paint.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                paint.ScaleTransform(deck.Width / KeyboardCase.Width, deck.Height / KeyboardCase.Height);
                paint.TranslateTransform(-KeyboardCase.Left, -KeyboardCase.Top);
                foreach (DeskKey key in layout) DrawKey(paint, key, 0, style);
                SetRenderTransform(g);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DrawKeyboard(g, deck);
            }
            return keyboard;
        }

        internal void PrepareAppearance(Appearance look)
        {
            if (frameSize.IsEmpty) return;
            if (!keyboards.ContainsKey(look)) keyboards.Add(look, BuildKeyboard(DeskStyle.For(look)));
            if (!characterFrames.ContainsKey(look))
                lock (sourceLock) characterFrames.Add(look, character.PrepareFrames(look, frameSize));
        }

        private void SetFrameSize(Size size)
        {
            if (frameSize == size) return;
            ReleaseCharacterFrames();
            frameSize = size;
            expressions.Resize(size);
        }

        // Only source bitmap processing runs off the dispatcher. The window owns every
        // published frame, including both sides of an interrupted appearance transition.
        internal async Task<bool> PrepareDisplayAsync(Appearance choice)
        {
            int ticket = ++preparation;
            Size size = desiredFrameSize;
            var needed = new HashSet<Appearance> { choice, Appearance };
            if (appearanceTransition != null)
            {
                needed.Add(fromAppearance);
                needed.Add(nextAppearance);
            }
            if (size == frameSize) needed.RemoveWhere(characterFrames.ContainsKey);
            if (needed.Count == 0) return true;
            var ready = new Dictionary<Appearance, Bitmap[,]>();
            try
            {
                await Task.Run(() =>
                {
                    lock (sourceLock)
                    {
                        foreach (Appearance look in needed)
                        {
                            if (ticket != preparation) return;
                            ready.Add(look, character.PrepareFrames(look, size));
                        }
                    }
                });
                if (ticket != preparation) return false;
                SetFrameSize(size);
                foreach (var entry in ready) characterFrames.Add(entry.Key, entry.Value);
                ready.Clear();
                return true;
            }
            finally { DisposeFrames(ready); }
        }

        internal void VerifySigmaFace()
        {
            character.VerifySigmaFace(characterFrames[Appearance.Sigma]);
        }

        internal void VerifySigmaMotion(double start)
        {
            // Press opposite ends together and check the armature actually
            // rendered, including the shoulder displacement in local space.
            Press(0x4c, start + .30);
            for (int i = 1; i <= 5; ++i) Advance(start + .29 + i * .02, .02, null, true);
            TypingPose body = CurrentPose(Awake);
            SigmaPose arms = Muscles(body, true, true, false);
            if (TypingRig.Length(arms.LeftOffset) < 2 || TypingRig.Length(arms.RightOffset) < 2 ||
                Distance(body.Transform(arms.Left.Fingers), left) > 1 ||
                Distance(body.Transform(arms.Right.Fingers), right) > 1)
                throw new InvalidOperationException("NaiGema did not drive both shoulders and reach both keys.");
            Advance(start + .8, .4, null, true);
            PointF wrist = MouseArmArtwork.ThinkingRightArm(0).Wrist;
            for (int i = 0; i <= 25; ++i)
            {
                double at = start + 2.5 + i * .02;
                Advance(at, .02, null, true);
                arms = Muscles(CurrentPose(Awake), false, false, false);
                if (TypingRig.Length(TypingRig.Subtract(arms.Right.Wrist, wrist)) > 13)
                    throw new InvalidOperationException("NaiGema skipped a frame on the way to the cheek.");
                wrist = arms.Right.Wrist;
            }
        }

        // Replay each click action while coming off a key and interrupt at
        // different phases. The normal shuffle bag is exercised, not reseeded.
        internal void VerifySigmaHandoffs(double now)
        {
            const double dt = 1.0 / 60;
            foreach (int scan in new[] { 0x20, 0x01, 0x1e, 0x26 })
            foreach (int interrupt in new[] { 8, 18, 36, 71 })
            {
                for (int i = 0; i < 4; ++i)
                {
                    ClearInput();
                    Advance(now, .5, null, true);
                    Press(0x1e, now);
                    ArmPose previous = new ArmPose();
                    for (int frame = -7; frame < interrupt + 36; frame++)
                    {
                        now += dt;
                        if (frame == 0) Tap(now);
                        if (frame == interrupt) Press(scan, now);
                        Advance(now, dt, null, true);
                        bool key = Distance(right, RightRest) > 9;
                        TypingPose body = CurrentPose(Awake);
                        SigmaPose state = Muscles(body, false, key, tap.Lift > .008f);
                        ArmPose arm = state.Right;
                        float palm = TypingRig.Length(TypingRig.Subtract(arm.Fingers, arm.Wrist));
                        float lower = TypingRig.Length(TypingRig.Subtract(arm.Wrist, arm.Elbow));
                        if (palm < 21 || palm > 37 || lower < 13 || lower > 84)
                            throw new InvalidOperationException(string.Format("Sigma {0} cut {1}, frame {2}: palm {3}, forearm {4}",
                                CurrentTap + "/" + scan, interrupt, frame, palm, lower));
                        if (frame > -7)
                        {
                            float step = TypingRig.Length(TypingRig.Subtract(previous.Wrist, arm.Wrist));
                            PointF a = TypingRig.Unit(TypingRig.Subtract(previous.Fingers, previous.Wrist));
                            PointF b = TypingRig.Unit(TypingRig.Subtract(arm.Fingers, arm.Wrist));
                            if (a.X*b.X + a.Y*b.Y < .72f || step > 39)
                                throw new InvalidOperationException(string.Format("Sigma {0} cut {1}, frame {2}: wrist {3}, alignment {4}",
                                    CurrentTap + "/" + scan, interrupt, frame, step, a.X*b.X + a.Y*b.Y));
                        }
                        if (frame == interrupt + 16 && Distance(body.Transform(arm.Fingers), KeyCenter(keys[scan])) > 2 &&
                            (CurrentTap == TapGesture.Wave || CurrentTap == TapGesture.RubEye))
                            throw new InvalidOperationException("NaiGema missed a key after lifting the arm.");
                        previous = arm;
                    }
                }
            }
        }

        internal void VerifySigmaThinkingRelease(double now)
        {
            if (sigmaThink < .98f || !mouseGrip)
                throw new InvalidOperationException("NaiGema did not reach the thinking pose while holding the mouse.");
            PointF face = CurrentPose(Awake).Transform(CharacterArtwork.GazeOrigin);
            Press(0x26, now);
            Advance(now + .05, .05, null, true);
            PointF afterKey = CurrentPose(Awake).Transform(CharacterArtwork.GazeOrigin);
            if (sigmaThink <= 0 || sigmaThink >= .98f || Distance(face, afterKey) > 3 || !mouseGrip)
                throw new InvalidOperationException("NaiGema jumped when typing interrupted the thinking pose.");
            Advance(now + .23, .18, null, true);
            if (rightKey == null || Distance(right, KeyCenter(rightKey)) > 9)
                throw new InvalidOperationException("NaiGema's right hand missed the key after leaving its cheek.");
            Advance(now + .34, .11, null, true);
            if (sigmaThink != 0 || Reaction == DeskReaction.Thinking)
                throw new InvalidOperationException("NaiGema did not lower its thinking arm after typing.");
        }

        private void ReleaseCharacterFrames()
        {
            DisposeFrames(characterFrames);
        }

        private static void DisposeFrames(Dictionary<Appearance, Bitmap[,]> cache)
        {
            foreach (Bitmap[,] portraits in cache.Values)
                foreach (Bitmap frame in portraits)
                    if (frame != null) frame.Dispose();
            cache.Clear();
        }

        private int ArtworkWidth(RectangleF area) { return (int)Math.Ceiling(canvas.Width * area.Width / ArtWidth); }
        private int ArtworkHeight(RectangleF area) { return (int)Math.Ceiling(canvas.Height * area.Height / ArtHeight); }

        internal bool HasKey(int scanCode) { return keys.ContainsKey(scanCode); }

        internal bool Press(int scanCode, double now)
        {
            DeskKey key;
            if (!keys.TryGetValue(scanCode, out key)) return false;
            lastInput = now;
            reactions.Type(scanCode, now);
            tap.Lower(now);
            CancelLaugh();
            key.LitUntil = now + .28;
            PointF position = KeyCenter(key);
            typingLookAt = position;
            typingLookUntil = now + .42;
            if (position.X < KeyboardCase.Left + KeyboardCase.Width / 2)
            { leftTarget = position; leftUntil = now + .16; leftKey = key; }
            else
            {
                rightTarget = position;
                rightUntil = now + (tap.Lift > 0 ? .32 : sigmaThink > 0 ? .33 : DevilRightRaised ? .28 : .16);
                rightKey = key;
            }
            return true;
        }

        internal void ClearInput()
        {
            reactions.Reset();
            sigmaThink = sigmaDrowsy = 0;
            sigmaLeftReach = sigmaRightReach = 0;
            devilThink = devilOops = devilLaugh = devilTired = 0;
            sigmaThinkReleaseAt = null;
            nodUntil = nodAmount = 0;
            tap.Reset();
            leftUntil = rightUntil = typingLookUntil = 0;
            leftKey = rightKey = null;
            foreach (DeskKey key in layout) key.LitUntil = 0;
            previousPose = -1;
        }

        internal void ClearPointer()
        {
            mouse.Reset();
            mouseGrip = false;
        }

        internal void MovePointer(int dx, int dy, double now)
        {
            mouse.Move(dx, dy);
            lastInput = now;
        }

        internal void PointerButtons(MouseTransitions buttons, short wheel, double now)
        {
            mouse.Apply(buttons, wheel, now);
            if ((buttons & MouseTransitions.Wheel) != 0 && wheel != 0)
                reactions.Scroll(now, !IsLaughing(now) && now >= holdUntil && now >= nodUntil && !IsTapping(now) && appearanceTransition == null);
            else reactions.InterruptOops();
            lastInput = now;
        }

        internal void Tap(double now)
        {
            lastInput = now;
            reactions.Reset();
            CancelLaugh();
            CancelHold();
            // Finish leaving the cheek before lifting the same arm again.
            tap.Start(sigmaThink > 0 ? (sigmaThinkReleaseAt ?? now) + .31 : now, nodAmount, blinkAmount);
            nodUntil = nodAmount = 0;
        }

        internal TapGesture CurrentTap { get { return tap.Gesture; } }
        internal bool IsTapping(double now) { return tap.Active(now); }

        internal void Laugh(double now)
        {
            lastInput = now;
            reactions.Reset();
            nodUntil = nodAmount = 0;
            tap.Reset();
            holdUntil = 0;
            ClearPointer();
            gaze = PointF.Empty;
            laughUntil = now + LaughFor;
            previousPose = -1;
        }

        internal bool IsLaughing(double now) { return now < laughUntil; }

        internal void SyncLaugh(double now, double audioPosition)
        {
            if (laughUntil > 0) laughUntil = now + LaughFor - Math.Min(LaughFor, audioPosition);
        }

        internal void CancelLaugh() { laughUntil = 0; }

        private void StartHold(double now)
        {
            reactions.Reset();
            holdUntil = now + HoldFor;
        }

        internal void CancelHold() { holdUntil = holdAmount = 0; }

        internal void ChangeAppearance(Appearance choice, double now, AppearanceTransition transition)
        {
            if ((appearanceTransition == null ? Appearance : nextAppearance) == choice) return;
            PrepareAppearance(choice);
            reactions.Reset();
            fromAppearance = VisibleAppearance(now);
            nextAppearance = choice;
            appearanceStart = now;
            appearanceTransition = transition;
            if (transition == null) Appearance = choice;
            CancelHold();
            nodUntil = nodAmount = 0;
            tap.Reset();
        }

        internal bool Advance(double now, double elapsed, PointF? cursor, bool allowSleep)
        {
            if (lastInput == 0) lastInput = now;
            double quiet = now - lastInput;
            int pose = Pose(now, allowSleep);
            bool available = allowSleep && appearanceTransition == null && pose == Awake && sleepBlend == 0 &&
                now >= holdUntil && now >= nodUntil && !IsTapping(now) && reactions.Oops == 0;
            DeskReaction inputReaction = reactions.TakeKeyReaction(now, available);
            if (inputReaction == DeskReaction.Hold) StartHold(now);
            if (inputReaction == DeskReaction.Nod)
            {
                reactions.Reset();
                nodUntil = now + NodFor;
            }
            float blend = 1 - (float)Math.Exp(-39 * elapsed);
            float travel = Appearance == Appearance.Sigma ? 1 - (float)Math.Exp(-29 * elapsed) : blend;
            // KeyTravel already eases the rig back to rest. A second fast
            // return on the target itself would snap the wrist on release.
            float retreat = Appearance == Appearance.Sigma ? 1 - (float)Math.Exp(-10 * elapsed) : blend;
            bool mouseChanged = mouse.Advance(now, blend * .87f);
            bool reachMouse = pose != Laughing && now >= leftUntil;
            PointF nextLeft = Step(left, now < leftUntil ? leftTarget : LeftRest, now < leftUntil ? travel : retreat);
            if (Appearance == Appearance.Sigma && now >= leftUntil + .09) nextLeft = LeftRest;
            bool grip = reachMouse && Distance(nextLeft, LeftRest) < 9;
            if (grip) nextLeft = LeftRest;
            PointF nextRight = Step(right, now < rightUntil && !DevilRightRaised ? rightTarget : RightRest, now < rightUntil ? travel : retreat);
            if (Appearance == Appearance.Sigma && now >= rightUntil + .09) nextRight = RightRest;
            bool changed = pose == Laughing || pose != previousPose || nextLeft != left || nextRight != right || mouseChanged || grip != mouseGrip;
            if (appearanceTransition != null)
            {
                if (now - appearanceStart >= appearanceTransition.Duration)
                {
                    Appearance = nextAppearance;
                    appearanceTransition = null;
                }
                changed = true;
            }
            left = nextLeft;
            right = nextRight;
            mouseGrip = grip;
            changed |= AdvanceSleep(pose, now, elapsed);
            float cap = Math.Max(0, Math.Min(1, automaticSleepCap + (float)(elapsed / (pose == Sleeping ? .24 : -.19))));
            double holdRemaining = holdUntil - now;
            float hold = Smooth((float)Math.Min((HoldFor - holdRemaining) / .22, holdRemaining / .26));
            changed |= cap != automaticSleepCap || hold != holdAmount;
            automaticSleepCap = cap;
            holdAmount = hold;
            changed |= AdvanceFace(now, pose);
            bool sigma = Appearance == Appearance.Sigma;
            changed |= reactions.Advance(now, quiet,
                pose == Awake && allowSleep && appearanceTransition == null && holdRemaining <= 0 && now >= nodUntil && !IsTapping(now) && ClosedEyes == 0,
                pose == Drowsy, sigma ? .50 : .31);
            if (sigma)
            {
                float l = KeyTravel(sigmaLeftReach, leftUntil > now, elapsed, Distance(left, LeftRest));
                float r = KeyTravel(sigmaRightReach, rightUntil > now, elapsed, Distance(right, RightRest));
                changed |= l != sigmaLeftReach || r != sigmaRightReach;
                sigmaLeftReach = l;
                sigmaRightReach = r;
                float think = TrackSigmaThinking(now, elapsed);
                float drowsy = ReleaseGesture(sigmaDrowsy, reactions.Drowsy * (1 - reactions.SettlingToSleep), elapsed, .19);
                changed |= think != sigmaThink || drowsy != sigmaDrowsy;
                sigmaThink = think;
                sigmaDrowsy = drowsy;
            }
            else
            {
                sigmaThink = sigmaDrowsy = 0;
                sigmaLeftReach = sigmaRightReach = 0;
                sigmaThinkReleaseAt = null;
            }
            if (Appearance == Appearance.Devil)
            {
                // On interruption, settle the expression instead of snapping back in one frame.
                float think = ReleaseGesture(devilThink, reactions.Thinking, elapsed, .16);
                float oops = ReleaseGesture(devilOops, reactions.Oops, elapsed, .16);
                float tired = ReleaseGesture(devilTired, pose == Sleeping ? 1 : reactions.Drowsy, elapsed, .18);
                float target = pose == Laughing ? LaughWeight(LaughFor - laughUntil + now) : 0;
                float laugh = pose == Drowsy || pose == Sleeping ? 0 : ReleaseGesture(devilLaugh, target, elapsed, .15);
                changed |= think != devilThink || oops != devilOops || laugh != devilLaugh || tired != devilTired;
                devilThink = think;
                devilOops = oops;
                devilLaugh = laugh;
                devilTired = tired;
            }
            else devilThink = devilOops = devilLaugh = devilTired = 0;
            bool watchingKeyboard = followGaze && pose == Awake && now < typingLookUntil;
            PointF? attention = watchingKeyboard ? typingLookAt : cursor;
            PointF look = PointF.Empty;
            if (followGaze && attention.HasValue && pose == Awake)
            {
                TypingPose body = CurrentPose(pose);
                look = LookDirection(body, attention.Value);
            }
            if (followGaze && !watchingKeyboard && tap.Pose.Glance != 0)
                look = MixPoint(look, new PointF(Math.Sign(tap.Pose.Glance), -.18f), Math.Abs(tap.Pose.Glance));
            float gazeBlend = watchingKeyboard ? 1 - (float)Math.Exp(-32 * elapsed) : blend * .48f;
            PointF nextGaze = Step(gaze, look, gazeBlend, .012f);
            changed |= nextGaze != gaze;
            gaze = nextGaze;
            previousPose = pose;
            foreach (DeskKey key in layout) if (key.LitUntil > 0)
            {
                changed = true;
                if (now >= key.LitUntil) key.LitUntil = 0;
            }
            return changed;
        }

        private static float KeyTravel(float current, bool pressing, double elapsed, float distance)
        {
            if (pressing) return Math.Min(1, current + (float)(elapsed / .084));
            return Math.Min(Math.Max(0, (distance - 9) / 30), Math.Max(0, current - (float)(elapsed / .085)));
        }

        private float TrackSigmaThinking(double now, double elapsed)
        {
            float target = reactions.Thinking;
            if (target > 0 || sigmaThink <= .008f)
            {
                sigmaThinkReleaseAt = null;
                // A menu or mouse press can suspend a reaction mid-gesture.
                // Resume from the live pose instead of jumping to its peak.
                return Math.Min(target, sigmaThink + (float)(elapsed * 3.1));
            }
            if (!sigmaThinkReleaseAt.HasValue)
            {
                sigmaThinkReleaseAt = now - elapsed;
                sigmaThinkReleaseFrom = sigmaThink;
            }
            return sigmaThinkReleaseFrom * (1 - Smooth((float)((now - sigmaThinkReleaseAt.Value) / .31)));
        }

        private static float LaughWeight(double elapsed)
        {
            return Smooth((float)Math.Min(elapsed / .17, (LaughFor - elapsed) / .24));
        }

        private static float ReleaseGesture(float current, float target, double elapsed, double releaseTime)
        {
            // The event can end immediately when input resumes. Give the motion time to return.
            return Math.Max(target, current - (float)(elapsed / releaseTime));
        }

        private bool AdvanceFace(double now, int pose)
        {
            double remaining = nodUntil - now;
            float nod = pose == Awake
                ? Smooth((float)Math.Min((NodFor - remaining) / .24, remaining / .38)) : 0;
            float blink = 0;
            bool tapChanged = tap.Advance(now);
            if (pose == Awake && IsTapping(now))
            {
                blink = tap.Pose.Lids;
                blinkAt = 0;
            }
            else if (pose == Awake && nod == 0 && holdAmount == 0 && sleepBlend == 0 && reactions.Current == DeskReaction.None)
            {
                if (blinkAt == 0 || now >= blinkAt + .19)
                    blinkAt = now + 3.5 + (1 + Math.Sin(now * 1.67)) * .66;
                double time = now - blinkAt;
                blink = Smooth((float)Math.Min(time / .08, (.19 - time) / .10));
            }
            else blinkAt = 0;

            bool changed = tapChanged || nod != nodAmount || blink != blinkAmount;
            nodAmount = nod;
            blinkAmount = blink;
            return changed;
        }

        private bool AdvanceSleep(int pose, double now, double elapsed)
        {
            if (pose == Drowsy)
            {
                double progress = now - lastInput - SleepAfter;
                int step = 1;
                while (step < DrowsyTimes.Length - 1 && progress > DrowsyTimes[step]) step++;
                float amountBetween = (float)((progress - DrowsyTimes[step - 1]) / (DrowsyTimes[step] - DrowsyTimes[step - 1]));
                amountBetween = Math.Max(0, Math.Min(1, amountBetween));
                amountBetween = amountBetween * amountBetween * (3 - 2 * amountBetween);
                sleepBlend = DrowsyLids[step - 1] + (DrowsyLids[step] - DrowsyLids[step - 1]) * amountBetween;
                headNod = DrowsyNods[step - 1] + (DrowsyNods[step] - DrowsyNods[step - 1]) * amountBetween;
                return true;
            }

            bool asleep = pose == Sleeping;
            float amount = (float)(elapsed / (asleep ? .22 : -.14));
            float next = Math.Max(0, Math.Min(1, sleepBlend + amount));
            bool changed = next != sleepBlend;
            if (!asleep && sleepBlend > 0) headNod *= next / sleepBlend;
            sleepBlend = next;
            if (!asleep) return changed;

            if (previousPose != Sleeping) { sleepStarted = now; breathingFrame = -1; }
            int frame = (int)((now - sleepStarted) * 20);
            if (frame == breathingFrame) return changed;
            breathingFrame = frame;
            breathing = (float)((1 - Math.Cos(frame * Math.PI / 33)) / 2);
            headNod = .022f - .009f * breathing;
            return true;
        }

        private static PointF Step(PointF from, PointF to, float blend, float threshold = .5f)
        {
            if (Distance(from, to) < threshold) return to;
            return new PointF(from.X + (to.X - from.X) * blend, from.Y + (to.Y - from.Y) * blend);
        }

        private static float Distance(PointF a, PointF b)
        {
            return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        }

        private static PointF LookDirection(TypingPose body, PointF target)
        {
            PointF relative = TypingRig.Subtract(body.InverseTransform(target), CharacterArtwork.GazeOrigin);
            float length = Math.Max(105f, TypingRig.Length(relative));
            return new PointF(relative.X / length, relative.Y / length);
        }

        private int Pose(double now, bool allowSleep)
        {
            if (IsLaughing(now)) return Laughing;
            double idle = now - lastInput;
            if (!allowSleep || idle < SleepAfter) return Awake;
            return idle < SleepAfter + DrowseFor ? Drowsy : Sleeping;
        }

        private static PointF Project(float column, float depth)
        {
            column = KeyboardUnits - column;
            depth = 1 - depth;
            float width = 459 + 83 * depth;
            float x = 310 - width / 2 + width * column / KeyboardUnits;
            float y = 28 + 111 * depth;
            return new PointF(KeyboardCase.Left + x * KeyboardCase.Width / 620,
                KeyboardCase.Top + y * KeyboardCase.Height / 192);
        }

        private static PointF KeyCenter(DeskKey key)
        {
            return Project(key.Column + key.Width / 2, (key.Row + key.Height / 2) / 6);
        }

        internal bool ShowsKeyReach(int scan, double now)
        {
            DeskKey key = keys[scan];
            if (key.LitUntil <= now) return false;
            PointF target = KeyCenter(key);
            bool onLeft = target.X < KeyboardCase.Left + KeyboardCase.Width / 2;
            PointF rest = onLeft ? LeftRest : RightRest;
            PointF current = onLeft ? left : right;
            return (onLeft ? leftKey : rightKey) == key &&
                Distance(current, target) < Distance(rest, target);
        }

        internal void VerifyNumberPad()
        {
            int[] scans = { 0x45, 0xe035, 0x37, 0x4a, 0x47, 0x48, 0x49, 0x4e, 0x4b, 0x4c,
                0x4d, 0x4f, 0x50, 0x51, 0xe01c, 0x52, 0x53 };
            foreach (int scan in scans)
            {
                if (!Press(KeyboardInput.ScanCode((ushort)(scan & 0xff), (ushort)(scan > 0xff ? 2 : 0)), 1) ||
                    !keys[scan].OnNumberPad || keys[scan].LitUntil <= 1)
                    throw new InvalidOperationException("Missing number-pad key " + scan.ToString("X"));
            }
            if (KeyCenter(keys[0x47]).X >= KeyCenter(keys[0x08]).X || keys[0x08].LitUntil != 0 ||
                keys[0xe048].LitUntil != 0 || keys[0x1c].LitUntil != 0 || keys[0xe01c].Height != 2 ||
                keys[0x4e].Height != 2 || keys[0x52].Width != 2)
                throw new InvalidOperationException("The numeric keypad must be separate and face the pet.");
            ClearInput();
        }

        internal void VerifyNavigation()
        {
            int[] nav = { 0xe052, 0xe047, 0xe049, 0xe053, 0xe04f, 0xe051, 0xe048, 0xe04b, 0xe050, 0xe04d };
            foreach (int scan in nav)
            {
                if (!Press(KeyboardInput.ScanCode((ushort)(scan & 0xff), 2), 1) || keys[scan].LitUntil <= 1 ||
                    keys[scan & 0xff].LitUntil != 0)
                    throw new InvalidOperationException("Navigation and number-pad input are not distinct: " + scan.ToString("X"));
            }
            PointF up = KeyCenter(keys[0xe048]), down = KeyCenter(keys[0xe050]);
            if (keys.Count != 104 || KeyCenter(keys[0x47]).X >= up.X || up.X >= KeyCenter(keys[0x1c]).X ||
                up.Y <= down.Y || KeyCenter(keys[0xe04d]).X >= down.X || KeyCenter(keys[0xe04b]).X <= down.X)
                throw new InvalidOperationException("Expected a full-size keyboard with an inverted T between the main keys and number pad.");
            ClearInput();
        }

        internal void VerifyReach(bool upright = false)
        {
            if (KeyCenter(keys[0x39]).Y >= KeyCenter(keys[0x01]).Y || KeyCenter(keys[0x1e]).X <= KeyCenter(keys[0x26]).X)
                throw new InvalidOperationException("The keyboard must face the pet, with Space nearest the pet.");
            var leftKeys = new List<DeskKey>();
            var rightKeys = new List<DeskKey>();
            foreach (DeskKey key in layout)
            {
                PointF target = KeyCenter(key);
                bool useLeft = target.X < KeyboardCase.Left + KeyboardCase.Width / 2;
                (useLeft ? leftKeys : rightKeys).Add(key);
                TypingPose pose = useLeft ? TypingRig.At(target, null, upright) : TypingRig.At(null, target, upright);
                CheckArm(useLeft ? pose.Left : pose.Right, target, key.Label);
                if (upright && (pose.B != 0 || pose.C != 0))
                    throw new InvalidOperationException("NaiGema leaned sideways while typing.");
                if (TypingRig.Length(TypingRig.Subtract(pose.Transform(new PointF(313, 60)), new PointF(313, 60))) < 3)
                    throw new InvalidOperationException("The body was stationary while pressing " + key.Label);
            }
            foreach (DeskKey l in leftKeys)
                foreach (DeskKey r in rightKeys)
                {
                    PointF left = KeyCenter(l), right = KeyCenter(r);
                    TypingPose pose = TypingRig.At(left, right, upright);
                    CheckArm(pose.Left, left, l.Label);
                    CheckArm(pose.Right, right, r.Label);
                }
            PointF? lastElbow = null;
            TypingPose steady = TypingRig.At(null, null);
            foreach (PointF grip in DeskMouse.ContactsAtTravelCorners())
            {
                ArmPose moving = CheckMouseGrip(steady, grip);
                if (lastElbow.HasValue && Distance(moving.Elbow, lastElbow.Value) < 3)
                    throw new InvalidOperationException("The mouse elbow did not follow the wrist.");
                lastElbow = moving.Elbow;
                foreach (DeskKey key in rightKeys)
                {
                    PointF target = KeyCenter(key);
                    TypingPose pose = TypingRig.At(null, target, upright);
                    CheckMouseGrip(pose, grip);
                    CheckArm(pose.Right, target, key.Label);
                }
            }
        }

        internal float VerifyTapPose()
        {
            TypingPose body = CurrentPose(Awake);
            if (tap.Lift > 0)
            {
                ArmPose arm = TapArm.At(Appearance, tap.Hand, tap.Lift, tap.Swing, OutfitFor(Appearance).RoundGlasses);
                float upper = TypingRig.Length(TypingRig.Subtract(arm.Elbow, arm.Shoulder));
                float lower = TypingRig.Length(TypingRig.Subtract(arm.Wrist, arm.Elbow));
                if (upper > 82 || lower > 75 || lower < 12)
                    throw new InvalidOperationException("Tap arm out of reach: " + Appearance + " " + tap.Hand + " " + upper + "/" + lower);
                // At full lift the pivot belongs on the flank above the chest,
                // with the elbow outboard even when the hand crosses the face.
                if (tap.Lift >= .99f && Appearance != Appearance.Sigma &&
                    (arm.Shoulder.Y > 180 || arm.Shoulder.X < 395 || arm.Elbow.X < arm.Shoulder.X))
                    throw new InvalidOperationException("Raised shoulder left the flank: " + Appearance + " " + tap.Hand);
                if (tap.Hand == TapGesture.RubEye && tap.Lift >= .99f)
                {
                    PointF eye = Appearance == Appearance.Sigma ? CharacterArtwork.StagePoint(588, 220) :
                        Appearance == Appearance.Devil ? CharacterArtwork.StagePoint(600, 236) : CharacterArtwork.StagePoint(614, 203);
                    if (blinkAmount < .94f || TypingRig.Length(TypingRig.Subtract(arm.Fingers, eye)) > 28)
                        throw new InvalidOperationException("The rubbing hand missed the closed eye");
                }
            }
            PointF[] corners = DeskMouse.ContactsAtTravelCorners();
            foreach (PointF contact in corners) CheckMouseGrip(body, contact);
            TapPose current = tap.Pose;
            foreach (float angle in new[] { current.Tilt, -current.Tilt })
            {
                var sample = new TapPose(0, angle, current.Drop);
                var rest = TypingRig.At(null, null);
                sample.Apply(ref rest);
                foreach (PointF contact in corners) CheckMouseGrip(rest, contact);
                foreach (DeskKey key in layout)
                {
                    PointF target = KeyCenter(key);
                    bool leftSide = target.X < KeyboardCase.Left + KeyboardCase.Width / 2;
                    bool upright = Appearance == Appearance.Sigma;
                    TypingPose typing = leftSide ? TypingRig.At(target, null, upright, sample)
                        : TypingRig.At(null, target, upright, sample);
                    CheckArm(leftSide ? typing.Left : typing.Right, target, "tap while pressing " + key.Label);
                    if (!leftSide)
                        foreach (PointF contact in corners)
                            CheckArm(MouseArmArtwork.At(typing, contact), contact, "mouse while pressing " + key.Label,
                                MouseArmArtwork.UpperLength, MouseArmArtwork.LowerLength);
                }
            }
            return Distance(body.Transform(CharacterArtwork.GazeOrigin), CharacterArtwork.GazeOrigin);
        }

        // The elbow and forearm cover the collar even at the most acute bend.
        // Compare the resolved display pixels, including the rotated silhouette.
        internal void VerifyTapCoverage(double now)
        {
            if (tap.Lift < .1f) return;
            TypingPose body = CurrentPose(Awake);
            ArmPose arm = TapArm.At(Appearance, tap.Hand, tap.Lift, tap.Swing, OutfitFor(Appearance).RoundGlasses);
            PointF axis = TypingRig.Unit(TypingRig.Subtract(arm.Wrist, arm.Elbow));
            PointF across = new PointF(-axis.Y, axis.X);
            Func<Appearance, Outfit> savedLookup = Outfits;
            Outfit saved = Outfit;
            try
            {
                using (Bitmap plain = (Bitmap)Render(now).Clone())
                {
                    // Dress every form for this comparison so the mantle covers
                    // the same silhouette the wearer sees.
                    Outfits = null;
                    Outfit = new Outfit { Neck = NeckAccessory.Mantle };
                    Bitmap clothed = Render(now);
                    for (int along = -18; along <= 42; along += 2)
                        for (int side = -12; side <= 12; side += 2)
                        {
                            PointF p = body.Transform(TypingRig.Along(TypingRig.Along(arm.Elbow, axis, along), across, side));
                            int x = (int)(p.X * canvas.Width / ArtWidth);
                            int y = (int)((p.Y + StageTop) * canvas.Height / ArtHeight);
                            Color skin = plain.GetPixel(x, y);
                            if (skin.A != 255 || skin != clothed.GetPixel(x, y))
                                throw new InvalidOperationException(string.Format(
                                    "{0} {1} forearm is not opaque at ({2},{3}), lift {4:F2}", Appearance, tap.Hand, x, y, tap.Lift));
                        }
                }
            }
            finally { Outfits = savedLookup; Outfit = saved; }
        }

        internal void VerifyTapTyping(double now)
        {
            // Check that the hand arrives on the key even if typing interrupts the lift.
            Tap(now);
            if (CurrentTap != TapGesture.Wave && CurrentTap != TapGesture.RubEye) return;
            Advance(now + .46, .04, null, true);
            if (tap.Lift < .98f) throw new InvalidOperationException("The tap arm did not rise");
            Press(0x1e, now + .47);
            for (int i = 1; i <= 13; ++i) Advance(now + .47 + i * .02, .02, null, true);
            if (tap.Lift > 0 || IsTapping(now + .73) || !mouseGrip || Distance(right, KeyCenter(keys[0x1e])) > 1)
                throw new InvalidOperationException("The tap arm did not return to the keyboard");
            CheckArm(CurrentPose(Awake).Right, KeyCenter(keys[0x1e]), "typing after a tap");
        }

        internal void VerifyPointer()
        {
            var device = new DeskMouse();
            PointF home = device.Contact;
            device.Move(35, -20);
            device.Advance(1.03, 1);
            if (device.Contact.X <= home.X || device.Contact.Y >= home.Y) throw new InvalidOperationException("Pointer axes changed.");
            device.Apply(MouseTransitions.LeftDown | MouseTransitions.Wheel, 120, 1.06);
            device.Advance(1.09, 1);
            if (!device.ButtonDown(MouseTransitions.LeftDown, 1.09) ||
                device.ButtonDown(MouseTransitions.RightDown, 1.09) || device.WheelMovement <= 0)
                throw new InvalidOperationException("Mouse button or scroll was mapped incorrectly.");
            device.Apply(MouseTransitions.LeftUp | MouseTransitions.RightDown | MouseTransitions.Wheel, -240, 1.24);
            device.Advance(1.27, 1);
            if (device.ButtonDown(MouseTransitions.LeftDown, 1.27) ||
                !device.ButtonDown(MouseTransitions.RightDown, 1.27) || device.WheelMovement >= 0)
                throw new InvalidOperationException("Mouse release or reverse scroll was mapped incorrectly.");
            for (int i = 1; i <= 6; i++) Advance(i * .02, .02, new PointF(80, 68), false);
            if (gaze.X >= -.6f) throw new InvalidOperationException("The pupils did not look left.");
            for (int i = 7; i <= 15; i++) Advance(i * .02, .02, new PointF(540, 62), false);
            if (gaze.X <= .6f) throw new InvalidOperationException("The pupils did not look right.");
            for (int i = 16; i <= 23; i++) Advance(i * .02, .02, new PointF(311, 375), false);
            if (gaze.Y < .6f) throw new InvalidOperationException("The pupils did not look down.");
            MovePointer(25, -19, .49);
            for (int i = 1; i <= 8; i++) Advance(.49 + .025 * i, .025, null, false);
            if (!mouseGrip) throw new InvalidOperationException("The hand did not grab the moving mouse.");
            TypingPose body = CurrentPose(0);
            ArmPose arm = CheckMouseGrip(body, mouse.Contact);
            MovePointer(-50, 27, .71);
            Advance(.73, .02, null, false);
            TypingPose moved = CurrentPose(0);
            ArmPose movedArm = CheckMouseGrip(moved, mouse.Contact);
            if (moved.Transform(CharacterArtwork.GazeOrigin) != body.Transform(CharacterArtwork.GazeOrigin) ||
                movedArm.Shoulder != arm.Shoulder || Distance(movedArm.Wrist, arm.Wrist) < .5f)
                throw new InvalidOperationException("Pointer motion must move the arm without dragging the torso.");
            Press(0x1e, .74); // A is on the free-hand side.
            PointF distractedByCursor = new PointF(65, 66);
            Advance(.88, .15, distractedByCursor, false);
            Advance(.89, .01, distractedByCursor, false);
            if (gaze.X < .18f || gaze.Y < .6f)
                throw new InvalidOperationException("The pupils did not look toward the pressed key while the pointer was on the left.");
            if (!mouseGrip) throw new InvalidOperationException("Typing with the free hand released the mouse.");
            CheckMouseGrip(CurrentPose(0), mouse.Contact);
            CheckArm(CurrentPose(0).Right, KeyCenter(keys[0x1e]), "A with mouse held");
            Press(0xe048, .90); // Up is on the mouse-hand side.
            MovePointer(50, -27, .99);
            Advance(1.01, .12, distractedByCursor, false);
            if (mouseGrip) throw new InvalidOperationException("The mouse hand did not release to type.");
            Advance(1.15, .14, distractedByCursor, false);
            if (!mouseGrip) throw new InvalidOperationException("The mouse hand did not return after typing.");
            CheckMouseGrip(CurrentPose(0), mouse.Contact);
            Advance(1.29, .14, distractedByCursor, false);
            PointF expected = LookDirection(CurrentPose(0), KeyCenter(keys[0xe048]));
            if (Distance(gaze, expected) > .08f)
                throw new InvalidOperationException("The pupils left the latest key during a short typing pause.");
            for (int i = 0; i < 7; i++) Advance(1.33 + .02 * i, .02, distractedByCursor, false);
            if (gaze.X > -.75f || gaze.Y > .35f)
                throw new InvalidOperationException("The pupils did not return to the pointer after typing.");
            ClearInput();
            ClearPointer();
            Advance(1.47, .02, null, false);
        }

        private static ArmPose CheckMouseGrip(TypingPose pose, PointF contact)
        {
            ArmPose arm = MouseArmArtwork.At(pose, contact);
            CheckArm(arm, contact, "mouse grip", MouseArmArtwork.UpperLength, MouseArmArtwork.LowerLength);
            return arm;
        }

        internal void VerifySleep()
        {
            const double start = 100, bedtime = start + SleepAfter, sleeping = bedtime + DrowseFor;
            ClearInput();
            MovePointer(1, 0, start);
            Advance(bedtime - .01, .02, null, true);
            if (previousPose != Awake || ClosedEyes != 0)
                throw new InvalidOperationException("The pet fell asleep before the idle timeout.");

            Advance(bedtime + .75, .1, null, true);
            float firstNod = CurrentPose(Drowsy).D;
            float firstClosure = ClosedEyes;
            Advance(bedtime + 1.02, .1, null, true);
            if (previousPose != Drowsy || CurrentPose(Drowsy).D <= firstNod + .015f || ClosedEyes >= firstClosure)
                throw new InvalidOperationException("The pet did not nod and briefly rouse before sleeping.");
            Advance(sleeping - .01, .1, null, true);
            Advance(sleeping + .1, .1, null, true);
            if (previousPose != Sleeping || ClosedEyes != 1 || !mouseGrip)
                throw new InvalidOperationException("Idle did not finish in the closed-eye resting pose.");
            TypingPose firstBreath = CurrentPose(Sleeping);
            Advance(sleeping + 1.4, .1, null, true);
            if (Math.Abs(CurrentPose(Sleeping).D - firstBreath.D) < .002f)
                throw new InvalidOperationException("The sleeping pet did not breathe.");
            CheckMouseGrip(CurrentPose(Sleeping), mouse.Contact);

            MovePointer(6, -4, sleeping + 1.5);
            Advance(sleeping + 1.52, .02, new PointF(470, 78), true);
            if (previousPose != Awake || ClosedEyes >= 1)
                throw new InvalidOperationException("Mouse movement did not start waking the pet.");
            Advance(sleeping + 1.66, .14, new PointF(470, 78), true);
            if (ClosedEyes != 0) throw new InvalidOperationException("The eyes failed to open after mouse movement.");

            double secondBedtime = sleeping + 1.5 + SleepAfter;
            Advance(secondBedtime + .58, .1, null, true);
            if (previousPose != Drowsy || ClosedEyes <= 0) throw new InvalidOperationException("The pet did not become drowsy again.");
            double secondSleep = secondBedtime + DrowseFor;
            Advance(secondSleep - .01, .1, null, true);
            Advance(secondSleep + .10, .1, null, true);
            if (previousPose != Sleeping || ClosedEyes != 1) throw new InvalidOperationException("The pet did not fall asleep again.");
            Press(0x1e, secondSleep + .11);
            Advance(secondSleep + .13, .02, null, true);
            if (previousPose != Awake || ClosedEyes <= 0 || ClosedEyes >= 1)
                throw new InvalidOperationException("A keystroke did not wake the pet smoothly.");
            Advance(secondSleep + .27, .14, null, true);
            if (ClosedEyes != 0) throw new InvalidOperationException("The eyes failed to open after typing.");
        }

        internal void VerifyGazeControls()
        {
            ClearInput();
            var cursor = new PointF(80, 68);
            for (int i = 0; i < 3; i++) Advance(210 + i * .02, .10, cursor, false);
            if (gaze.X >= -.6f) throw new InvalidOperationException("Gaze tracking did not start.");
            FollowGaze = false;
            Advance(210.1, .10, cursor, false);
            if (!gaze.IsEmpty) throw new InvalidOperationException("The gaze switch did not reset the pupils.");
            Press(0x1e, 210.2);
            Advance(210.3, .10, cursor, false);
            if (!gaze.IsEmpty) throw new InvalidOperationException("Typing moved the eyes while gaze tracking was off.");
            FollowGaze = true;
            Advance(210.8, .10, cursor, false);
            if (gaze.X >= -.4f) throw new InvalidOperationException("Gaze tracking did not resume.");
            Laugh(211);
            Advance(211.4, .10, cursor, false);
            if (previousPose != Laughing || !gaze.IsEmpty)
                throw new InvalidOperationException("The pupils tracked the cursor during the laugh.");
            Advance(211 + LaughFor + .01, .10, cursor, false);
            if (previousPose != Awake || gaze.X >= -.4f)
                throw new InvalidOperationException("Gaze tracking did not resume after laughing.");
        }

        internal void VerifyIdleReactions(double start)
        {
            ClearInput();
            Appearance = Appearance.Original;
            MovePointer(0, 0, start);
            Press(0x1e, start + .5);
            Advance(start + 3.2, .1, null, true);
            if (Reaction != DeskReaction.None)
                throw new InvalidOperationException("A single keystroke entered the thinking pose.");
            Press(0x1e, start + 4);
            Press(0x1f, start + 4.15);
            Press(0x20, start + 4.34);
            Advance(start + 6.4, .1, null, true);
            if (Reaction != DeskReaction.None)
                throw new InvalidOperationException("The thinking pose started before the pause.");
            Advance(start + 6.9, .1, null, true);
            if (Reaction != DeskReaction.Thinking || reactions.Thinking != 1 || !mouseGrip)
                throw new InvalidOperationException("The thinking pose did not keep its mouse arm ready.");
            Press(0x1e, start + 7);
            Advance(start + 7.06, .06, null, true);
            if (Reaction != DeskReaction.None || (leftKey == null && rightKey == null))
                throw new InvalidOperationException("Typing did not take over from thinking.");

            MovePointer(0, 0, start + 30);
            Advance(start + 30, .1, null, true);
            double early = start + 30 + SleepAfter;
            Advance(early - .03, .1, null, true);
            Advance(early + .53, .1, null, true);
            if (Reaction != DeskReaction.Early || previousPose != Drowsy)
                throw new InvalidOperationException("The early-morning expression did not start before sleep.");
            Advance(early + DrowseFor - .1, .1, null, true);
            if (reactions.SettlingToSleep <= .5)
                throw new InvalidOperationException("The tired face was not settling into sleep.");
            Advance(early + DrowseFor + .12, .1, null, true);
            if (previousPose != Sleeping || Reaction != DeskReaction.None)
                throw new InvalidOperationException("Sleeping did not take over from the tired expression.");
            Press(0x1e, early + DrowseFor + .2);
            Advance(early + DrowseFor + .34, .14, null, true);
            if (previousPose != Awake || Reaction != DeskReaction.None)
                throw new InvalidOperationException("Keyboard input did not wake the classic form.");

            start += 70;
            ClearInput();
            MovePointer(0, 0, start);
            for (int i = 0; i <= 1100; i++)
            {
                double now = start + i / 25.0;
                Advance(now, .04, null, true);
                if (Reaction != DeskReaction.None && Reaction != DeskReaction.Early)
                    throw new InvalidOperationException("Waiting without input triggered a gesture or laughter.");
            }

            double wake = start + 45;
            MovePointer(4, -1, wake);
            Advance(wake + .2, .2, null, true);
            PointerButtons(MouseTransitions.Wheel, 120, wake + .3);
            PointerButtons(MouseTransitions.Wheel, 120, wake + .42);
            MovePointer(6, -4, wake + .51);
            Advance(wake + .65, .1, null, true);
            if (reactions.Oops != 1) throw new InvalidOperationException("Ordinary scrolling did not cause surprise.");
            PointerButtons(MouseTransitions.Wheel, 120, wake + .8);
            Advance(wake + 1.3, .06, null, true);
            if (Reaction != DeskReaction.None || !mouseGrip)
                throw new InvalidOperationException("Scrolling kept restarting the surprise.");

            Press(0x0e, wake + 2);
            Press(0xe053, wake + 2.2);
            Advance(wake + 2.6, .1, null, true);
            Press(0x0e, wake + 2.7);
            Advance(wake + 3.4, .1, null, true);
            if (Reaction != DeskReaction.None) throw new InvalidOperationException("Editing keys started a reaction.");
            Press(0x1c, wake + 3.5);
            Advance(wake + 3.73, .1, null, true);
            Advance(wake + 3.98, .1, null, true);
            if (Reaction != DeskReaction.Nod || nodAmount < .95f || !mouseGrip)
                throw new InvalidOperationException("Enter did not play a natural nod with the mouse grip intact.");
            Advance(wake + 4.38, .1, null, true);
            if (Reaction != DeskReaction.None) throw new InvalidOperationException("The nod did not settle.");
            PointerButtons(MouseTransitions.Wheel, -120, wake + 5);
            Advance(wake + 5.36, .1, null, true);
            if (Reaction != DeskReaction.Oops) throw new InvalidOperationException("A new scroll after cooldown did not react.");
        }

        internal void VerifyPink(double start)
        {
            ClearInput();
            Appearance = Appearance.Original;
            ChangeAppearance(Appearance.Pink, start, AppearanceTransition.Dip);
            Advance(start + .4, .14, null, true);
            if (Appearance != Appearance.Pink) throw new InvalidOperationException("The pink form did not appear.");
            MovePointer(0, 0, start + .5);

            double sleep = start + SleepAfter + 10;
            Advance(sleep, .25, null, true);
            if (previousPose != Sleeping || ClosedEyes != 1)
                throw new InvalidOperationException("The pink form did not fall asleep.");
            MovePointer(4, -3, sleep + .08);
            Advance(sleep + .12, .04, new PointF(480, 95), true);
            if (previousPose != Awake || ClosedEyes >= 1)
                throw new InvalidOperationException("The pink form did not wake on mouse movement.");
        }

        private static void CheckArm(ArmPose arm, PointF key, string label,
            float expectedUpper = TypingRig.UpperArm, float expectedLower = TypingRig.Forearm)
        {
            float upperProjection = TypingRig.Length(TypingRig.Subtract(arm.Elbow, arm.Shoulder));
            float lowerProjection = TypingRig.Length(TypingRig.Subtract(arm.Wrist, arm.Elbow));
            float upper = (float)Math.Sqrt(upperProjection * upperProjection + arm.ElbowDepth * arm.ElbowDepth);
            float lower = (float)Math.Sqrt(lowerProjection * lowerProjection + arm.ElbowDepth * arm.ElbowDepth);
            float error = TypingRig.Length(TypingRig.Subtract(arm.Fingers, key));
            if (Math.Abs(upper - expectedUpper) > .05f || Math.Abs(lower - expectedLower) > .05f || error > .1f)
                throw new InvalidOperationException(string.Format("Cannot reach {0} at {1}. Joint lengths {2:F2}/{3:F2}, expected {4:F2}/{5:F2}. Contact error {6:F2}.",
                    label, key, upper, lower, expectedUpper, expectedLower, error));
        }

        // The preview renderer uses the same resolve as the live WPF surface.
        internal Bitmap Render(double now)
        {
            DrawScene(now);
            var data = canvas.LockBits(new Rectangle(Point.Empty, canvas.Size), ImageLockMode.WriteOnly, canvas.PixelFormat);
            try { ResolveScene(data.Scan0, data.Stride, data.Height); }
            finally { canvas.UnlockBits(data); }
            return canvas;
        }

        internal void DrawScene(double now)
        {
            using (Graphics g = Graphics.FromImage(scene))
            {
                g.Clear(Color.Transparent);
                SetRenderTransform(g);
                int pose = Math.Max(0, previousPose);
                bool leftReaches = pose == Awake && !mouseGrip && Distance(left, LeftRest) > 9f;
                bool rightReaches = pose == Awake && !DevilRightRaised && Distance(right, RightRest) > 9f;
                bool gestureArm = pose == Awake && tap.Lift > .008f && sigmaThink <= 0 && !DevilRightRaised;
                int figure = (mouseGrip || leftReaches ? 1 : 0) + (rightReaches || gestureArm ? 2 : 0);
                TypingPose body = CurrentPose(pose);
                double? laugh = pose == Laughing ? Math.Max(0, Math.Min(LaughFor, LaughFor - (laughUntil - now))) : (double?)null;
                bool useRig = Appearance == Appearance.Sigma ||
                    (appearanceTransition != null && (fromAppearance == Appearance.Sigma || nextAppearance == Appearance.Sigma));
                SigmaPose muscles = useRig ? Muscles(body, leftReaches, rightReaches, gestureArm, laugh.HasValue ? LaughWeight(laugh.Value) : 0) : new SigmaPose();
                DrawCharacter(g, now, body, figure, laugh, gestureArm, rightReaches, muscles);
                DeskStyle style = DeskStyle.For(VisibleAppearance(now));
                DrawDesk(g, now, style);
                float armOpacity = Appearance == Appearance.Sigma || Appearance == Appearance.Devil
                    ? 1 : 1 - Smooth(reactions.Oops / .72f);
                bool grip = mouseGrip && armOpacity > 0 && !(Appearance == Appearance.Devil && (devilOops > 0 || devilLaugh > 0));
                mouse.Draw(g, now, grip, style);
                if (grip || leftReaches || rightReaches || useRig)
                    PaintAppearance(g, now, true, look => forms.DrawSkin(g, look, layer =>
                    {
                        if (look == Appearance.Sigma)
                        {
                            GraphicsState space = layer.Save();
                            using (Matrix transform = body.Matrix()) layer.MultiplyTransform(transform);
                            if (laugh.HasValue) RockWithLaughter(layer, laugh.Value, LaughWeight(laugh.Value));
                            character.DrawSigmaLeft(layer, muscles.Left);
                            tapArm.DrawSigmaForearm(layer, muscles.Right, character.RightPaw);
                            layer.Restore(space);
                            return;
                        }
                        if (grip) character.DrawMouseArm(layer, body, mouse.Contact);
                        if (leftReaches) DrawArm(layer, body.Left, true);
                        if (rightReaches && !gestureArm) DrawArm(layer, body.Right, false);
                    }, armOpacity));
                if (gestureArm && style.Look != Appearance.Sigma)
                {
                    GraphicsState placement = g.Save();
                    using (Matrix transform = body.Matrix()) g.MultiplyTransform(transform);
                    tapArm.DrawForearm(g, character, VisibleAppearance(now), tap,
                        OutfitFor(VisibleAppearance(now)).RoundGlasses, body, rightReaches);
                    g.Restore(placement);
                }
                if (pose == Awake)
                {
                    DrawKeyBadge(g, leftKey, now, style);
                    if (rightKey != leftKey) DrawKeyBadge(g, rightKey, now, style);
                }
            }
        }

        // Average four premultiplied samples per displayed pixel. This filters layers
        // together once, including rotated limbs, text and partially transparent edges.
        internal unsafe void ResolveScene(IntPtr buffer, int stride, int rows)
        {
            if (buffer == IntPtr.Zero || stride < canvas.Width * 4 || rows < canvas.Height)
                throw new ArgumentException("The display buffer does not match the current window size.");
            var src = scene.LockBits(new Rectangle(Point.Empty, scene.Size), ImageLockMode.ReadOnly, scene.PixelFormat);
            try
            {
                int width = src.Width / 2, height = src.Height / 2;
                const uint lanes = 0x00ff00ff, bias = 0x00020002;
                for (int y = 0; y < height; y++)
                {
                    uint* a = (uint*)((byte*)src.Scan0 + 2 * y * src.Stride);
                    uint* b = (uint*)((byte*)a + src.Stride);
                    uint* to = (uint*)((byte*)buffer + y * stride);
                    for (int x = 0; x < width; x++, a += 2, b += 2)
                    {
                        uint p = a[0], q = a[1], r = b[0], s = b[1];
                        if ((p | q | r | s) == 0) { to[x] = 0; continue; }
                        uint rb = ((p & lanes) + (q & lanes) + (r & lanes) + (s & lanes) + bias) >> 2;
                        uint ag = ((p >> 8 & lanes) + (q >> 8 & lanes) + (r >> 8 & lanes) + (s >> 8 & lanes) + bias) >> 2;
                        to[x] = (rb & lanes) | ((ag & lanes) << 8);
                    }
                }
            }
            finally { scene.UnlockBits(src); }
        }

        private void SetRenderTransform(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            // The frame sources are already prefiltered at the current DPI.
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(scene.Width / (float)ArtWidth, scene.Height / (float)ArtHeight);
            g.TranslateTransform(0, StageTop);
        }

        private Appearance VisibleAppearance(double now)
        {
            if (appearanceTransition == null) return Appearance;
            return AppearanceTransition.VisibleForm(fromAppearance, nextAppearance,
                (float)((now - appearanceStart) / appearanceTransition.Duration));
        }

        private void DrawDesk(Graphics g, double now, DeskStyle style)
        {
            GraphicsState transform = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(keyboards[style.Look], 0, 0);
            g.Restore(transform);
            foreach (DeskKey key in layout)
                if (key.LitUntil > now) DrawKey(g, key, Smooth((float)((key.LitUntil - now) * 8)), style);
        }

        private TypingPose CurrentPose(int pose)
        {
            bool reachesLeft = pose == Awake && !mouseGrip && Distance(left, LeftRest) > 9;
            bool reachesRight = pose == Awake && !DevilRightRaised && Distance(right, RightRest) > 9;
            PointF? rightHand = reachesRight ? right : (PointF?)null;
            bool sigma = Appearance == Appearance.Sigma;
            TapPose motion = tap.Pose;
            // Leave headroom for the halo over a hat at the apex of a bounce.
            // Limit the upward stroke of the whole rig so the hat stays seated.
            if (Appearance == Appearance.Angel && OutfitFor(Appearance).WearsHat && motion.Drop < -5)
                motion = new TapPose(motion.Time, motion.Tilt, -5 + (motion.Drop + 5) * .5f, motion.Lids, motion.Glance);
            TypingPose body = TypingRig.At(reachesLeft ? left : (PointF?)null, rightHand, sigma, motion);
            if (sigma || (!reachesLeft && !reachesRight))
            {
                // Keep the torso anchored at the desk while the shoulders settle or lift.
                float think = sigma ? Smooth(sigmaThink) : Appearance == Appearance.Devil ? devilThink : reactions.Thinking;
                float scrollLift = sigma ? .037f : .019f;
                float nod = headNod + .014f * think - scrollLift * (Appearance == Appearance.Devil ? devilOops : reactions.Oops) + .034f * nodAmount;
                float settle = 1 - Math.Max(reachesLeft ? Smooth(sigmaLeftReach) : 0,
                    reachesRight ? Smooth(sigmaRightReach) * SigmaKeyReach : 0);
                float lean = sigma ? .026f * think + .009f * SigmaCheekContact : 0;
                float tilt = sigma ? .045f * think : 0;
                body.A += (1 - body.A) * settle;
                body.B += (tilt - body.B) * settle;
                body.C += (-lean - body.C) * settle;
                body.D += (1 - nod - body.D) * settle;
                body.X += (KeyboardCase.Top * lean - body.X) * settle;
                body.Y += (KeyboardCase.Top * nod - 311 * tilt - body.Y) * settle;
                if (!reachesLeft && !reachesRight) motion.Apply(ref body);
            }
            return body;
        }

        private float ClosedEyes { get { return Smooth(sleepBlend); } }

        private static float Smooth(float amount)
        {
            float t = Math.Max(0, Math.Min(1, amount));
            return t * t * (3 - 2 * t);
        }

        private void PaintAppearance(Graphics g, double now, bool hands, Action<Appearance> actor)
        {
            if (appearanceTransition == null) actor(Appearance);
            else appearanceTransition.Draw(g, fromAppearance, nextAppearance,
                (float)Math.Max(0, Math.Min(1, (now - appearanceStart) / appearanceTransition.Duration)), hands, actor);
        }

        private void DrawCharacter(Graphics g, double now, TypingPose body, int figure, double? laugh, bool gestureArm, bool typing, SigmaPose muscles)
        {
            GraphicsState beforeFigure = g.Save();
            g.SetClip(new RectangleF(0, -StageTop, ArtWidth, KeyboardCase.Top + 6 + StageTop));
            PaintAppearance(g, now, false, look =>
            {
                GraphicsState placement = g.Save();
                using (Matrix transform = body.Matrix()) g.MultiplyTransform(transform);
                float hold = laugh.HasValue ? 0 : holdAmount;
                float drawnLaugh = laugh.HasValue ? LaughWeight(laugh.Value) : 0;
                if (drawnLaugh > 0) RockWithLaughter(g, laugh.Value, drawnLaugh);
                AccessoryPose accessories = AccessoryPose.Front;
                if (look == Appearance.Pink) accessories = AccessoryPose.Pink;
                if (look == Appearance.Angel) accessories = AccessoryPose.WhiteAngel;
                if (look == Appearance.Sigma) accessories = AccessoryPose.Sigma;
                bool sharedPose = look != Appearance.Sigma && look != Appearance.Devil;
                if (drawnLaugh > 0 && sharedPose)
                    accessories = AccessoryPose.Interpolate(accessories, AccessoryPose.Laugh, drawnLaugh);
                if (!laugh.HasValue && reactions.Thinking > 0 && sharedPose)
                    accessories = AccessoryPose.Interpolate(accessories, AccessoryPose.Thinking, reactions.Thinking);
                if (!laugh.HasValue && reactions.Drowsy > 0 && sharedPose)
                    accessories = AccessoryPose.Interpolate(accessories, AccessoryPose.Early,
                        reactions.Drowsy * (1 - reactions.SettlingToSleep));
                forms.DrawBehind(g, look, accessories);
                Outfit outfit = OutfitFor(look);
                float cap = outfit.WearsHat ? 1 : (laugh.HasValue ? 0 : Smooth(automaticSleepCap));
                if (cap > 0 && !outfit.WearsHat) outfit.Hat = Headwear.Sleep;
                accessories.FitOutfit(look, outfit, cap);
                if (cap > 0) wardrobe.DrawBehindHead(g, outfit.Hat, accessories, cap);
                if (outfit.Neck != NeckAccessory.None)
                {
                    accessories.Collar.Y += 17 * drawnLaugh;
                    if (!laugh.HasValue) accessories.Collar.Y += 9 * reactions.Thinking + 15 * reactions.Oops;
                }
                if (look == Appearance.Devil && !gestureArm)
                {
                    Action<Graphics> collar = null;
                    if (outfit.Neck != NeckAccessory.None) collar = layer => wardrobe.DrawCollar(layer, outfit, accessories);
                    DrawDevil(g, figure, hold, laugh.GetValueOrDefault(), collar);
                }
                else
                {
                    Bitmap activeTorso = null;
                    if (look == Appearance.Devil) DrawDevil(g, figure, hold, 0, null);
                    else if (look == Appearance.Sigma)
                    {
                        // A single bare chest stays visible from rest through
                        // cheek contact. Never dissolve between two arm images.
                        Bitmap torso = BodyFrame(CharacterVariant.Sigma, 3, look);
                        activeTorso = DrawSigmaFace(g, torso, hold, drawnLaugh, laugh.GetValueOrDefault(), muscles);
                    }
                    else DrawFaceAndBody(g, look, figure, hold, drawnLaugh, laugh.GetValueOrDefault());
                    // The collar sits on the shoulder, behind the elbow and hand.
                    if (gestureArm || look == Appearance.Sigma) tapArm.DrawUpper(g, look, tap, outfit.RoundGlasses, body, typing,
                        activeTorso ?? BodyFrame(CharacterArtwork.RestPose(look), figure, look), muscles.Right);
                    if (outfit.Neck != NeckAccessory.None)
                    {
                        wardrobe.DrawCollar(g, outfit, accessories);
                        if (sharedPose && !laugh.HasValue && hold == 0 && reactions.Thinking > 0)
                            DrawSupportingHand(g, look, figure, reactions.Thinking);
                    }
                }
                forms.DrawHalo(g, look, accessories, outfit.Hat, cap);
                wardrobe.DrawHeadwear(g, outfit, accessories, cap);
                if (look == Appearance.Devil && cap > 0) character.DrawHorns(g, cap);
                g.Restore(placement);
            });
            g.Restore(beforeFigure);
        }

        private Bitmap BodyFrame(CharacterVariant variant, int figure, Appearance look)
        {
            return characterFrames[look][(int)variant, CharacterArtwork.PoseFor(variant, figure, look)];
        }

        private void DrawFaceAndBody(Graphics g, Appearance look, int figure, float hold, float drawnLaugh, double laughTime)
        {
            Bitmap normal = BodyFrame(CharacterArtwork.RestPose(look), figure, look);
            if (drawnLaugh > 0)
            {
                expressions.DrawBlend(g, normal, BodyFrame(CharacterVariant.Laugh, figure, look), drawnLaugh);
                return;
            }
            if (hold > 0)
            {
                expressions.DrawBlend(g, normal, BodyFrame(CharacterVariant.Hold, figure, look), hold);
                return;
            }
            if (reactions.Drowsy > 0)
            {
                Bitmap tired = BodyFrame(CharacterVariant.Early, figure, look);
                if (reactions.SettlingToSleep > 0)
                {
                    expressions.DrawBlend(g, tired, BodyFrame(CharacterVariant.Sleep, figure, look), reactions.SettlingToSleep);
                }
                else expressions.DrawBlend(g, normal, tired, reactions.Drowsy);
                return;
            }
            if (reactions.Thinking > 0)
            {
                DrawGesture(g, normal, look, figure, CharacterVariant.ThinkRise, CharacterVariant.Think, reactions.Thinking);
                return;
            }
            if (reactions.Oops > 0)
            {
                DrawGesture(g, normal, look, figure, CharacterVariant.OopsRise, CharacterVariant.Oops, reactions.Oops);
                return;
            }
            float closure = Math.Max(Math.Max(ClosedEyes, blinkAmount), nodAmount * .38f);
            g.DrawImage(normal, CharacterArtwork.Stage);
            character.DrawExpression(g, gaze, closure, look);
        }

        private bool DevilRightRaised
        {
            get { return Appearance == Appearance.Devil && Math.Max(devilThink, Math.Max(devilOops, devilLaugh)) > .24f; }
        }

        private void DrawDevil(Graphics g, int figure, float hold, double laughTime, Action<Graphics> drawCollar)
        {
            float laugh = devilLaugh;
            float oops = devilOops * (1 - laugh);
            float think = devilThink * (1 - Math.Max(laugh, oops));
            bool liftLeft = (oops > 0 || laugh > 0) && ((figure & 1) == 0 || mouseGrip);
            bool liftRight = (oops > 0 || laugh > 0 || think > 0) && (figure & 2) == 0;
            if (liftLeft) figure |= 1;
            if (liftRight) figure |= 2;
            Bitmap body = BodyFrame(CharacterVariant.Devil, figure, Appearance.Devil);
            float lids = Math.Max(Math.Max(ClosedEyes, blinkAmount), nodAmount * .38f);
            faceRig.DrawDevil(g, body, lids, think, hold, oops, devilTired, laugh, laughTime, liftLeft, liftRight, character, drawCollar);
        }

        private float SigmaKeyReach { get { return 1 - Smooth(sigmaThink / .50f); } }
        private float SigmaCheekContact { get { return Smooth((sigmaThink - .85f) / .15f); } }

        private struct SigmaPose
        {
            internal ArmPose Left, Right;
            internal PointF LeftOffset, RightOffset;
        }

        // Solve in portrait coordinates so the mouse, cheek and keys share a
        // single skinned arm. Only the endpoint targets move between actions.
        private static ArmPose Reach(ArmPose rest, ArmPose world, TypingPose body, float weight)
        {
            rest.Elbow = MixPoint(rest.Elbow, body.InverseTransform(world.Elbow), weight);
            rest.Wrist = MixPoint(rest.Wrist, body.InverseTransform(world.Wrist), weight);
            rest.Fingers = MixPoint(rest.Fingers, body.InverseTransform(world.Fingers), weight);
            return rest;
        }

        private static PointF Deltoid(ArmPose rest, ArmPose hand, float reach)
        {
            PointF elbow = TypingRig.Subtract(hand.Elbow, rest.Elbow);
            PointF wrist = TypingRig.Subtract(hand.Wrist, rest.Wrist);
            float x = .14f * elbow.X + .055f * wrist.X;
            float y = .12f * elbow.Y + .04f * wrist.Y + 5 * reach;
            return new PointF(Math.Max(-12, Math.Min(12, x)), Math.Max(-12, Math.Min(10, y)));
        }

        private SigmaPose Muscles(TypingPose body, bool useLeft, bool useRight, bool gesture, float laugh = 0)
        {
            var pose = new SigmaPose();
            ArmPose leftRest = MouseArmArtwork.RestingLeftArm();
            ArmPose rightRest = MouseArmArtwork.ThinkingRightArm(0);
            pose.Left = Reach(leftRest, MouseArmArtwork.At(body, mouse.Contact), body, 1 - laugh);
            pose.Right = MouseArmArtwork.ThinkingRightArm(sigmaThink);
            float l = useLeft ? Smooth(sigmaLeftReach) : 0;
            float r = useRight ? Smooth(sigmaRightReach) * (1 - sigmaThink) * (1 - tap.Lift) : 0;
            if (useLeft) pose.Left = Reach(pose.Left, body.Left, body, l);
            if (gesture) pose.Right = TapArm.At(Appearance.Sigma, tap.Hand, tap.Lift, tap.Swing,
                OutfitFor(Appearance.Sigma).RoundGlasses);
            if (useRight && r > 0)
            {
                // Interpolate the wrist angle rather than the finger endpoint.
                // Opposing hand directions must not collapse the palm to zero.
                ArmPose a = pose.Right;
                // Offset the rest end of the arc. Blending a moving arm
                // towards the key twice causes a mid-flight acceleration.
                PointF elbow = body.InverseTransform(body.Right.Elbow);
                PointF wrist = body.InverseTransform(body.Right.Wrist);
                pose.Right.Elbow = TypingRig.Along(a.Elbow, TypingRig.Subtract(elbow, rightRest.Elbow), r);
                pose.Right.Wrist = TypingRig.Along(a.Wrist, TypingRig.Subtract(wrist, rightRest.Wrist), r);
                // A key at the far edge already carries the hand outwards.
                // Remove the extra sideways sweep when lowering from a wave.
                if (gesture && tap.Hand == TapGesture.Wave)
                    pose.Right.Wrist.X -= Math.Min(27, Math.Max(0, (wrist.X - rightRest.Wrist.X) * .30f)) * 4 * tap.Lift * r;
                PointF axis = TypingRig.Subtract(a.Fingers, a.Wrist);
                PointF key = TypingRig.Subtract(body.InverseTransform(body.Right.Fingers), body.InverseTransform(body.Right.Wrist));
                double from = Math.Atan2(axis.Y, axis.X), to = Math.Atan2(key.Y, key.X);
                if (from < 0 && !(gesture && tap.Hand == TapGesture.Wave)) from += Math.PI * 2;
                PointF restAxis = TypingRig.Subtract(rightRest.Fingers, rightRest.Wrist);
                double angle = from + (to - Math.Atan2(restAxis.Y, restAxis.X)) * r;
                PointF direction = new PointF((float)Math.Cos(angle), (float)Math.Sin(angle));
                pose.Right.Fingers = TypingRig.Along(pose.Right.Wrist, direction, 32 + (TypingRig.Length(key) - 32) * r);
            }
            pose.LeftOffset = Deltoid(leftRest, pose.Left, l);
            pose.RightOffset = Deltoid(rightRest, pose.Right, r);
            pose.Left.Shoulder = TypingRig.Along(leftRest.Shoulder, pose.LeftOffset, 1);
            pose.Right.Shoulder = TypingRig.Along(rightRest.Shoulder, pose.RightOffset, 1);
            return pose;
        }

        private static PointF MixPoint(PointF from, PointF to, float amount)
        {
            return TypingRig.Along(from, TypingRig.Subtract(to, from), amount);
        }

        private Bitmap DrawSigmaFace(Graphics g, Bitmap portrait, float hold, float laugh, double laughTime, SigmaPose muscles)
        {
            float thinking = Smooth(sigmaThink) * (1 - hold) * (1 - laugh);
            float drowsy = sigmaDrowsy * (1 - laugh);
            float surprise = reactions.Oops * (1 - laugh);
            FaceMotion motion = FaceRig.Thinking.At(thinking).Plus(FaceRig.Holding.At(hold))
                .Plus(FaceRig.Drowsy.At(drowsy)).Plus(FaceRig.Surprise.At(surprise))
                .Plus(FaceRig.Laughing.At(laugh * (.91f + .09f * (float)Math.Cos(laughTime * 8 * Math.PI))));

            float lids = Math.Max(Math.Max(ClosedEyes, blinkAmount), nodAmount * .38f);
            lids = Math.Max(lids, .42f * hold + .14f * thinking);
            lids = Math.Max(lids, laugh);
            PointF attention = MixPoint(gaze, new PointF(-.2f, -.30f), thinking);
            attention = MixPoint(attention, PointF.Empty, Math.Max(Math.Max(drowsy, hold * .75f), Math.Max(surprise, laugh)));
            return faceRig.Draw(g, portrait, character, attention, motion, lids, SigmaCheekContact * (1 - laugh),
                thinking > 0 || hold > 0 || drowsy > 0 || surprise > 0 || laugh > 0,
                muscles.LeftOffset, muscles.RightOffset);
        }

        // Shared portraits already contain the supporting arm. Restore just the
        // part crossing the collar, matching the two stages of DrawGesture.
        private void DrawSupportingHand(Graphics g, Appearance look, int figure, float progress)
        {
            float contact = Math.Max(0, progress * 2 - 1);
            using (var arm = new GraphicsPath())
            {
                arm.AddBezier(323, 129, 321, 141, 321, 152, 333, 156);
                arm.AddBezier(333, 156, 337, 172, 343, 195, 358, 219);
                arm.AddLine(358, 219, 425, 219);
                arm.AddBezier(425, 219, 419, 181, 368, 170, 361, 148);
                arm.AddBezier(361, 148, 358, 125, 349, 109, 323, 129);
                if (contact < 1)
                {
                    using (var offset = new Matrix())
                    {
                        offset.Translate(6, 34);
                        arm.Transform(offset);
                    }
                    DrawArmPatch(g, arm, BodyFrame(CharacterVariant.ThinkRise, figure, look), Math.Min(1, 2 * progress) - contact);
                    using (var offset = new Matrix())
                    {
                        offset.Translate(-6, -34);
                        arm.Transform(offset);
                    }
                }
                if (contact > 0) DrawArmPatch(g, arm, BodyFrame(CharacterVariant.Think, figure, look), contact);
            }
        }

        private static void DrawArmPatch(Graphics g, GraphicsPath arm, Bitmap portrait, float alpha)
        {
            GraphicsState before = g.Save();
            g.SetClip(arm, CombineMode.Intersect);
            CharacterArtwork.DrawFaded(g, portrait, CharacterArtwork.Stage, alpha);
            g.Restore(before);
        }

        private void DrawGesture(Graphics g, Bitmap normal, Appearance look, int figure,
            CharacterVariant rising, CharacterVariant full, float progress)
        {
            Bitmap midway = BodyFrame(rising, figure, look);
            if (progress < .5f) expressions.DrawBlend(g, normal, midway, progress * 2);
            else expressions.DrawBlend(g, midway, BodyFrame(full, figure, look), progress * 2 - 1);
        }

        private static void RockWithLaughter(Graphics g, double elapsed, float weight)
        {
            const float center = 311;
            float bounce = (float)Math.Sin(elapsed * 2 * Math.PI * 4);
            float sway = (float)Math.Sin(elapsed * 2 * Math.PI * 1.2);
            g.TranslateTransform(center, KeyboardCase.Top);
            g.RotateTransform(3.1f * sway * weight);
            g.ScaleTransform(1 + .017f * bounce * weight, 1 - .031f * bounce * weight);
            g.TranslateTransform(-center, -KeyboardCase.Top);
        }

        private static void DrawKeyboard(Graphics g, Bitmap keyboard)
        {
            using (var footprint = new GraphicsPath())
            {
                footprint.AddEllipse(194, 406, 381, 24);
                using (var shade = new PathGradientBrush(footprint))
                {
                    shade.CenterColor = Color.FromArgb(65, 46, 39, 24);
                    shade.SurroundColors = new[] { Color.Transparent };
                    g.FillPath(shade, footprint);
                }
            }
            g.DrawImage(keyboard, KeyboardCase);
        }

        private void DrawKey(Graphics g, DeskKey key, float amount, DeskStyle style)
        {
            float row = key.Row / 6f;
            float bottomRow = row + (key.Height - 1) / 6 + .147f;
            PointF[] face = {
                Project(key.Column + .077f, row + .012f), Project(key.Column + key.Width - .077f, row + .012f),
                Project(key.Column + key.Width - .077f, bottomRow), Project(key.Column + .077f, bottomRow)
            };
            float dip = amount * 1.65f;
            KeyFinish finish = style.Key(key.Group);
            Color cap = Mix(finish.Face, style.Pressed.Face, amount);
            Color depth = Mix(finish.Depth, style.Pressed.Depth, amount);
            bool dark = cap.GetBrightness() < .49f;
            Color legendColor = finish.Ink;
            if (amount > 0)
            {
                // Switch the legend as the key lights up, preserving contrast through the fade.
                float brightness = (cap.R * 299 + cap.G * 587 + cap.B * 114) / 1000f;
                legendColor = brightness < 128 ? Color.White : DeskStyle.Rgb(0x2a1720);
            }
            float radius = style.Angular ? 1.1f : style.Look == Appearance.Pink ? 4.3f : 2.65f;
            using (GraphicsPath shape = KeyCap(face, radius))
            using (var bottom = new SolidBrush(Mix(depth, style.Edge, .17f)))
            using (var top = new LinearGradientBrush(
                new PointF(0, face[2].Y - .6f + dip), new PointF(0, face[0].Y + .6f + dip),
                Mix(cap, Color.White, dark ? .085f : .35f), Mix(cap, depth, .22f)))
            using (var edge = new Pen(Mix(cap, Color.White, dark ? .2f : .45f), .52f))
            using (var shift = new Matrix())
            {
                // The cache already contains the lower edge of an active key.
                float baseOffset = amount > 0 ? 0 : 1.9f;
                shift.Translate(0, baseOffset);
                shape.Transform(shift);
                g.FillPath(bottom, shape);
                shift.Reset();
                shift.Translate(0, dip - baseOffset);
                shape.Transform(shift);
                g.FillPath(top, shape);
                g.DrawPath(edge, shape);
            }
            PointF center = KeyCenter(key);
            GraphicsState legend = g.Save();
            g.TranslateTransform(center.X, center.Y - .55f + dip);
            g.RotateTransform(180f);
            Font font = key.Label.Length >= 3 && key.Width < 2 ? shortCapFont : keyFont;
            float available = face[3].X - face[2].X - 1;
            if (key.Label.Length > 1)
                using (StringFormat format = StringFormat.GenericTypographic)
                {
                    float labelWidth = g.MeasureString(key.Label, font, PointF.Empty, format).Width;
                    if (labelWidth > available) g.ScaleTransform(available / labelWidth, 1);
                }
            using (var ink = new SolidBrush(legendColor))
                g.DrawString(key.Label, font, ink, PointF.Empty, centered);
            g.Restore(legend);
        }

        private static GraphicsPath KeyCap(PointF[] corners, float radius)
        {
            var path = new GraphicsPath();
            for (int i = 0; i < corners.Length; i++)
            {
                PointF corner = corners[i];
                PointF before = TypingRig.Unit(TypingRig.Subtract(corners[(i + 3) % 4], corner));
                PointF after = TypingRig.Unit(TypingRig.Subtract(corners[(i + 1) % 4], corner));
                path.AddBezier(TypingRig.Along(corner, before, radius), TypingRig.Along(corner, before, radius / 3),
                    TypingRig.Along(corner, after, radius / 3), TypingRig.Along(corner, after, radius));
            }
            path.CloseFigure();
            return path;
        }

        private void DrawKeyBadge(Graphics g, DeskKey key, double now, DeskStyle style)
        {
            if (key == null || key.LitUntil <= now) return;
            float opacity = Math.Min(1f, (float)((key.LitUntil - now) * 10));
            PointF point = KeyCenter(key);
            float width = Math.Max(27, g.MeasureString(key.Label, badgeFont).Width + 10);
            float x = point.X - width / 2, y = point.Y - 38 - 4 * (1 - opacity);
            using (GraphicsPath cap = Rounded(x, y, width, 21, style.Angular ? 4 : 8))
            using (var fill = new LinearGradientBrush(new PointF(x, y - 1), new PointF(x, y + 22),
                Color.FromArgb((int)(255 * opacity), style.Letters.Face), Color.FromArgb((int)(255 * opacity), style.Modifiers.Face)))
            using (var border = new Pen(Color.FromArgb((int)(235 * opacity), style.Angular ? style.Trim : style.Edge), 1.25f))
            using (var text = new SolidBrush(Color.FromArgb((int)(255 * opacity), style.Letters.Ink)))
            {
                g.FillPath(fill, cap);
                g.DrawPath(border, cap);
                g.DrawString(key.Label, badgeFont, text, new PointF(point.X, y + 10.5f), centered);
            }
        }

        private void DrawArm(Graphics g, ArmPose pose, bool leftSide)
        {
            PointF upper = TypingRig.Unit(TypingRig.Subtract(pose.Elbow, pose.Shoulder));
            PointF lower = TypingRig.Unit(TypingRig.Subtract(pose.Wrist, pose.Elbow));
            PointF shoulderNormal = new PointF(-upper.Y, upper.X);
            PointF wristNormal = new PointF(-lower.Y, lower.X);
            PointF elbowTangent = TypingRig.Unit(new PointF(upper.X + lower.X, upper.Y + lower.Y));
            PointF elbowNormal = TypingRig.Unit(new PointF(shoulderNormal.X + wristNormal.X, shoulderNormal.Y + wristNormal.Y));
            PointF first = TypingRig.Along(pose.Shoulder, upper, -6);
            const float shoulderWidth = 22, elbowWidth = 20, wristWidth = 11;
            PointF rootLeft = TypingRig.Along(first, shoulderNormal, shoulderWidth);
            PointF rootRight = TypingRig.Along(first, shoulderNormal, -shoulderWidth);
            PointF elbowLeft = TypingRig.Along(pose.Elbow, elbowNormal, elbowWidth);
            PointF elbowRight = TypingRig.Along(pose.Elbow, elbowNormal, -elbowWidth);
            PointF wristLeft = TypingRig.Along(pose.Wrist, wristNormal, wristWidth);
            PointF wristRight = TypingRig.Along(pose.Wrist, wristNormal, -wristWidth);
            using (var arm = new GraphicsPath())
            {
                arm.AddBezier(rootLeft, TypingRig.Along(rootLeft, upper, 26), TypingRig.Along(elbowLeft, elbowTangent, -14), elbowLeft);
                arm.AddBezier(elbowLeft, TypingRig.Along(elbowLeft, elbowTangent, 14), TypingRig.Along(wristLeft, lower, -28), wristLeft);
                arm.AddLine(wristLeft, wristRight);
                arm.AddBezier(wristRight, TypingRig.Along(wristRight, lower, -28), TypingRig.Along(elbowRight, elbowTangent, 14), elbowRight);
                arm.AddBezier(elbowRight, TypingRig.Along(elbowRight, elbowTangent, -14), TypingRig.Along(rootRight, upper, 26), rootRight);
                arm.AddBezier(rootRight, TypingRig.Along(rootRight, upper, -24),
                    TypingRig.Along(rootLeft, upper, -24), rootLeft);
                arm.CloseFigure();
                Color shoulder = Color.FromArgb(235, 193, 86);
                Color mid = CharacterPalette.MatchSkin(Color.FromArgb(242, 204, 113));
                Color handJoin = Color.FromArgb(148, 122, 81);
                var shades = new ColorBlend { Colors = new[] { shoulder, shoulder,
                    Color.FromArgb(228, 173, 76), mid, handJoin }, Positions = new[] { 0f, .18f, .39f, .66f, 1f } };
                PointF axis = TypingRig.Unit(TypingRig.Subtract(pose.Wrist, pose.Shoulder));
                using (var fill = new LinearGradientBrush(TypingRig.Along(pose.Shoulder, axis, -35),
                    TypingRig.Along(pose.Wrist, axis, 20), shades.Colors[0], shades.Colors[4]))
                {
                    fill.InterpolationColors = shades;
                    g.FillPath(fill, arm);
                    using (var volume = new PathGradientBrush(arm))
                    {
                        volume.CenterPoint = TypingRig.Along(pose.Elbow, elbowNormal, -4);
                        volume.CenterColor = Color.FromArgb(74, 255, 242, 168);
                        volume.SurroundColors = new[] { Color.FromArgb(0, 150, 95, 49) };
                        g.FillPath(volume, arm);
                    }
                }
            }

            character.DrawPaw(g, pose, leftSide);
        }

        private static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = 2 * r;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color Mix(Color a, Color b, float amount)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount), (int)(a.B + (b.B - a.B) * amount));
        }

        public void Dispose()
        {
            if (canvas != null) canvas.Dispose();
            if (scene != null) scene.Dispose();
            ReleaseCharacterFrames();
            preparation++;
            lock (sourceLock) character.Dispose();
            expressions.Dispose();
            faceRig.Dispose();
            wardrobe.Dispose();
            tapArm.Dispose();
            forms.Dispose();
            foreach (Bitmap keyboard in keyboards.Values) keyboard.Dispose();
            keyboards.Clear();
            keyFont.Dispose();
            shortCapFont.Dispose();
            badgeFont.Dispose();
            centered.Dispose();
        }
    }
}

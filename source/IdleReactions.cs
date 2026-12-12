using System;

namespace NaiwaDesktop
{
    internal enum DeskReaction { None, Thinking, Early, Oops, Hold, Nod, Laugh }

    internal sealed class IdleReactions
    {
        internal const double ThinkAfter = 2.2, ThinkFor = 2.7, OopsFor = .94;
        private const double TypingGap = 1.2, FastKeyGap = .23;
        private const double HoldPause = .65, NodPause = .20, ScrollGap = .30, RepeatDelay = 4;
        private double lastKey = double.NegativeInfinity, oopsAt, lastWheelAt = double.NegativeInfinity;
        private double nextHoldAt, nextNodAt, nextOopsAt;
        private int keysInBurst, fastKeys;
        private bool enterPressed;

        internal float Thinking { get; private set; }
        internal float Oops { get; private set; }
        internal float Drowsy { get; private set; }
        internal float SettlingToSleep { get; private set; }
        internal DeskReaction Current
        {
            get
            {
                if (Drowsy > 0) return DeskReaction.Early;
                if (Thinking > 0) return DeskReaction.Thinking;
                return Oops > 0 ? DeskReaction.Oops : DeskReaction.None;
            }
        }

        internal void Type(int scanCode, double now)
        {
            enterPressed = scanCode == 0x1c || scanCode == 0xe01c;
            if (enterPressed || scanCode == 0x0e || scanCode == 0xe053) keysInBurst = fastKeys = 0;
            else
            {
                keysInBurst = now - lastKey <= TypingGap ? Math.Min(3, keysInBurst + 1) : 1;
                fastKeys = now - lastKey <= FastKeyGap ? Math.Min(6, fastKeys + 1) : 1;
            }
            lastKey = now;
            InterruptOops();
        }

        internal void Scroll(double now, bool enabled)
        {
            if (enabled && now - lastWheelAt >= ScrollGap && now >= nextOopsAt)
            {
                Reset();
                oopsAt = now;
                nextOopsAt = now + RepeatDelay;
            }
            lastWheelAt = now;
        }

        internal void InterruptOops() { oopsAt = 0; }

        internal void Reset()
        {
            keysInBurst = fastKeys = 0;
            enterPressed = false;
            lastKey = double.NegativeInfinity;
            InterruptOops();
        }

        internal DeskReaction TakeKeyReaction(double now, bool enabled)
        {
            if (!enabled) return DeskReaction.None;
            double pause = now - lastKey;
            if (enterPressed && now >= nextNodAt && pause >= NodPause && pause <= .55)
            {
                nextNodAt = now + RepeatDelay;
                return DeskReaction.Nod;
            }
            if (fastKeys >= 6 && now >= nextHoldAt && pause >= HoldPause && pause <= 1.2)
            {
                nextHoldAt = now + RepeatDelay;
                return DeskReaction.Hold;
            }
            return DeskReaction.None;
        }

        internal bool Advance(double now, double quiet, bool awake, bool drowsy, double thinkingRamp)
        {
            float think = awake && keysInBurst >= 3 ? Envelope(now - lastKey - ThinkAfter, ThinkFor, thinkingRamp, thinkingRamp) : 0;
            if (now >= oopsAt + OopsFor) oopsAt = 0;
            float oops = awake && oopsAt > 0 ? Envelope(now - oopsAt, OopsFor, .28, .28) : 0;
            double sleepProgress = quiet - TypingDesk.SleepAfter;
            float early = drowsy ? Smooth(sleepProgress / .22) : 0;
            float settling = drowsy ? Smooth((sleepProgress - (TypingDesk.DrowseFor - .46)) / .46) : 0;
            bool changed = think != Thinking || oops != Oops || early != Drowsy || settling != SettlingToSleep;
            Thinking = think;
            Oops = oops;
            Drowsy = early;
            SettlingToSleep = settling;
            return changed;
        }

        private static float Envelope(double time, double length, double attack, double release)
        {
            return Smooth(Math.Min(time / attack, (length - time) / release));
        }

        private static float Smooth(double time)
        {
            float t = (float)Math.Max(0, Math.Min(1, time));
            return t * t * (3 - 2 * t);
        }
    }
}

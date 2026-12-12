using System;

namespace NaiwaDesktop
{
    internal enum TapGesture { Wave, RubEye, Tilt, Bounce }

    // Angles are in degrees. Drop is the vertical displacement at the top
    // of the head in stage coordinates, positive towards the desk.
    internal struct TapPose
    {
        internal readonly double Time;
        internal readonly float Tilt, Drop, Lids, Glance;

        internal TapPose(double time, float tilt = 0, float drop = 0, float lids = 0, float glance = 0)
        {
            Time = time;
            Tilt = tilt;
            Drop = drop;
            Lids = lids;
            Glance = glance;
        }

        internal void Apply(ref TypingPose body, float weight = 1)
        {
            if (Tilt == 0 && Drop == 0) return;
            // Rock around the waist. Split vertical travel between translation
            // and compression so the face keeps its proportions.
            const float x = 311, y = 318;
            double radians = Tilt * weight * Math.PI / 180;
            float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
            float height = 1 - .55f * Drop * weight / y;
            TypingPose original = body;
            float u = body.X - x, v = body.Y - y;
            body.A = c * original.A - s * height * original.B;
            body.B = s * original.A + c * height * original.B;
            body.C = c * original.C - s * height * original.D;
            body.D = s * original.C + c * height * original.D;
            body.X = x + c * u - s * height * v;
            body.Y = y + s * u + c * height * v + .45f * Drop * weight;
        }
    }

    internal sealed class TapMotion
    {
        private static readonly TapPose[][] Tracks = {
            // The torso counters the raised arm. The wrist has its own rhythm.
            new[] { new TapPose(.13, 1, 4, .76f), new TapPose(.34, -3.8f, -5, 0, .6f),
                new TapPose(.66, -2.4f, -3), new TapPose(.98, -3.6f, -5), new TapPose(1.32) },
            // Shut the eyes before contact, open them after lifting the paw away.
            new[] { new TapPose(.14, 1.6f, 4, .28f), new TapPose(.32, 3, 11, 1),
                new TapPose(.65, 3.6f, 12, 1), new TapPose(1.10, 3, 10, 1),
                new TapPose(1.25, 1, 3, .45f), new TapPose(1.38) },
            // Curious tilt, a sideways glance, then a small counter-tilt.
            new[] { new TapPose(.08, -1, 5, .82f), new TapPose(.26, 7.6f, 4, 0, .94f),
                new TapPose(.43, 7, 2, 0, .8f), new TapPose(.64, -.9f, 2), new TapPose(.76) },
            // Crouch, pop up, land and rebound.
            new[] { new TapPose(.11, 0, 15, 1), new TapPose(.26, 0, -21),
                new TapPose(.43, 0, 9, .7f), new TapPose(.55, 0, -4), new TapPose(.68) },
        };

        private readonly Random random = new Random();
        private readonly int[] order = new int[Tracks.Length];
        private int remaining;
        private double started;
        private TapPose[] track;
        private TapPose from;
        private int direction;
        private double lowerAt, lowerFor;
        private float lowerFrom, lowerSwing;
        private bool resumeAfterLower;
        internal float Lift { get; private set; }
        internal float Swing { get; private set; }
        internal TapGesture Hand { get; private set; }
        internal TapGesture Gesture { get; private set; }
        internal TapPose Pose { get; private set; }

        internal void Start(double now, float nod, float blink)
        {
            if (remaining == 0)
            {
                for (int i = 0; i < order.Length; ++i) order[i] = i;
                remaining = order.Length;
            }
            // Draw without replacement. Also exclude the previous gesture at
            // the start of a new round, even after a pause or form change.
            int options = remaining;
            if (remaining == order.Length && direction != 0)
            {
                int last = (int)Gesture;
                order[last] = order[--options];
                order[options] = last;
            }
            // The first tap after launch always introduces one of the hand gestures.
            int pick = random.Next(direction == 0 ? 2 : options);
            Gesture = (TapGesture)order[pick];
            order[pick] = order[--remaining];
            direction = Gesture == TapGesture.Tilt && random.Next(2) == 0 ? -1 : 1;
            if (lowerFor == 0) from = new TapPose(0, Pose.Tilt, Pose.Drop + nod * 10.8f, blink, Pose.Glance);
            track = Tracks[(int)Gesture];
            // Finish lowering the previous hand before changing its path.
            if (Lift > 0) Lower(now);
            resumeAfterLower = Lift > 0;
            started = resumeAfterLower ? lowerAt + lowerFor : now;
        }

        internal void Lower(double now)
        {
            resumeAfterLower = false;
            if (track == null || lowerFor > 0) return;
            if (Lift <= 0)
            {
                if (Gesture == TapGesture.Wave || Gesture == TapGesture.RubEye) Reset();
                return;
            }
            from = Pose;
            lowerAt = now;
            lowerFor = .08 + .13 * Lift;
            lowerFrom = Lift;
            lowerSwing = Swing;
        }

        private static float Ease(double time)
        {
            float t = (float)Math.Max(0, Math.Min(1, time));
            return t * t * (3 - 2 * t);
        }

        internal bool Active(double now) { return track != null && now - started < track[track.Length - 1].Time; }

        internal void Reset()
        {
            track = null;
            lowerFor = 0;
            Lift = Swing = 0;
            Pose = new TapPose();
        }

        internal bool Advance(double now)
        {
            if (track == null) return false;
            double t = now - started;
            if (lowerFor > 0)
            {
                float remaining = 1 - Ease((now - lowerAt) / lowerFor);
                Lift = lowerFrom * remaining;
                Swing = lowerSwing * remaining;
                Pose = new TapPose(0, from.Tilt * remaining, from.Drop * remaining, from.Lids * remaining, from.Glance * remaining);
                if (remaining > 0) return true;
                lowerFor = 0;
                from = new TapPose();
                if (!resumeAfterLower) { Reset(); return true; }
            }
            if (Gesture == TapGesture.Wave || Gesture == TapGesture.RubEye)
            {
                Hand = Gesture;
                double duration = track[track.Length - 1].Time;
                Lift = Ease(Math.Min(t, duration - t) / .34);
                double phase = (t - .34) / (duration - .68);
                Swing = phase <= 0 || phase >= 1 ? 0 : (float)Math.Sin(phase * 4 * Math.PI);
            }
            TapPose previous = from;
            foreach (TapPose key in track)
            {
                TapPose next = new TapPose(key.Time, direction * key.Tilt, key.Drop, key.Lids, direction * key.Glance);
                if (t < next.Time)
                {
                    float f = Ease((t - previous.Time) / (next.Time - previous.Time));
                    Pose = new TapPose(t, previous.Tilt + (next.Tilt - previous.Tilt) * f,
                        previous.Drop + (next.Drop - previous.Drop) * f,
                        previous.Lids + (next.Lids - previous.Lids) * f,
                        previous.Glance + (next.Glance - previous.Glance) * f);
                    return true;
                }
                previous = next;
            }
            Reset();
            return true;
        }
    }
}

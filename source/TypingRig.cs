using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NaiwaDesktop
{
    internal struct ArmPose
    {
        internal PointF Shoulder, Elbow, Wrist, Fingers;
        internal float ElbowDepth;
    }

    internal struct TypingPose
    {
        internal float A, B, C, D, X, Y;
        internal ArmPose Left, Right;

        internal PointF Transform(PointF point)
        {
            return new PointF(A * point.X + C * point.Y + X, B * point.X + D * point.Y + Y);
        }

        internal PointF InverseTransform(PointF point)
        {
            float x = point.X - X, y = point.Y - Y;
            float determinant = A * D - B * C;
            return new PointF((D * x - C * y) / determinant, (A * y - B * x) / determinant);
        }

        internal Matrix Matrix()
        {
            return new Matrix(A, B, C, D, X, Y);
        }
    }

    internal static class TypingRig
    {
        internal const float UpperArm = 72f, Forearm = 60f, Palm = 24f;
        private const float Reach = UpperArm + Forearm + Palm - 1.5f;
        private static readonly PointF LeftShoulder = CharacterArtwork.StagePoint(267, 606);
        private static readonly PointF RightShoulder = CharacterArtwork.StagePoint(751, 606);
        private static readonly PointF Hip = new PointF(311, 330);
        internal static readonly PointF LeftRest = CharacterArtwork.StagePoint(234, 881);
        internal static readonly PointF RightRest = CharacterArtwork.StagePoint(784, 881);

        internal static TypingPose At(PointF? left, PointF? right, bool upright = false, TapPose tap = default(TapPose))
        {
            var body = new TypingPose { A = 1, D = 1 };
            if (!left.HasValue && !right.HasValue) return body;

            PointF l = left ?? LeftRest, r = right ?? RightRest;
            float leftEffort = Length(Subtract(l, LeftRest));
            float rightEffort = Length(Subtract(r, RightRest));
            float effort = Math.Min(1, Math.Max(leftEffort, rightEffort) / 141);
            float shift = Clamp((l.X - LeftRest.X + r.X - RightRest.X) * .22f, -29, 29);
            float tilt = upright ? 0 : Clamp((rightEffort - leftEffort) * .048f + shift * .08f, -6, 6);
            double angle = tilt * Math.PI / 180;
            float cosine = (float)Math.Cos(angle), sine = (float)Math.Sin(angle);
            float wide = 1 + .012f * effort, shortBody = 1 - .092f * effort;
            body.A = cosine * wide;
            body.B = sine * wide;
            body.C = -sine * shortBody;
            body.D = cosine * shortBody;
            body.X = Hip.X + shift - body.A * Hip.X - body.C * Hip.Y;
            body.Y = Hip.Y + 13 * effort - body.B * Hip.X - body.D * Hip.Y;

            // Let the reaching hand take priority as it leaves its rest pose.
            // Fade the extra torso travel before solving the shoulder and elbow.
            float weight = Clamp(1 - (Math.Max(leftEffort, rightEffort) - 9) / 44, 0, 1);
            if (weight > 0) tap.Apply(ref body, weight);
            // Move the torso into reach before solving either elbow. Both shoulders undergo
            // exactly the same transform as the artwork, including on opposing simultaneous keys.
            float minShift = float.NegativeInfinity, maxShift = float.PositiveInfinity;
            if (left.HasValue) RequireHorizontalReach(body.Transform(LeftShoulder), l, Reach, ref minShift, ref maxShift);
            if (right.HasValue) RequireHorizontalReach(body.Transform(RightShoulder), r, Reach, ref minShift, ref maxShift);
            body.X += Clamp(0, minShift, maxShift);

            float extra = 0;
            if (left.HasValue) extra = LowerShoulder(body.Transform(LeftShoulder), l, Reach);
            if (right.HasValue) extra = Math.Max(extra, LowerShoulder(body.Transform(RightShoulder), r, Reach));
            body.Y += extra;
            if (left.HasValue) body.Left = Arm(body.Transform(LeftShoulder), l, -1);
            if (right.HasValue) body.Right = Arm(body.Transform(RightShoulder), r, 1);
            return body;
        }

        private static void RequireHorizontalReach(PointF shoulder, PointF contact, float reach, ref float minShift, ref float maxShift)
        {
            float delta = contact.X - shoulder.X;
            minShift = Math.Max(minShift, delta - reach + 8);
            maxShift = Math.Min(maxShift, delta + reach - 8);
        }

        private static float LowerShoulder(PointF shoulder, PointF fingers, float reach)
        {
            float across = fingers.X - shoulder.X;
            float available = (float)Math.Sqrt(Math.Max(0, reach * reach - across * across));
            return Math.Max(0, fingers.Y - shoulder.Y - available);
        }

        private static ArmPose Arm(PointF shoulder, PointF fingers, int side)
        {
            PointF palmDirection = Unit(Subtract(fingers, shoulder));
            PointF intendedWrist = Along(fingers, palmDirection, -Palm);
            PointF delta = Subtract(intendedWrist, shoulder);
            PointF forward = Unit(delta);
            float wristDistance = Clamp(Length(delta), UpperArm - Forearm + .5f, UpperArm + Forearm - .5f);
            PointF wrist = Along(shoulder, forward, wristDistance);
            float u = (UpperArm * UpperArm + wristDistance * wristDistance - Forearm * Forearm) / (2 * wristDistance);
            float turn = (float)Math.Sqrt(Math.Max(0, UpperArm * UpperArm - u * u));
            // At shorter reaches the elbow folds toward the camera. Its projection
            // gets shorter while both bones maintain their length in three dimensions.
            float projection = Clamp(.34f + (wristDistance - 55) / 105, .34f, 1);
            PointF elbow = Along(Along(shoulder, forward, u), new PointF(forward.Y, -forward.X), turn * side * projection);
            float depth = turn * (float)Math.Sqrt(Math.Max(0, 1 - projection * projection));
            return new ArmPose { Shoulder = shoulder, Elbow = elbow, Wrist = wrist,
                Fingers = Along(wrist, palmDirection, Palm), ElbowDepth = depth };
        }

        internal static PointF Unit(PointF p)
        {
            float length = Length(p);
            return length < .001f ? new PointF(0, 1) : new PointF(p.X / length, p.Y / length);
        }

        internal static float Length(PointF p) { return (float)Math.Sqrt(p.X * p.X + p.Y * p.Y); }
        internal static PointF Subtract(PointF a, PointF b) { return new PointF(a.X - b.X, a.Y - b.Y); }
        internal static PointF Along(PointF p, PointF direction, float amount)
        {
            return new PointF(p.X + direction.X * amount, p.Y + direction.Y * amount);
        }

        private static float Clamp(float number, float min, float max) { return Math.Max(min, Math.Min(max, number)); }
    }
}

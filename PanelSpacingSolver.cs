using System.Collections.Generic;
using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// The rule behind <see cref="WorldPanelSpacing"/>: how far a floating panel must RISE so that,
    /// seen from the eye, it keeps a clear gap from every panel already placed.
    ///
    /// Pure static, UnityEngine maths only, so it is provable in EditMode without a headset.
    ///
    /// <b>Judged in VIEW ANGLES, not metres.</b> Two panels at different depths that never touch
    /// in the world still cover each other from the eye, and that is what makes a HUD unreadable.
    ///
    /// <b>Only ever UP.</b> Panels here hang above the thing they describe; rising keeps them out
    /// of the anatomy below and moves them away from the site being worked on, where sliding
    /// sideways could carry a panel across the operative field.
    /// </summary>
    public static class PanelSpacingSolver
    {
        /// <summary>A panel's angular footprint from the eye, in degrees.</summary>
        public readonly struct ViewRect
        {
            public readonly float MinYaw, MaxYaw, MinPitch, MaxPitch;
            public readonly bool Valid;

            public ViewRect(float minYaw, float maxYaw, float minPitch, float maxPitch)
            {
                MinYaw = minYaw; MaxYaw = maxYaw; MinPitch = minPitch; MaxPitch = maxPitch;
                Valid = true;
            }

            public bool Overlaps(in ViewRect o, float gapDeg) =>
                Valid && o.Valid &&
                MinYaw - gapDeg < o.MaxYaw && o.MinYaw - gapDeg < MaxYaw &&
                MinPitch - gapDeg < o.MaxPitch && o.MinPitch - gapDeg < MaxPitch;

            public static ViewRect Union(in ViewRect a, in ViewRect b)
            {
                if (!a.Valid) return b;
                if (!b.Valid) return a;
                return new ViewRect(Mathf.Min(a.MinYaw, b.MinYaw), Mathf.Max(a.MaxYaw, b.MaxYaw),
                                    Mathf.Min(a.MinPitch, b.MinPitch), Mathf.Max(a.MaxPitch, b.MaxPitch));
            }
        }

        /// <summary>
        /// The angular box of world <paramref name="corners"/> seen from an eye at
        /// <paramref name="eye"/> looking along <paramref name="forward"/> (world up kept up).
        /// Invalid when any corner is behind the eye.
        /// </summary>
        public static ViewRect Rect(Vector3 eye, Vector3 forward, IReadOnlyList<Vector3> corners)
        {
            Vector3 f = forward.sqrMagnitude > 1e-8f ? forward.normalized : Vector3.forward;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            if (r.sqrMagnitude < 1e-6f) r = Vector3.right;
            r.Normalize();
            Vector3 u = Vector3.Cross(f, r);

            float y0 = float.MaxValue, y1 = float.MinValue, p0 = float.MaxValue, p1 = float.MinValue;
            for (int i = 0; i < corners.Count; i++)
            {
                Vector3 d = corners[i] - eye;
                float z = Vector3.Dot(d, f);
                if (z <= 0.01f) return default;
                float yaw = Mathf.Atan2(Vector3.Dot(d, r), z) * Mathf.Rad2Deg;
                float pitch = Mathf.Atan2(Vector3.Dot(d, u), z) * Mathf.Rad2Deg;
                y0 = Mathf.Min(y0, yaw); y1 = Mathf.Max(y1, yaw);
                p0 = Mathf.Min(p0, pitch); p1 = Mathf.Max(p1, pitch);
            }
            return new ViewRect(y0, y1, p0, p1);
        }

        /// <summary>
        /// The smallest lift (metres, a multiple of <paramref name="step"/>, at most
        /// <paramref name="maxLift"/>) at which <paramref name="corners"/> raised by it clear every
        /// rect in <paramref name="placed"/> by <paramref name="gapDeg"/>. Returns
        /// <paramref name="maxLift"/> with <paramref name="clear"/> false when nothing in reach is.
        /// </summary>
        public static float Lift(Vector3 eye, Vector3 forward, IReadOnlyList<Vector3> corners,
                                 IReadOnlyList<ViewRect> placed, float gapDeg, float step, float maxLift,
                                 out bool clear, List<Vector3> scratch = null) =>
            Travel(eye, forward, corners, placed, gapDeg, step, maxLift, Vector3.up, out clear, scratch);

        /// <summary>
        /// <see cref="Lift"/> along any <paramref name="direction"/> (normalised here) — DOWN for a
        /// piece that hangs under its panel and must drop clear rather than climb past it.
        /// </summary>
        public static float Travel(Vector3 eye, Vector3 forward, IReadOnlyList<Vector3> corners,
                                   IReadOnlyList<ViewRect> placed, float gapDeg, float step, float maxLift,
                                   Vector3 direction, out bool clear, List<Vector3> scratch = null)
        {
            Vector3 dir = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.up;
            scratch ??= new List<Vector3>(corners.Count);
            int steps = step > 0f ? Mathf.Max(0, Mathf.CeilToInt(maxLift / step)) : 0;
            for (int i = 0; i <= steps; i++)
            {
                float lift = Mathf.Min(i * step, maxLift);
                scratch.Clear();
                for (int c = 0; c < corners.Count; c++) scratch.Add(corners[c] + dir * lift);
                ViewRect r = Rect(eye, forward, scratch);
                if (!r.Valid) continue;   // behind the eye proves nothing about a gap

                bool hit = false;
                for (int j = 0; j < placed.Count && !hit; j++) hit = r.Overlaps(placed[j], gapDeg);
                if (!hit) { clear = true; return lift; }
            }
            clear = false;
            return maxLift;
        }
    }
}

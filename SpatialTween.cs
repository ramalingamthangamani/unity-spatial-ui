using System;
using System.Collections;
using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// The module's easing and its one animation driver.
    ///
    /// WHY THIS EXISTS WHEN THE HOST PROJECT ALREADY HAS TWEENS
    /// ---------------------------------------------------------------------------
    /// It is a deliberate duplicate. <c>SpatialUI</c> is meant to be copied into another project
    /// as a folder and work, and a module that reaches into its host's helper classes is not
    /// portable — it is merely co-located. Twenty lines of OutCubic is a much smaller price than
    /// a dependency that has to be untangled every time the module is reused. If you are adding
    /// a THIRD curve here, that is the point to reach for a real tweening library instead.
    ///
    /// Everything runs on <see cref="Time.unscaledDeltaTime"/>: spatial UI must keep animating
    /// while the simulation is paused, which is precisely when such UI tends to be open.
    /// </summary>
    public static class SpatialTween
    {
        /// <summary>Fast departure, soft arrival — DOTween's <c>Ease.OutCubic</c>: 1 − (1 − t)³.</summary>
        public static float OutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        /// <summary>
        /// Reports eased progress 0→1 through <paramref name="apply"/>, so the caller decides what
        /// moves. Composing position, scale and alpha in ONE callback rather than a coroutine per
        /// property is what stops the three halves of a reveal finishing a frame apart.
        /// </summary>
        public static IEnumerator Drive(float duration, Action<float> apply)
        {
            if (apply == null) yield break;

            if (duration <= 0f)
            {
                apply(1f);
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                apply(OutCubic(elapsed / duration));
                yield return null;
            }

            // Land exactly on the target — an eased sample never quite reaches 1.
            apply(1f);
        }
    }
}

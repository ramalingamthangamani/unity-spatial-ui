using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// Puts a popup above the control that opens it — <b>when asked, and only when asked</b>.
    ///
    /// WHY THIS SNAPS ON DEMAND RATHER THAN HOLDING THE POSE
    /// -------------------------------------------------------------------------------
    /// A constraint that re-solves every frame, or even just on Start, is the enemy of hand
    /// placement: you nudge a popup until it reads correctly, press Play, and the component puts
    /// it back. So this writes the transform on exactly two occasions — when a builder or an
    /// author asks it to, and on Start ONLY if <see cref="_snapOnStart"/> is deliberately ticked.
    /// The rest of the time the pose in the scene is the truth, and it is yours to drag.
    ///
    /// What you get in exchange for that restraint is a repeatable default: the numbers below
    /// describe the placement in words a human can reason about — how far above the control, how
    /// far to one side, how far pitched back — so "put it back where it belongs" is one button
    /// rather than an archaeology exercise.
    ///
    /// THE ROTATION IS BUILT FROM AXES, NOT FROM EULER ANGLES. Reading a pitch back off a
    /// transform's <c>eulerAngles</c> works right up until the surface passes vertical, at which
    /// point the representation wraps and the popup flips. The surface's own right axis is
    /// unaffected by how far it is pitched, so the yaw frame is recovered from that instead and
    /// the pitch is applied to a frame that was never ambiguous.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Spatial UI / Spatial Popup Anchor")]
    public class SpatialPopupAnchor : MonoBehaviour
    {
        [Header("What this popup belongs to")]
        [Tooltip("The control the popup opens from. Its position is where the placement below is " +
                 "measured from, and it is what the popup's connector should appear to point at.")]
        [SerializeField] private Transform _anchor;

        [Tooltip("The surface the control sits on — the dock root, the panel, whatever carries " +
                 "the facing this popup should share. Left empty, this transform's parent is used.")]
        [SerializeField] private Transform _surface;

        [Header("Placement")]
        [Tooltip("Metres straight up from the anchor. World up, not the surface's up: a popup " +
                 "lifts off a table the same way it lifts off a wall.")]
        [SerializeField] private float _lift = 0.12f;

        [Tooltip("Metres sideways along the surface, positive to its right. Normally zero — the " +
                 "popup belongs directly above its control. Use it when a panel is too wide to " +
                 "centre on a control near the edge: shift the BODY with this and leave the " +
                 "connector on the control, so the pairing survives the nudge.")]
        [SerializeField] private float _lateralOffset;

        [Tooltip("Degrees the popup is pitched back from vertical, in the ROOM. 0 stands it up " +
                 "facing the viewer; 90 lays it flat. 45 reads as a card held up off a table.")]
        [SerializeField, Range(0f, 90f)] private float _pitch = 45f;

        [Header("When to apply it")]
        [Tooltip("Re-apply the placement at startup. OFF by default, and that default is the " +
                 "point: with it off, a pose you positioned by hand is the one that ships. Tick " +
                 "it only when the anchor genuinely moves at runtime.")]
        [SerializeField] private bool _snapOnStart;

        private void Start()
        {
            if (_snapOnStart) SnapToAnchor();
        }

        /// <summary>
        /// Move the popup to the placement described above. Safe to call at edit time — the
        /// caller is responsible for recording undo if it wants it.
        /// </summary>
        [ContextMenu("Snap To Anchor")]
        public void SnapToAnchor()
        {
            if (!Resolve(out Transform surface)) return;

            Vector3 right = surface.right;

            transform.SetPositionAndRotation(
                _anchor.position + Vector3.up * _lift + right * _lateralOffset,
                Quaternion.LookRotation(FlatForward(right), Vector3.up) *
                    Quaternion.Euler(_pitch, 0f, 0f));
        }

        /// <summary>
        /// Re-aim at a different control and snap to it — what a SHARED popup needs, where one
        /// panel serves several controls and the anchor is whichever one was just pressed.
        ///
        /// This is still snapping rather than constraining: it writes the transform once, on the
        /// caller's say-so. The distinction survives because the caller is a popup being opened,
        /// not a component holding it in place — nothing here runs again until the next open.
        /// </summary>
        /// <param name="anchor">The control the popup now belongs to.</param>
        /// <param name="lateralOffset">
        /// Metres to slide the BODY along the surface, for a panel too wide to centre on a control
        /// near the edge. The caller works this out because it is the only thing that knows how
        /// wide the popup ended up.
        /// </param>
        public void SnapTo(Transform anchor, float lateralOffset)
        {
            _anchor = anchor;
            _lateralOffset = lateralOffset;
            SnapToAnchor();
        }

        /// <summary>How far above the anchor the popup sits, in metres.</summary>
        public float Lift
        {
            get => _lift;
            set => _lift = value;
        }

        /// <summary>Whether this anchor has everything it needs to place the popup.</summary>
        public bool CanSnap => Resolve(out _);

        private bool Resolve(out Transform surface)
        {
            surface = _surface != null ? _surface : transform.parent;
            return _anchor != null && surface != null;
        }

        /// <summary>
        /// The surface's facing with its pitch taken out — the frame the popup's own pitch is
        /// then measured in.
        ///
        /// <c>Quaternion.LookRotation(f, up)</c> yields a right axis of <c>up × f</c>, so the
        /// forward that reproduces a known right axis is <c>right × up</c>. Deriving it this way
        /// means the surface may be pitched to any angle, including flat, without the result
        /// changing — which is exactly what a euler read-back cannot promise.
        /// </summary>
        private static Vector3 FlatForward(Vector3 right)
        {
            Vector3 forward = Vector3.Cross(right, Vector3.up);

            // The surface is pitched so far that its right axis has left the horizontal — only
            // reachable if something rolled it. Nothing sensible to recover, so keep the pose.
            return forward.sqrMagnitude < 1e-6f ? Vector3.forward : forward.normalized;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Draws the link this popup is claiming, so hand-placing it is not guesswork: select the
        /// popup and you can see which control it belongs to and whether it still looks attached.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (_anchor == null) return;

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(_anchor.position, transform.position);
            Gizmos.DrawWireSphere(_anchor.position, 0.012f);
        }
#endif
    }
}

using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// Keeps a widget floating in front of the wearer, like a work surface that follows you
    /// around the room. This is what makes a dock reachable from anywhere in a scene while the
    /// furniture around it stays nailed to its spot on the wall.
    ///
    /// POSITION IS LAZY, FACING IS CONTINUOUS — and the split is the whole comfort argument.
    /// A surface that tracks the head one-to-one is genuinely unpleasant: it never settles,
    /// you cannot look away from it, and you cannot lean in to inspect it because it retreats
    /// as you move. So the dock stays exactly where it was parked until you have turned far
    /// enough (<see cref="_yawDeadzone"/>) or walked far enough (<see cref="_distanceDeadzone"/>)
    /// that it would otherwise be behind you — then it eases to a new resting place and stops
    /// again. Rotation is not deadzoned, because a parked surface that is square-on to you
    /// costs nothing to maintain and a surface you can read from an angle is worth having.
    ///
    /// The chase is HYSTERETIC on purpose. It engages at <see cref="_yawDeadzone"/> and does
    /// not disengage until it is within <see cref="_settleAngle"/> — a single threshold would
    /// leave the dock hovering exactly on it, starting and stopping every frame.
    ///
    /// HEIGHT IS NOT PART OF THE CHASE. By default (<see cref="_lockHeight"/>) the dock holds the
    /// height it was parked at and only ever moves horizontally, so recentring brings it back in
    /// front of you at exactly the height you left it. A dock that is body-locked in all three
    /// axes bobs with every step and, worse, cannot be authored: the height in the scene view and
    /// the offset in this component are two numbers that must agree, and they will not stay
    /// agreed. Locking makes the scene the single source of truth for how high the dock stands.
    ///
    /// ON THE PROJECT'S "NO Update()" RULE: a body-locked follower is the one thing in this
    /// menu that genuinely cannot be event-driven — there is no "head moved" callback to
    /// subscribe to. It is one transform read, one compare and (usually) an early-out; when
    /// the dock is parked, which is nearly always, no transform is written at all.
    /// <see cref="LateUpdate"/> rather than Update so the head pose for this frame is final.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("VR Knee Surgery / UI / Spatial Dock Follower")]
    public class SpatialDockFollower : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("The head to follow. Left empty, Camera.main is used — the HMD centre eye is " +
                 "tagged MainCamera on this project's rig.")]
        [SerializeField] private Camera _camera;

        [Header("Placement")]
        [Tooltip("Metres in front of the wearer. The brief asks for 0.8–1.2 m; 1.0 is the middle " +
                 "of that and sits comfortably inside arm's reach for poke as well as ray.")]
        [SerializeField, Range(0.4f, 2f)] private float _distance = 1.0f;

        [Tooltip("Hold the height the dock was PARKED at, instead of re-deriving it from the " +
                 "wearer's eyes every time it moves. Recentre then changes only which way the " +
                 "dock lies and how far away it is — never how high.\n\n" +
                 "ON BY DEFAULT, and it is the height rule this menu wants. A tabletop is not " +
                 "worn at a fixed distance below the eyes; it stands at a height in the room, and " +
                 "the wearer looks down at it more when they stand and less when they stoop. It " +
                 "also makes the SCENE VIEW authoritative — the height you drag the rig to is the " +
                 "height Play produces — which removes a whole class of bug, because a runtime " +
                 "offset and an editor-parked height are two numbers that must agree and " +
                 "will not stay agreed.\n\n" +
                 "Untick to get the eye-relative behaviour instead, where the dock rides at " +
                 "Height Offset below the wearer's eyes and so scales with their height.")]
        [SerializeField] private bool _lockHeight = true;

        [Tooltip("Metres above the eye, used ONLY when Lock Height is unticked. NEGATIVE puts the " +
                 "dock below eye level, where a work surface belongs. At the default 1 m " +
                 "distance, -0.45 puts the bar about 25 degrees below the horizon: low enough to " +
                 "read as furniture, high enough not to make the wearer crane down. KEEP IN STEP " +
                 "with MainMenuPanelBuilder.DockPreviewDrop, which parks the rig at the matching " +
                 "height in the editor.")]
        [SerializeField, Range(-1.2f, 0.5f)] private float _heightOffset = -0.45f;

        [Tooltip("Degrees the dock leans back from vertical. 0 stands it up like a sign; 90 lays " +
                 "it FLAT, which is what this menu uses — the dock is a horizontal tabletop the " +
                 "wearer looks down onto, and its popups rise out of that plane. Anything " +
                 "in between is a lectern. Popups read this and pitch themselves relative to it, " +
                 "so changing it here re-aims them too rather than leaving the two disagreeing.")]
        [SerializeField, Range(0f, 90f)] private float _tilt = 90f;

        [Header("Lazy follow")]
        [Tooltip("Whether the dock follows at all. Unticked it is PINNED: it holds its world pose " +
                 "and does not even turn to face you, because a surface you deliberately parked " +
                 "somewhere should stay exactly as you left it. Recentre still works and is the " +
                 "way to move a pinned dock — park it, then pin it.\n\n" +
                 "OFF BY DEFAULT. A dock is placed once and then worked with, and a surface that " +
                 "keeps repositioning itself is the thing people notice first and like least — " +
                 "it also makes anything anchored to the dock impossible to align by hand, " +
                 "because the reference keeps moving. OnEnable still recentres, so it starts in " +
                 "front of the wearer either way; this only decides whether it KEEPS doing that.")]
        [SerializeField] private bool _followEnabled;

        [Tooltip("Degrees of head turn before the dock repositions. Below this it stays put.")]
        [SerializeField, Range(0f, 90f)] private float _yawDeadzone = 35f;

        [Tooltip("Metres the wearer may move before the dock repositions.")]
        [SerializeField, Range(0f, 2f)] private float _distanceDeadzone = 0.30f;

        [Tooltip("The dock stops chasing once it is this close to square-on. MUST be well under " +
                 "the yaw deadzone, or the chase never ends.")]
        [SerializeField, Range(0f, 30f)] private float _settleAngle = 6f;

        [Tooltip("Position easing. Higher catches up faster; too high reintroduces the head-lock " +
                 "this component exists to avoid.")]
        [SerializeField, Range(0.5f, 20f)] private float _moveSpeed = 3.5f;

        [Tooltip("Facing easing. Runs continuously, so it is kept gentle.")]
        [SerializeField, Range(0.5f, 20f)] private float _turnSpeed = 6f;

        private Transform _head;
        private bool _chasing;

        private float _lockedHeight;
        private bool _heightCaptured;

        /// <summary>Whether the dock is currently easing toward a new resting place.</summary>
        public bool IsRepositioning => _chasing;

        /// <summary>Whether the dock is following the wearer, as opposed to pinned in place.</summary>
        public bool FollowEnabled => _followEnabled;

        /// <summary>
        /// Degrees the dock's surface is pitched back from vertical — 90 for a flat tabletop.
        ///
        /// Exposed for anything that has to sit at a DIFFERENT pitch to the surface it grows out
        /// of and can only express that as a difference. Note that
        /// <see cref="SpatialPopupAnchor"/> does NOT read this: it recovers the frame from the
        /// surface's right axis instead, which survives the surface being pitched past vertical
        /// where an angle read back from eulers would wrap and flip.
        /// </summary>
        public float Tilt => _tilt;

        /// <summary>
        /// Pin the dock or release it.
        ///
        /// Re-enabling deliberately does NOT snap: the normal deadzone logic engages on the next
        /// frame and eases the dock back, so it reads as the dock coming to find you rather than
        /// teleporting. Nothing special is needed for that — a dock left behind is by definition
        /// outside the deadzone.
        /// </summary>
        public void SetFollowEnabled(bool enabled)
        {
            if (_followEnabled == enabled) return;
            _followEnabled = enabled;

            // Drop any chase in progress so pinning takes effect on the frame it is asked for,
            // rather than letting the dock coast to the target it was already heading for.
            if (!enabled) _chasing = false;
        }

        private void OnEnable()
        {
            // Start where it belongs — even when pinned. A dock that is pinned before it has ever
            // been positioned would otherwise hold whatever pose the builder left in the scene,
            // which is a spot in the world, not a spot relative to the wearer.
            Recentre();
        }

        /// <summary>
        /// Snap to the ideal pose immediately. Called on enable, and offered to the user as a
        /// SETTINGS action — a dock that has been left behind by a tracking glitch or a seated
        /// recentre is otherwise unreachable, which is a genuine way to get stuck in VR.
        /// </summary>
        public void Recentre()
        {
            if (!ResolveHead()) return;

            EnsureHeightCaptured();
            transform.SetPositionAndRotation(DesiredPosition(), DesiredRotation());
            _chasing = false;
        }

        private void LateUpdate()
        {
            if (!_followEnabled) return;
            if (!ResolveHead()) return;

            EnsureHeightCaptured();

            // Facing first, and unconditionally: cheap, and it is what "always faces the user"
            // means. Slerp with an exponential factor so the rate is frame-rate independent.
            transform.rotation = Quaternion.Slerp(
                transform.rotation, DesiredRotation(), Damp(_turnSpeed));

            Vector3 target = DesiredPosition();

            if (!_chasing)
            {
                if (!ShouldEngage(target)) return;   // the common case — parked, nothing written
                _chasing = true;
            }

            transform.position = Vector3.Lerp(transform.position, target, Damp(_moveSpeed));

            // Disengage on ANGLE, not on distance: the dock eases asymptotically, so a pure
            // distance test would keep it nominally chasing long after it had visually arrived.
            if (Vector3.Angle(Flat(transform.position - _head.position), FlatForward()) <= _settleAngle)
                _chasing = false;
        }

        /// <summary>Whether the dock has drifted far enough out of place to be worth moving.</summary>
        private bool ShouldEngage(Vector3 target)
        {
            Vector3 toDock = Flat(transform.position - _head.position);

            // Degenerate case: the wearer has walked onto the dock. Nothing sensible to measure,
            // so reposition rather than divide by a near-zero vector.
            if (toDock.sqrMagnitude < 1e-4f) return true;

            if (Vector3.Angle(toDock, FlatForward()) > _yawDeadzone) return true;

            return Vector3.Distance(transform.position, target) > _distanceDeadzone;
        }

        /// <summary>
        /// Remember the height the dock was parked at — ONCE, and lazily, the first time a pose
        /// is asked for.
        ///
        /// Lazy rather than in Awake or OnEnable because that is the only timing that reads the
        /// AUTHORED pose under every entry path: Awake does not run while the rig starts
        /// deactivated, and re-capturing on each enable would bake in whatever the last frame
        /// happened to leave behind. Captured even when <see cref="_lockHeight"/> is off, so
        /// ticking it at runtime locks the height the dock is at rather than one it never had.
        /// </summary>
        private void EnsureHeightCaptured()
        {
            if (_heightCaptured) return;

            _lockedHeight = transform.position.y;
            _heightCaptured = true;
        }

        /// <summary>
        /// In front of the wearer, at <see cref="_distance"/> metres — and at the locked height
        /// unless the dock has been told to ride the wearer's eyes instead.
        ///
        /// Height is resolved LAST and absolutely, not accumulated as an offset, which is what
        /// makes recentring leave it alone: the horizontal placement is recomputed from the head
        /// every time, the vertical one is not derived from the head at all.
        /// </summary>
        private Vector3 DesiredPosition()
        {
            Vector3 desired = _head.position + FlatForward() * _distance;

            desired.y = _lockHeight ? _lockedHeight : _head.position.y + _heightOffset;

            return desired;
        }

        /// <summary>
        /// Square-on to the wearer, upright, leaning back by <see cref="_tilt"/> — which at this
        /// menu's 90° means lying flat, face up, like a tabletop turned to follow you.
        ///
        /// Yaw-only, deliberately. A full look-at would pitch the dock as the wearer glances up
        /// and down, and a work surface that rolls with your head is disorienting — the tilt is
        /// a fixed property of the furniture, not a response to where you happen to be looking.
        /// At 90° that matters more, not less: a flat surface has no readable "up" of its own, so
        /// its yaw is the only thing telling the wearer which edge is the near one.
        /// </summary>
        private Quaternion DesiredRotation()
        {
            Vector3 toHead = Flat(_head.position - transform.position);

            // Before the first Recentre the dock can be exactly under the head; fall back to the
            // head's own facing rather than feeding a zero vector to LookRotation.
            if (toHead.sqrMagnitude < 1e-6f) toHead = -FlatForward();

            // The canvas's readable side faces its local -Z toward the viewer, which is what
            // LookRotation(awayFromViewer) gives — so aim the dock's forward AWAY from the head.
            return Quaternion.LookRotation(-toHead.normalized, Vector3.up) *
                   Quaternion.Euler(_tilt, 0f, 0f);
        }

        private Vector3 FlatForward()
        {
            Vector3 forward = Flat(_head.forward);

            // Looking straight up or down flattens to nothing. Reuse the dock's current bearing
            // rather than snapping it to an arbitrary axis.
            if (forward.sqrMagnitude < 1e-6f) forward = Flat(transform.position - _head.position);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;

            return forward.normalized;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        /// <summary>Frame-rate independent easing factor — the standard exponential form.</summary>
        private static float Damp(float speed) => 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);

        private bool ResolveHead()
        {
            if (_head != null) return true;

            if (_camera != null) { _head = _camera.transform; return true; }

            Camera main = Camera.main;
            if (main == null) return false;

            _camera = main;
            _head = main.transform;
            return true;
        }
    }
}

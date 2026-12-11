using System.Collections;
using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// A panel that rises into place and grows to size as it fades in, and reverses exactly to
    /// dismiss. The module's standard reveal.
    ///
    /// THE SPLIT BETWEEN THIS TRANSFORM AND ITS BODY IS THE WHOLE DESIGN
    /// ---------------------------------------------------------------------------------
    /// This component's own GameObject is the popup's PLACE: where it sits in the room and which
    /// way it faces. Nothing here ever writes to it, which is what makes a popup something you can
    /// select in the scene view and drag with the move tool until it looks right, without an
    /// animation quietly reclaiming the pose the next time it opens.
    ///
    /// The <see cref="_body"/> child is the popup's APPEARANCE: it carries the canvas, the group
    /// that fades, and everything visible. That is what animates, always relative to a rest pose
    /// captured once, so however many times the popup opens it comes back to exactly where the
    /// author left it. Put the canvas on the body, not here — a canvas on this transform would
    /// have to be scaled to canvas units and the pose you drag would stop reading in metres.
    ///
    /// WHY THE BODY IS DEACTIVATED RATHER THAN JUST FADED
    /// ---------------------------------------------------------------------------------
    /// A <see cref="CanvasGroup"/> at alpha 0 hides a panel from the eye and from Unity's
    /// <c>GraphicRaycaster</c>. It does NOT stop an interaction toolkit that resolves against
    /// colliders — Meta's Interaction SDK is the case this was written for, and it consults
    /// neither the group nor the raycaster. An invisible popup would keep live hit targets and a
    /// mis-aimed ray would press a button through a closed panel. So the body is switched off once
    /// it has finished fading out and switched back on before it starts fading in.
    /// <c>SetActive</c> is neither an instantiate nor a destroy, so state inside survives untouched
    /// across as many open/close cycles as you like.
    ///
    /// This component must therefore stay on an object that is NEVER deactivated — it owns the
    /// coroutine that has to switch the body back on.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Spatial UI / Spatial Popup")]
    public class SpatialPopup : MonoBehaviour, ISpatialSurface
    {
        [Header("Parts")]
        [Tooltip("What actually moves, scales and fades. Left empty, the first child is used. " +
                 "Keep this SEPARATE from the transform this component sits on: that one is the " +
                 "popup's hand-placeable pose and is never written to.")]
        [SerializeField] private Transform _body;

        [Tooltip("Faded alongside the motion. Left empty, one is found on (or added to) the body.")]
        [SerializeField] private CanvasGroup _group;

        [Header("Motion")]
        [Tooltip("Metres the popup climbs on its way in, along WORLD UP. It is spent BELOW the " +
                 "rest pose, so the popup always arrives exactly where it was placed. Keep it " +
                 "subtle — this is a panel lifting into view, not a launch.")]
        [SerializeField] private float _riseDistance = 0.045f;

        [Tooltip("Scale the popup grows from. Near 1: the point is to read as unfolding into " +
                 "place, not as zooming in from nowhere.")]
        [SerializeField, Range(0.1f, 1f)] private float _fromScale = 0.92f;

        [Tooltip("Seconds for the whole reveal. The motion, the growth and the fade share it, so " +
                 "they cannot finish at different times.")]
        [SerializeField] private float _duration = 0.25f;

        [Tooltip("Whether the popup starts shown. Hidden is the usual answer.")]
        [SerializeField] private bool _startShown;

        /// <inheritdoc/>
        public bool IsShown { get; private set; }

        private Vector3 _restPosition;
        private Vector3 _restScale;
        private Coroutine _running;
        private bool _ready;
        private bool _posed;

        private void Awake() => Prepare();

        private void OnEnable()
        {
            Prepare();

            // Snap rather than animate on the first frame: a reveal nobody asked for reads as the
            // interface twitching as it appears.
            SetShown(_startShown, instant: true);
        }

        /// <summary>
        /// Resolves the parts and records the REST pose. Called from both Awake and OnEnable
        /// because either can come first depending on how the popup was assembled, and the rest
        /// pose has to be captured before anything moves the body.
        /// </summary>
        private void Prepare()
        {
            if (_ready) return;

            if (_body == null && transform.childCount > 0) _body = transform.GetChild(0);

            if (_body == null)
            {
                Debug.LogWarning($"[SpatialPopup:{name}] No body transform — nothing to reveal. " +
                                 "Give this component a child to animate.", this);
                return;
            }

            // The rise is a distance in METRES, converted into this transform's frame and then
            // written as the body's LOCAL position. Those are only the same space while the body
            // is a direct child of an unscaled parent — put a scaled object in between (a canvas
            // at 0.0015, say) and a 4 cm rise silently becomes 60 microns. It looks like the
            // animation simply is not running, which is a poor thing to have to debug.
            if (_body.parent != transform)
                Debug.LogWarning($"[SpatialPopup:{name}] The body should be a DIRECT child of " +
                                 "this transform, which should be left at scale 1. Anything in " +
                                 "between rescales the rise distance without warning.", this);

            if (_group == null) _group = _body.GetComponent<CanvasGroup>();
            if (_group == null) _group = _body.gameObject.AddComponent<CanvasGroup>();

            // Whatever the author left IS the rest pose. Captured once, so repeated toggling can
            // never drift the popup away from where it was placed.
            _restPosition = _body.localPosition;
            _restScale = _body.localScale;
            _ready = true;
        }

        /// <summary>Flip the popup.</summary>
        public void Toggle() => SetShown(!IsShown);

        /// <inheritdoc/>
        public void SetShown(bool shown, bool instant = false)
        {
            Prepare();
            if (!_ready) return;

            // Guard on the visible state too: a "show" arriving while already shown at rest is
            // genuinely nothing to do, but one arriving mid-dismiss must be honoured.
            //
            // _posed is what makes the FIRST call always land. IsShown starts false, so an opening
            // "hide everything" call matches this guard exactly and would return without ever
            // writing the pose — leaving a popup that was authored open sitting open, opaque and
            // with live hit targets until something toggled it twice.
            if (_posed && IsShown == shown && _running == null && isActiveAndEnabled) return;

            _posed = true;
            IsShown = shown;

            if (_running != null)
            {
                StopCoroutine(_running);
                _running = null;
            }

            // Opening: the body has to be live before it can be seen moving.
            if (shown) SetBodyActive(true);

            if (instant || !isActiveAndEnabled || _duration <= 0f)
            {
                ApplyProgress(shown ? 1f : 0f);
                if (!shown) SetBodyActive(false);
                return;
            }

            _running = StartCoroutine(Animate(shown));
        }

        private IEnumerator Animate(bool shown)
        {
            float from = shown ? 0f : 1f;
            float to = shown ? 1f : 0f;

            yield return SpatialTween.Drive(_duration,
                t => ApplyProgress(Mathf.LerpUnclamped(from, to, t)));

            // Closing: drop the hit targets only once the popup is genuinely invisible.
            if (!shown) SetBodyActive(false);
            _running = null;
        }

        /// <summary>
        /// 0 = low, small and transparent; 1 = at rest, full size and opaque. The single place the
        /// pose is written, so the three strands of the reveal can never disagree.
        ///
        /// The rise is expressed in WORLD up and converted into this transform's space, so a popup
        /// pitched back at an angle still climbs vertically rather than sliding along its own face.
        /// That conversion is free of scale by definition, and it is what lets the same numbers
        /// work on a popup standing off a horizontal surface and one standing off a wall.
        /// </summary>
        private void ApplyProgress(float t)
        {
            if (_body != null)
            {
                Vector3 rise = transform.InverseTransformDirection(Vector3.up) * _riseDistance;

                _body.localPosition = _restPosition - rise * (1f - t);
                _body.localScale = _restScale * Mathf.LerpUnclamped(_fromScale, 1f, t);
            }

            if (_group == null) return;

            _group.alpha = t;

            // Belt and braces for any pointer path that DOES respect the group.
            bool live = t > 0.999f;
            _group.interactable = live;
            _group.blocksRaycasts = live;
        }

        private void SetBodyActive(bool active)
        {
            if (_body != null && _body.gameObject.activeSelf != active)
                _body.gameObject.SetActive(active);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace SpatialUI
{
    /// <summary>
    /// Keeps floating world-space panels from covering one another: every visible member is
    /// judged from the eye each frame, and a panel that would overlap one already placed RISES,
    /// eased, until it keeps a clear gap. It settles back down when the way is clear again.
    ///
    /// <b>Order is priority, and a fixed member is an obstacle.</b> Members are placed highest
    /// priority first; each one clears everything placed before it, so a lower-priority panel
    /// always yields. A member marked not movable (a card that latches its own spot) is never
    /// moved — it only takes up room.
    ///
    /// <b>Only ever up</b> (see <see cref="PanelSpacingSolver"/>): out of whatever the panel hangs
    /// over, and away from the site being worked on.
    ///
    /// ⚠ RUNS AT ORDER 85, AFTER THE PANELS ARE PLACED. A movable member's owner is expected to
    /// write its position every frame before then; this adds the lift on top, so the lift never
    /// accumulates. A member nobody re-places is handled too — the lift written last frame is
    /// recognised and taken off before the next one is added.
    ///
    /// ⚠ A panel with something HANGING UNDER IT (a button dock that follows it) declares that
    /// piece with <see cref="Attach"/>: the pair then clears others as one, and the dock — which
    /// follows at a later order — moves with its panel instead of being left behind.
    /// </summary>
    [DefaultExecutionOrder(85)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Spatial UI / World Panel Spacing")]
    public class WorldPanelSpacing : MonoBehaviour
    {
        [Tooltip("Placed highest first; a lower-priority panel always yields to a higher one.")]
        [SerializeField] private int _priority;

        [Tooltip("Off = never moved, only avoided (a card that latches its own spot).")]
        [SerializeField] private bool _movable = true;

        [Tooltip("The panel's rectangle. Empty = the first Canvas at or under this object.")]
        [SerializeField] private RectTransform _panel;

        [Tooltip("Clear angular gap kept to every other member, in degrees.")]
        [SerializeField, Range(0f, 10f)] private float _gapDeg = 1.2f;

        [Tooltip("Highest this panel may rise above where its owner put it, in metres.")]
        [SerializeField, Range(0f, 0.6f)] private float _maxLift = 0.25f;

        [Tooltip("Search resolution, in metres.")]
        [SerializeField, Range(0.002f, 0.05f)] private float _liftStep = 0.01f;

        [Tooltip("How quickly the panel eases to a new height (1/s). 0 = snap.")]
        [SerializeField, Range(0f, 30f)] private float _ease = 10f;

        private static readonly List<WorldPanelSpacing> Members = new List<WorldPanelSpacing>();
        private static int _solvedFrame = -1;

        private readonly List<RectTransform> _attached = new List<RectTransform>();
        private readonly List<CanvasGroup> _groups = new List<CanvasGroup>();
        private Canvas _canvas;
        private float _appliedLift;
        private Vector3 _lastWritten;
        private bool _wrote;
        private bool _warned;

        /// <summary>False for a fixed member — one that is only avoided, never moved.</summary>
        public bool Movable => _movable;

        /// <summary>
        /// How far <paramref name="piece"/> must DROP (metres, eased by the caller) to keep
        /// <paramref name="gapDeg"/> clear of every visible member as they stand NOW.
        ///
        /// For something placed AFTER the spacing pass that hangs under a panel — a button dock:
        /// climbing would take it back up into its own panel, so it drops clear instead. Members
        /// at or above <paramref name="ignoreUnder"/> (the dock's own panel) are skipped.
        /// </summary>
        public static float DropToClear(RectTransform piece, float maxDrop, float step, float gapDeg,
                                        Transform ignoreUnder, out bool clear)
        {
            clear = true;
            Camera cam = Camera.main;
            if (cam == null || piece == null) return 0f;
            Vector3 eye = cam.transform.position;

            piece.GetWorldCorners(Four);
            Corners.Clear();
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < 4; i++) { Corners.Add(Four[i]); centre += Four[i]; }
            Vector3 forward = centre * 0.25f - eye;

            Placed.Clear();
            foreach (var m in Members)
            {
                if (m == null || m._panel == null || !m.IsShowing()) continue;
                if (ignoreUnder != null && m.transform.IsChildOf(ignoreUnder)) continue;
                m._panel.GetWorldCorners(Four);
                Scratch.Clear();
                for (int i = 0; i < 4; i++) Scratch.Add(Four[i]);
                Placed.Add(PanelSpacingSolver.Rect(eye, forward, Scratch));
            }
            return PanelSpacingSolver.Travel(eye, forward, Corners, Placed, gapDeg, step, maxDrop,
                                             Vector3.down, out clear, Scratch);
        }

        /// <summary>Add (or find) the component on <paramref name="root"/>.</summary>
        public static WorldPanelSpacing Ensure(GameObject root, int priority, bool movable)
        {
            if (root == null) return null;
            var s = root.GetComponent<WorldPanelSpacing>();
            if (s == null) s = root.AddComponent<WorldPanelSpacing>();
            s._priority = priority;
            s._movable = movable;
            return s;
        }

        /// <summary>
        /// Declare <paramref name="piece"/> as hanging under the panel on <paramref name="panelRoot"/>
        /// (adding a movable member there if it has none): the two clear others as one.
        /// </summary>
        public static void Attach(GameObject panelRoot, RectTransform piece)
        {
            if (panelRoot == null || piece == null) return;
            var s = panelRoot.GetComponent<WorldPanelSpacing>();
            if (s == null) s = panelRoot.AddComponent<WorldPanelSpacing>();
            if (!s._attached.Contains(piece)) s._attached.Add(piece);
        }

        private void Awake()
        {
            if (_panel == null)
            {
                _canvas = GetComponentInChildren<Canvas>(true);
                if (_canvas != null) _panel = (RectTransform)_canvas.transform;
            }
            else _canvas = _panel.GetComponentInParent<Canvas>(true);

            if (_panel == null)
                Debug.LogError($"[WorldPanelSpacing] '{name}' has no Canvas at or under it and no " +
                               "Panel assigned — it cannot be kept clear of anything.", this);
            GetComponentsInParent(true, _groups);
            if (_panel != null)
                foreach (var g in _panel.GetComponentsInChildren<CanvasGroup>(true))
                    if (!_groups.Contains(g)) _groups.Add(g);
        }

        private void OnEnable() { if (!Members.Contains(this)) Members.Add(this); }

        private void OnDisable()
        {
            Members.Remove(this);
            RestoreBase();
        }

        private void LateUpdate()
        {
            if (_solvedFrame == Time.frameCount) return;
            _solvedFrame = Time.frameCount;
            SolveAll();
        }

        // ── The pass ────────────────────────────────────────────────────────────

        private static readonly List<WorldPanelSpacing> Order = new List<WorldPanelSpacing>();
        private static readonly List<PanelSpacingSolver.ViewRect> Placed = new List<PanelSpacingSolver.ViewRect>();
        private static readonly List<Vector3> Corners = new List<Vector3>();
        private static readonly List<Vector3> Scratch = new List<Vector3>();
        private static readonly Vector3[] Four = new Vector3[4];

        private static void SolveAll()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;

            Order.Clear();
            foreach (var m in Members) if (m != null && m._panel != null) Order.Add(m);
            // Stable by priority: equal priorities keep registration order, so nothing swaps
            // places from one frame to the next.
            for (int i = 1; i < Order.Count; i++)
            {
                var m = Order[i]; int j = i - 1;
                while (j >= 0 && Order[j]._priority < m._priority) { Order[j + 1] = Order[j]; j--; }
                Order[j + 1] = m;
            }

            Placed.Clear();
            float dt = Time.deltaTime;
            foreach (var m in Order) m.Place(eye, dt);
        }

        private void Place(Vector3 eye, float dt)
        {
            Vector3 basePos = BasePosition();

            if (!IsShowing())
            {
                // Hidden: go home, so the next showing starts where its owner puts it.
                _appliedLift = 0f;
                Write(basePos);
                return;
            }

            float lift = 0f;
            CollectCorners(basePos);
            Vector3 centre = Vector3.zero;
            foreach (var c in Corners) centre += c;
            centre /= Mathf.Max(1, Corners.Count);
            Vector3 forward = centre - eye;

            if (_movable)
            {
                lift = PanelSpacingSolver.Lift(eye, forward, Corners, Placed, _gapDeg, _liftStep,
                                               _maxLift, out bool clear, Scratch);
                if (!clear && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning($"[WorldPanelSpacing] '{name}' could not clear the panels above " +
                                     $"it within {_maxLift:0.00} m — it will overlap until they move.", this);
                }
                _appliedLift = _ease > 0f
                    ? Mathf.Lerp(_appliedLift, lift, 1f - Mathf.Exp(-_ease * dt))
                    : lift;
                Write(basePos + Vector3.up * _appliedLift);
            }

            // Others clear the TARGET, not the eased position, so the layout converges in one
            // pass instead of chasing a panel that is still on its way.
            Scratch.Clear();
            foreach (var c in Corners) Scratch.Add(c + Vector3.up * lift);
            Placed.Add(PanelSpacingSolver.Rect(eye, forward, Scratch));
        }

        /// <summary>Where the owner put the panel this frame, with last frame's lift taken off.</summary>
        private Vector3 BasePosition()
        {
            Vector3 pos = transform.position;
            bool untouched = _wrote && (pos - _lastWritten).sqrMagnitude < 1e-12f;
            return untouched ? pos - Vector3.up * _appliedLift : pos;
        }

        private void Write(Vector3 position)
        {
            if (!_movable) return;
            transform.position = position;
            _lastWritten = position;
            _wrote = true;
        }

        private void RestoreBase()
        {
            if (!_wrote) return;
            if ((transform.position - _lastWritten).sqrMagnitude < 1e-12f)
                transform.position = _lastWritten - Vector3.up * _appliedLift;
            _appliedLift = 0f;
            _wrote = false;
        }

        /// <summary>The panel's corners (plus any attached piece's) as they stand at <paramref name="basePos"/>.</summary>
        private void CollectCorners(Vector3 basePos)
        {
            Corners.Clear();
            Vector3 shift = basePos - transform.position;   // the lift being taken off, if any
            _panel.GetWorldCorners(Four);
            for (int i = 0; i < 4; i++) Corners.Add(Four[i] + shift);

            // Attached pieces follow at a LATER order, so they stand where last frame's lift put
            // them: take that lift off as well.
            for (int a = 0; a < _attached.Count; a++)
            {
                RectTransform piece = _attached[a];
                if (piece == null || !piece.gameObject.activeInHierarchy) continue;
                piece.GetWorldCorners(Four);
                for (int i = 0; i < 4; i++) Corners.Add(Four[i] - Vector3.up * _appliedLift);
            }
        }

        private bool IsShowing()
        {
            if (!isActiveAndEnabled || _panel == null || !_panel.gameObject.activeInHierarchy) return false;
            if (_canvas != null && !_canvas.enabled) return false;
            float a = 1f;
            foreach (var g in _groups) if (g != null && g.isActiveAndEnabled) a *= g.alpha;
            return a > 0.01f;
        }
    }
}

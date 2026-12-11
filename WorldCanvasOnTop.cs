using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace SpatialUI
{
    /// <summary>
    /// Draws a world-space canvas OVER the scene: nothing in the world — a limb, a drape, a tool
    /// passing between the eye and the panel — can cut into it or hide it.
    ///
    /// WHY A MATERIAL MODIFIER AND NOT A SHADER
    /// -------------------------------------------------------------------------------
    /// Both UI/Default and TextMesh Pro's SDF shaders read their depth test from the material
    /// property <c>unity_GUIZTestMode</c>; a screen-space-overlay canvas is simply one that has it
    /// set to Always. So "on top" is one property on a copy of each graphic's material, applied
    /// through <see cref="IMaterialModifier"/> — the same hook a <c>Mask</c> uses for its stencil,
    /// which means it runs AFTER the mask on the same object and a masked graphic stays masked.
    /// No custom shader, and nothing to keep in step when a graphic's own material changes.
    ///
    /// ⚠ ON TOP OF THE WORLD IS NOT ON TOP OF OTHER CANVASES. Two world canvases are still
    /// ordered by <c>sortingOrder</c> alone — never by distance — so a panel that must read over
    /// another panel needs a higher order too. <see cref="_sortingOrder"/> sets it; leave it
    /// negative to keep the authored one.
    ///
    /// Drop-on: put it on a canvas root (or call <see cref="Ensure"/> from code). Graphics under
    /// it are found once at wake, inactive ones included.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Spatial UI / World Canvas On Top")]
    public class WorldCanvasOnTop : MonoBehaviour
    {
        [Tooltip("Sorting order forced on this object's Canvas at wake. Negative keeps the " +
                 "authored order.")]
        [SerializeField] private int _sortingOrder = -1;

        private readonly List<DepthAlways> _added = new List<DepthAlways>();

        /// <summary>Add (or find) the component on <paramref name="root"/> and apply it now.</summary>
        public static WorldCanvasOnTop Ensure(GameObject root, int sortingOrder = -1)
        {
            if (root == null) return null;
            var c = root.GetComponent<WorldCanvasOnTop>();
            if (c == null) c = root.AddComponent<WorldCanvasOnTop>();   // Awake applies
            if (sortingOrder >= 0) c.SetSortingOrder(sortingOrder);
            return c;
        }

        private void Awake()
        {
            SetSortingOrder(_sortingOrder);
            foreach (var g in GetComponentsInChildren<Graphic>(true))
            {
                var m = g.GetComponent<DepthAlways>();
                if (m == null) { m = g.gameObject.AddComponent<DepthAlways>(); _added.Add(m); }
                g.SetMaterialDirty();
            }
        }

        private void OnDestroy()
        {
            foreach (var m in _added) if (m != null) Destroy(m);
            _added.Clear();
        }

        private void SetSortingOrder(int order)
        {
            if (order < 0) return;
            _sortingOrder = order;
            var canvas = GetComponentInChildren<Canvas>(true);
            if (canvas == null) return;
            if (!canvas.isRootCanvas) canvas.overrideSorting = true;
            canvas.sortingOrder = order;
        }

        /// <summary>
        /// The per-graphic modifier: returns a cached copy of whatever material it is handed,
        /// with the UI depth test set to Always. One copy per source material, destroyed with it.
        /// </summary>
        [DisallowMultipleComponent]
        [AddComponentMenu("")]
        private sealed class DepthAlways : MonoBehaviour, IMaterialModifier
        {
            private static readonly int ZTestId = Shader.PropertyToID("unity_GUIZTestMode");
            private readonly Dictionary<Material, Material> _copies = new Dictionary<Material, Material>();

            public Material GetModifiedMaterial(Material baseMaterial)
            {
                if (baseMaterial == null || !baseMaterial.HasProperty(ZTestId)) return baseMaterial;
                if (!_copies.TryGetValue(baseMaterial, out Material copy) || copy == null)
                {
                    copy = new Material(baseMaterial)
                    {
                        name = baseMaterial.name + " (On Top)",
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    copy.SetInt(ZTestId, (int)CompareFunction.Always);
                    _copies[baseMaterial] = copy;
                }
                return copy;
            }

            private void OnDestroy()
            {
                foreach (var c in _copies.Values) if (c != null) Destroy(c);
                _copies.Clear();
            }
        }
    }
}

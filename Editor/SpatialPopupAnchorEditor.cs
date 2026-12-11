using UnityEditor;
using UnityEngine;

namespace SpatialUI.EditorTools
{
    /// <summary>
    /// Adds the one button that makes hand-placement practical: <b>Snap To Anchor</b>.
    ///
    /// <see cref="SpatialPopupAnchor"/> deliberately never moves a popup on its own, so without a
    /// way to ask it to, the placement fields would be documentation rather than a tool. With it,
    /// the loop is: snap to get the authored placement, drag to taste, and snap again if you want
    /// to start over. Nothing is lost either way.
    ///
    /// The move is recorded with <see cref="Undo"/> so it is a single Ctrl+Z — which matters more
    /// than usual in a project with no version-control safety net behind it.
    /// </summary>
    [CustomEditor(typeof(SpatialPopupAnchor))]
    [CanEditMultipleObjects]
    public class SpatialPopupAnchorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();

            bool anySnappable = false;
            foreach (Object target in targets)
                if (target is SpatialPopupAnchor anchor && anchor.CanSnap) { anySnappable = true; break; }

            using (new EditorGUI.DisabledScope(!anySnappable))
            {
                if (GUILayout.Button("Snap To Anchor", GUILayout.Height(24f)))
                    SnapAll();
            }

            if (!anySnappable)
                EditorGUILayout.HelpBox(
                    "Assign an Anchor (and a Surface, or leave it empty to use the parent) before " +
                    "snapping.", MessageType.Info);
            else
                EditorGUILayout.HelpBox(
                    "This popup keeps whatever pose it has in the scene — drag it wherever it " +
                    "reads best. Snap only when you want the authored placement back.",
                    MessageType.None);
        }

        private void SnapAll()
        {
            foreach (Object target in targets)
            {
                if (target is not SpatialPopupAnchor anchor || !anchor.CanSnap) continue;

                Undo.RecordObject(anchor.transform, "Snap Popup To Anchor");
                anchor.SnapToAnchor();
                EditorUtility.SetDirty(anchor.transform);
            }
        }
    }
}

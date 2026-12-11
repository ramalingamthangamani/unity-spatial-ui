using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SpatialUI.EditorTests
{
    /// <summary>
    /// The rule behind <see cref="WorldPanelSpacing"/>: a panel rises the least it must to keep a
    /// clear angular gap, never moves when already clear, and says so when it cannot clear.
    /// </summary>
    public class PanelSpacingSolverTests
    {
        private static readonly Vector3 Eye = new Vector3(0f, 1.6f, -0.7f);

        // A 20 x 6 cm panel, bottom edge at y, centred on x = 0, z = 0, facing the eye.
        private static List<Vector3> Panel(float y) => new List<Vector3>
        {
            new Vector3(-0.10f, y, 0f), new Vector3(0.10f, y, 0f),
            new Vector3(0.10f, y + 0.06f, 0f), new Vector3(-0.10f, y + 0.06f, 0f),
        };

        [Test]
        public void AlreadyClear_DoesNotMove()
        {
            var fwd = Panel(1.10f)[0] - Eye;   // one viewing frame for both panels
            var high = Panel(1.40f);
            var placed = new List<PanelSpacingSolver.ViewRect> { PanelSpacingSolver.Rect(Eye, fwd, high) };
            float lift = PanelSpacingSolver.Lift(Eye, fwd, Panel(1.10f), placed,
                                                 1.2f, 0.01f, 0.25f, out bool clear);
            Assert.IsTrue(clear);
            Assert.AreEqual(0f, lift, 1e-6f);
        }

        [Test]
        public void Overlapping_RisesJustClearWithTheGap()
        {
            var fixedPanel = Panel(1.12f);
            var fwd = fixedPanel[0] - Eye;
            var placed = new List<PanelSpacingSolver.ViewRect> { PanelSpacingSolver.Rect(Eye, fwd, fixedPanel) };

            float lift = PanelSpacingSolver.Lift(Eye, fwd, Panel(1.10f), placed, 1.2f, 0.01f, 0.25f,
                                                 out bool clear);
            Assert.IsTrue(clear);
            Assert.Greater(lift, 0f);

            var risen = Panel(1.10f + lift);
            Assert.IsFalse(PanelSpacingSolver.Rect(Eye, fwd, risen).Overlaps(placed[0], 1.2f));
            var lower = Panel(1.10f + lift - 0.01f);
            Assert.IsTrue(PanelSpacingSolver.Rect(Eye, fwd, lower).Overlaps(placed[0], 1.2f),
                          "one step less must still overlap — the lift is the least that clears");
        }

        [Test]
        public void NoRoom_ReportsNotClear()
        {
            var fixedPanel = Panel(1.10f);
            var fwd = fixedPanel[0] - Eye;
            var placed = new List<PanelSpacingSolver.ViewRect> { PanelSpacingSolver.Rect(Eye, fwd, fixedPanel) };
            PanelSpacingSolver.Lift(Eye, fwd, Panel(1.10f), placed, 1.2f, 0.01f, 0.02f, out bool clear);
            Assert.IsFalse(clear);
        }
    }
}

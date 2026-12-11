namespace SpatialUI
{
    /// <summary>
    /// Something that can be shown or hidden in space, with or without its animation.
    ///
    /// This is the module's entire contract with whatever is driving it. A menu, a tool palette,
    /// an in-world inspector — none of them need to know whether the thing they are opening rises,
    /// slides, unfolds or simply appears, only that asking twice is harmless and that
    /// <paramref name="instant"/> means "be in that state now, do not perform".
    ///
    /// Deliberately NOT an event source. A surface that announces its own state invites two
    /// listeners to disagree about who owns the decision; here the owner is whoever calls
    /// <see cref="SetShown"/>, and <see cref="IsShown"/> is how you ask it what it last did.
    /// </summary>
    public interface ISpatialSurface
    {
        /// <summary>Whether the surface is shown, or on its way to being shown.</summary>
        bool IsShown { get; }

        /// <summary>
        /// Show or hide it. Re-asserting the current state at rest does nothing, so a control
        /// that fires twice cannot restart the animation from halfway.
        /// </summary>
        /// <param name="instant">Skip the animation and land on the end state immediately.</param>
        void SetShown(bool shown, bool instant = false);
    }
}

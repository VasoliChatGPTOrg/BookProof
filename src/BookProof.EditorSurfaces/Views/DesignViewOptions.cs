namespace Vipl.BookProof.EditorSurfaces;

/// <summary>
/// How Design shows a long text: the number of blocks from which it draws only those near the visible part, and how many screens
/// above and below that part it keeps drawn. The host binds it from configuration, so the properties stay settable.
/// </summary>
public sealed class DesignViewOptions
{
    public int VirtualizationThreshold { get; set; } = 200;
    public double OverscanViewports { get; set; } = 1;

    public bool IsValid => VirtualizationThreshold > 0 && double.IsFinite( OverscanViewports ) && OverscanViewports >= 0;
}

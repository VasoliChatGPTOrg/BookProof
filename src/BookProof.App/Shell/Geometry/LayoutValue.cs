namespace Vipl.BookProof.App.Shell.Geometry;

/// <summary>
/// Change detection for sizes, offsets and zoom factors that a control keeps from an earlier layout pass. The kept value is a
/// copy of what that pass received or produced, and layout is deterministic, so an unchanged input reproduces it bit for bit:
/// the comparison is exact by design, and every real change passes, however small, where a tolerance would hide it. Unlike
/// the equality operator it treats NaN as unchanged, so a value that is not a number never makes a pass repeat itself.
/// </summary>
internal static class LayoutValue
{
    internal static bool Unchanged( double kept, double current ) => kept.Equals( current );
}

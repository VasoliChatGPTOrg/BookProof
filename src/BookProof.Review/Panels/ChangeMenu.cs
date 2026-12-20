namespace Vipl.BookProof.Review;

public static class ChangeMenu
{
    /// <summary>
    /// The review decisions offered on a right-clicked difference, in the order of the Review ribbon group. The batch acts
    /// on several differences, so it stands apart from the decisions on one.
    /// </summary>
    public static ( string Id, string Header )?[] Commands( Func<string, string> text ) =>
    [
        ( "accept", text( "RibbonConfirmChange" ) ),
        ( "restore", ReviewText.RestoreOriginal ),
        ( "focus-correction", text( "RibbonEditManually" ) ),
        ( "skip-change", text( "RibbonSkipChange" ) ),
        ( "mark-unresolved", text( "RibbonMarkUnresolved" ) ),
        null,
        ( "batch-selected", text( "RibbonSelectedChanges" ) )
    ];
}

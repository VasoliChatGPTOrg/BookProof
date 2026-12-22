namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private BookLocationNavigator BookLocations => field ??= new( () => _closed ? null : Session,
        RefreshBookOutline, CaptureWorkspaceReading, ActivateBookSource, Linked.SourceLocation, RefreshAfterDraftEditAsync, Positions.Reveal );

    private Task OpenExplorerLocationAsync( object? selected, Func<bool>? mayRestore = null ) => BookLocations.OpenAsync( selected, mayRestore );
}

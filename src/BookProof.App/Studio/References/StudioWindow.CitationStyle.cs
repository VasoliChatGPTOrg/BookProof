namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Chooses the project's citation style and locale with a preview of the book's citations in reading order. The choice changes only
    /// the project setting, as one Undo step; citation text in the book stays as it is until a refresh command applies a style.
    /// Cancelling, previewing and importing a style file change nothing.
    /// </summary>
    private Task ChooseCitationStyleAsync() => _sourceEdits.RunAsync( async work =>
    {
        var settings = new CitationSettingsWorkflow( () => work.IsCurrent && !_closed ? Session : null );
        if ( await settings.ChooseStyleAsync( options => _runtime.ReferenceDialogs.CitationStyleAsync( this, options ), work.Token ) is { } message )
        {
            GlobalStatus.Text = message;
        }
    } );
}

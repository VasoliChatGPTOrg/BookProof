namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string RefreshCitationsCommand = "refresh-citations";

    /// <summary>
    /// Refresh covers the whole editable revision and can update a bibliography without linked citations. The preparation
    /// checks whether there are citations or a generated bibliography, away from the UI thread.
    /// </summary>
    private string? RefreshCitationsUnavailable() => RevisionUnavailable() ??
        ( PdfFocused || ActiveBuffer is { ReadOnly: true } ? ReferenceUiText.RefreshCitationsRevisionOnly : null );

    /// <summary>
    /// Re-renders the book's generated citations and generated bibliography in the project style and reading order (#394). The plan is
    /// prepared off the UI thread and previewed change by change; only Apply commits it, as one Undo step, and a book, library or
    /// draft that changed while the preview was open refuses it. Linked citation text and edited generated citations stay as written.
    /// </summary>
    private Task RefreshCitationsAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( RefreshCitationsCommand ) )
            return;
        var refresh = new CitationRefreshWorkflow( () => Session, RefreshCitationsUnavailable,
            plan => _runtime.ReferenceDialogs.RefreshCitationsAsync( this, plan ) );
        var result = await refresh.RunAsync( work.Token );
        if ( result.Applied )
        {
            await RefreshAfterDraftEditAsync();
            UpdateContentCommands();
        }
        if ( result.Message is { } message )
        {
            GlobalStatus.Text = message;
        }
    } );
}

using Vipl.BookProof.App.Dialogs.References;
using Vipl.BookProof.Core.Localization;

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
        var ( library, revision ) = ( Session.Project.Citations, Session.Project.After! );
        var plan = await Task.Run( () => CitationRefresh.Prepare( library, revision, work.Token ), work.Token );
        if ( !work.IsCurrent )
            return;
        if ( Session.CitationRefreshRefusal( plan ) is { } refusal )
        {
            GlobalStatus.Text = refusal;
            return;
        }
        if ( await new CitationRefreshDialog( plan ).ShowDialog<bool?>( this ) != true )
            return;
        if ( ( work.IsCurrent ? Session.CitationRefreshRefusal( plan ) : ErrorText.CitationRefreshOutOfDate ) is { } stale )
        {
            GlobalStatus.Text = stale;
            return;
        }

        await Session.RefreshCitationsAsync( plan, work.Token );
        await RefreshAfterDraftEditAsync();
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( ReferenceUiText.RefreshCitationsApplied, plan.Changes.Length, plan.Paths.Count() );
    } );
}

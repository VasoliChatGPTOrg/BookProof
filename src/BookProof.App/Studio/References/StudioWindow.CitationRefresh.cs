using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string RefreshCitationsCommand = "refresh-citations";

    /// <summary>
    /// Why Refresh is unavailable: no revision, the read-only Original or PDF in focus, or a book without linked citations. Refresh
    /// covers the whole book, so it does not need a caret.
    /// </summary>
    private string? RefreshCitationsUnavailable()
    {
        if ( Session.Project.After is null )
            return UiText.OpenARevisionEPUBFirst;
        if ( PdfFocused || ActiveBuffer is { ReadOnly: true } )
            return UiText.RefreshCitationsRevisionOnly;
        return Session.Project.Citations.Occurrences.IsEmpty ? UiText.NoLinkedCitations : null;
    }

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
        var plan = await Task.Run( () => CitationRefresh.Prepare( library, revision, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !work.IsCurrent )
            return;
        if ( Session.CitationRefreshRefusal( plan ) is { } refusal )
        {
            GlobalStatus.Text = refusal;
            return;
        }
        if ( await new CitationRefreshDialog( plan ).ShowDialog<bool?>( this ).ConfigureAwait(false) != true )
            return;
        if ( ( work.IsCurrent ? Session.CitationRefreshRefusal( plan ) : Vipl.BookProof.Core.Localization.ErrorText.CitationRefreshOutOfDate ) is { } stale )
        {
            GlobalStatus.Text = stale;
            return;
        }

        await Session.RefreshCitationsAsync( plan, work.Token ).ConfigureAwait(false);
        await RefreshLiveAsync( false ).ConfigureAwait(false);
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.RefreshCitationsApplied, plan.Changes.Length, plan.Paths.Count() );
    } );
}

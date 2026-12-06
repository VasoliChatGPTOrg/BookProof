namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ReferenceUsageCommand = "reference-usage";

    private void RegisterReferenceUsageCommand() => _commandRouter.Register( ReferenceUsageCommand, ShowReferenceUsageAsync, ReferenceUsageUnavailable );

    /// <summary>The usage is of the project's own library; without records there is nothing to show, and nothing is made up.</summary>
    private string? ReferenceUsageUnavailable() => RevisionUnavailable() ?? ( Session.Project.Citations.Items.IsEmpty ? UiText.ImportABibliographicLibraryFirst : null );

    /// <summary>
    /// Shows the library's records with the places of the committed revision that cite them (#467) and opens the chosen
    /// place in Code with the cited text selected. A place is opened only while the book and library it was read from are current.
    /// </summary>
    private async Task ShowReferenceUsageAsync()
    {
        var session = Session;
        var ( book, library ) = ( session.Project.After!, session.Project.Citations );
        var usage = await Task.Run( () => ReferenceUsage.Read( library, book ) ).ConfigureAwait(false);
        if ( _closed || await Dialogs.ReferenceUsageAsync( this, usage ).ConfigureAwait(false) is not { } location || _closed )
            return;
        if ( !location.Found || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) || !ReferenceEquals( library, session.Project.Citations ) )
        {
            GlobalStatus.Text = UiText.ReferenceUsageContextChanged;
            return;
        }

        var anchor = location.Occurrence.Anchor;
        if ( await Task.Run( () => CitationAnchors.SourceRange( book, anchor ) ).ConfigureAwait(false) is { } cited && !_closed && ReferenceEquals( book, session.Project.After ) )
        {
            await RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, cited.Path )
            {
                SourceOffset = cited.Offset
            }, cited.Length ).ConfigureAwait(false);
        }
        else
        {
            await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, anchor.Path, anchor.ElementId ) ).ConfigureAwait(false);
        }

        GlobalStatus.Text = UiText.Format( UiText.ReferenceUsageOpened, anchor.Path );
    }
}

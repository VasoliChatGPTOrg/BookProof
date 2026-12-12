namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string ReferenceUsageCommand = "reference-usage";

    private void RegisterReferenceUsageCommand() => _commandRouter.Register( ReferenceUsageCommand, ShowReferenceUsageAsync, ReferenceUsageUnavailable );

    /// <summary>The usage is of the project's own library; without records there is nothing to show, and nothing is made up.</summary>
    private string? ReferenceUsageUnavailable() => RevisionUnavailable() ?? ( Session.Project.Citations.Items.IsEmpty ? ReferenceUiText.ImportABibliographicLibraryFirst : null );

    /// <summary>
    /// Shows the library's records with the places of the committed revision that cite them (#467) and opens the chosen
    /// place in Code with the cited text selected. A place is opened only while the book and library it was read from are current.
    /// </summary>
    private async Task ShowReferenceUsageAsync()
    {
        var session = Session;
        var version = session.ChangeVersion;
        var ( book, library ) = ( session.Project.After!, session.Project.Citations );
        var usage = await Task.Run( () => ReferenceUsage.Read( library, book ) );
        if ( !Current() || await _runtime.ReferenceDialogs.ReferenceUsageAsync( this, usage ) is not { } location || _closed )
            return;
        if ( !location.Found || !Current() )
        {
            GlobalStatus.Text = ReferenceUiText.ReferenceUsageContextChanged;
            return;
        }

        var anchor = location.Occurrence.Anchor;
        var range = await Task.Run( () => CitationAnchors.SourceRange( book, anchor ) );
        if ( !Current() )
            return;
        if ( range is { } cited )
        {
            if ( !await RevealSourceRangeAsync( new DocumentLocation( BookSide.Revision, cited.Path )
            {
                SourceOffset = cited.Offset
            }, cited.Length, Current ) )
                return;
        }
        else
        {
            await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, anchor.Path, anchor.ElementId ), Current );
        }

        if ( Current() )
        {
            GlobalStatus.Text = UiText.Format( ReferenceUiText.ReferenceUsageOpened, anchor.Path );
        }
        return;

        bool Current() => !_closed && ReferenceEquals( session, Session ) && version == session.ChangeVersion &&
            ReferenceEquals( book, session.Project.After ) && ReferenceEquals( library, session.Project.Citations );
    }
}

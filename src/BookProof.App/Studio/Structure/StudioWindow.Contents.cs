namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterContentsCommands()
    {
        _commandRouter.Register( "toc", () => EditTableOfContentsAsync( null ), ContentsUnavailable );
        _commandRouter.Register( "generate-toc", GenerateTableOfContentsAsync, ContentsUnavailable );
        _commandRouter.Register( "page-list", EditPageListAsync, ContentsUnavailable );
        _commandRouter.Register( StructureOverviewCommand, ShowStructureOverviewAsync, MetadataUnavailable );
    }

    private const string StructureOverviewCommand = "structure-overview";

    /// <summary>
    /// Shows the contents, spine and manifest of the committed revision as linked lists (#463), opened on the active
    /// document, and then opens the chosen node's exact place or runs the existing command that edits a structure.
    /// A node is opened only while the book it was read from is still the revision; drafts stay as they are.
    /// </summary>
    private async Task ShowStructureOverviewAsync()
    {
        var session = Session;
        var book = session.Project.After!;
        var documents = book.Documents.Concat( book.AuxiliaryDocuments ).Select( document => document.Path ).ToHashSet( StringComparer.Ordinal );
        var active = State.ActiveSide == BookSide.Revision ? State.ActivePath : null;
        if ( await Dialogs.StructureOverviewAsync( this, new( BookStructure.Read( book ), documents, active ) ) is not { } choice || _closed )
            return;
        if ( choice.Command is { } command )
        {
            FollowUpCommandTask = RunAfterCurrentCommandAsync( command );
            return;
        }
        if ( choice.Node is not { Path: { } path } node || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) || !documents.Contains( path ) )
        {
            GlobalStatus.Text = UiText.StructureOverviewContextChanged;
            return;
        }

        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, path, node.Problem is null ? node.ElementId : null ) );
        GlobalStatus.Text = UiText.Format( UiText.StructureOverviewOpened, path );
    }

    /// <summary>
    /// Proposes a table of contents from the headings up to a chosen level in spine order and opens it in the table of
    /// contents editor, which shows each entry's problems and writes the navigation only when the user applies it.
    /// </summary>
    private async Task GenerateTableOfContentsAsync()
    {
        if ( ContentsUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        if ( await Dialogs.TocLevelAsync( this ) is not { } level )
            return;
        ImmutableArray<string> skipped = [];
        await EditTableOfContentsAsync( current =>
        {
            var generation = TableOfContents.Generate( Session.Project.After!, current, level );
            skipped = generation.Skipped;
            return current with
            {
                Entries = generation.Entries
            };
        } );
        if ( !skipped.IsEmpty )
        {
            GlobalStatus.Text = UiText.Format( UiText.TocHeadingsSkipped, GlobalStatus.Text, string.Join( "; ", skipped ) );
        }
    }

    /// <summary>
    /// Edits the page list of the revision's navigation document against the book's page markers; the applied list is one undoable
    /// transaction and the table of contents and spine stay as they are.
    /// </summary>
    private async Task EditPageListAsync()
    {
        if ( ContentsUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var revision = session.Project.After!;
        PageListForm current;
        try
        {
            current = PageList.Read( revision );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.RibbonPageList, UiText.PageListCouldNotBeChanged );
            return;
        }

        var request = new PageListDialogRequest( current.Entries, PageList.Markers( revision, current.NavigationPath ),
            entries => PageList.Rows( revision, current.NavigationPath, entries ) );
        if ( await Dialogs.PageListAsync( this, request ) is not { } changed || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.SequenceEqual( current.Entries ) )
        {
            GlobalStatus.Text = UiText.PageListUnchanged;
            return;
        }

        try
        {
            await session.EditPageListAsync( current, changed );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.RibbonPageList, UiText.PageListCouldNotBeChanged );
            return;
        }

        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.PageListChanged, changed.Length );
    }

    // The three navigation commands share one manifest lookup across caret moves.
    // Draft changes do not advance the resource revision, so always check the live buffer.
    private ( Book? Book, long Version, string? Path ) _navigationTarget;

    private string? ContentsUnavailable()
    {
        var revision = Session.Project.After;
        var version = revision?.Resources.Revision ?? 0;
        if ( !ReferenceEquals( _navigationTarget.Book, revision ) || _navigationTarget.Version != version )
        {
            _navigationTarget = ( revision, version, revision is null ? null : TableOfContents.NavigationPath( revision ) );
        }
        if ( _navigationTarget.Path is not { } path )
            return UiText.OpenAnEPUBRevisionWithANavigationDocument;
        return Session.FindBuffer( BookSide.Revision, path ) is { Modified: true } ? UiText.ApplyOrDiscardTheNavigationDraftFirst : null;
    }

    /// <summary>
    /// Edits the table of contents of the revision's navigation document. The dialog describes every entry against
    /// the revision as it changes, and the applied table is one undoable transaction.
    /// </summary>
    private async Task EditTableOfContentsAsync( Func<TocForm, TocForm>? propose )
    {
        if ( ContentsUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var revision = session.Project.After!;
        TocForm current;
        try
        {
            current = TableOfContents.Read( revision );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Contents, UiText.TableOfContentsCouldNotBeChanged );
            return;
        }

        var shown = propose?.Invoke( current ) ?? current;
        var request = new TocDialogRequest( shown, entries => TableOfContents.Rows( revision, current, entries ), TableOfContents.Targets( revision, current.NavigationPath ) );
        var changed = await Dialogs.TableOfContentsAsync( this, request );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.Entries.SequenceEqual( current.Entries ) )
        {
            GlobalStatus.Text = UiText.TableOfContentsUnchanged;
            return;
        }

        try
        {
            await session.EditTableOfContentsAsync( changed );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Contents, UiText.TableOfContentsCouldNotBeChanged );
            return;
        }

        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.TableOfContentsChanged;
    }
}

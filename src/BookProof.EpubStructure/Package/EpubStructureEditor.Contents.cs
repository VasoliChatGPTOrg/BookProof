using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

public sealed partial class EpubStructureEditor<TOwner>
{
    public void RegisterContents<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        ContentsCommands contents = new( ContentsUnavailable, package.Unavailable );
        contents.Register( router, new( () => EditTableOfContentsAsync( null ), GenerateTableOfContentsAsync, EditPageListAsync, ShowStructureOverviewAsync ) );
    }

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
        var active = session.Workspace.ActiveSide == BookSide.Revision ? session.Workspace.ActivePath : null;
        if ( await host.Dialogs.StructureOverviewAsync( host.Owner, new( BookStructure.Read( book ), documents, active ) ) is not { } choice || host.Closed )
            return;
        if ( choice.Command is { } command )
        {
            host.FollowUp( command );
            return;
        }
        if ( choice.Node is not { Path: { } path } node || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, session.Project.After ) || !documents.Contains( path ) )
        {
            host.Status = EpubStructureText.StructureOverviewContextChanged;
            return;
        }

        await host.OpenAsync( new DocumentLocation( BookSide.Revision, path, node.Problem is null ? node.ElementId : null ) );
        host.Status = ControlsText.Format( EpubStructureText.StructureOverviewOpened, path );
    }

    /// <summary>
    /// Proposes a table of contents from the headings up to a chosen level in spine order and opens it in the table of
    /// contents editor, which shows each entry's problems and writes the navigation only when the user applies it.
    /// </summary>
    private async Task GenerateTableOfContentsAsync()
    {
        if ( ContentsUnavailable() is { } reason )
        {
            host.Status = reason;
            return;
        }

        if ( await host.Dialogs.TocLevelAsync( host.Owner ) is not { } level )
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
            host.Status = ControlsText.Format( EpubStructureText.TocHeadingsSkipped, host.Status, string.Join( "; ", skipped ) );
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
            host.Status = reason;
            return;
        }

        var session = Session;
        var revision = session.Project.After!;
        PageListForm current;
        try
        {
            current = PageList.Read( revision );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.RibbonPageList, EpubStructureText.PageListCouldNotBeChanged );
            return;
        }

        var request = new PageListDialogRequest( current.Entries, PageList.Markers( revision, current.NavigationPath ),
            entries => PageList.Rows( revision, current.NavigationPath, entries ) );
        if ( await host.Dialogs.PageListAsync( host.Owner, request ) is not { } changed || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.SequenceEqual( current.Entries ) )
        {
            host.Status = EpubStructureText.PageListUnchanged;
            return;
        }

        try
        {
            await session.EditPageListAsync( current, changed );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.RibbonPageList, EpubStructureText.PageListCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.PageListChanged, changed.Length );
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
            _navigationTarget = ( revision, version, revision is null ? null : EpubNavigationFiles.NavigationPath( revision ) );
        }
        if ( _navigationTarget.Path is not { } path )
            return EpubStructureText.OpenAnEPUBRevisionWithANavigationDocument;
        return Session.FindBuffer( BookSide.Revision, path ) is { Modified: true } ? EpubStructureText.ApplyOrDiscardTheNavigationDraftFirst : null;
    }

    /// <summary>
    /// Edits the table of contents of the revision's navigation document. The dialog describes every entry against
    /// the revision as it changes, and the applied table is one undoable transaction.
    /// </summary>
    private async Task EditTableOfContentsAsync( Func<TocForm, TocForm>? propose )
    {
        if ( ContentsUnavailable() is { } reason )
        {
            host.Status = reason;
            return;
        }

        var session = Session;
        var revision = session.Project.After!;
        TocForm current;
        try
        {
            current = TableOfContents.Read( revision );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, ControlsText.Contents, EpubStructureText.TableOfContentsCouldNotBeChanged );
            return;
        }

        var shown = propose?.Invoke( current ) ?? current;
        var request = new TocDialogRequest( shown, entries => TableOfContents.Rows( revision, current, entries ), TableOfContents.Targets( revision, current.NavigationPath ) );
        var changed = await host.Dialogs.TableOfContentsAsync( host.Owner, request );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.Entries.SequenceEqual( current.Entries ) )
        {
            host.Status = EpubStructureText.TableOfContentsUnchanged;
            return;
        }

        try
        {
            await session.EditTableOfContentsAsync( changed );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, ControlsText.Contents, EpubStructureText.TableOfContentsCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = EpubStructureText.TableOfContentsChanged;
    }
}

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NewDocumentName = "new-document.xhtml";

    private void RegisterFileStructureCommands()
    {
        _commandRouter.Register( "file-add-document", AddRevisionDocumentAsync, () => FileStructureUnavailable( false ) );
        _commandRouter.Register( "file-rename", RenameSelectedFileAsync, () => FileStructureUnavailable( true ) );
        _commandRouter.Register( "file-remove", () => ChangeSelectedFileAsync( ( session, path ) => session.RemoveResourceAsync( path ), UiText.FileRemoved ), () => FileStructureUnavailable( true ) );
        _commandRouter.Register( FileReferencesCommand, FindSelectedFileReferencesAsync, () => FileStructureUnavailable( true ) );
        _commandRouter.Register( "file-move-up", () => ChangeSelectedFileAsync( ( session, path ) => session.MoveInSpineAsync( path, - 1 ), UiText.DocumentMoved ), () => FileStructureUnavailable( true ) );
        _commandRouter.Register( SectionBreakCommand, InsertSectionBreakAsync, () => ContentEditingUnavailable() ?? FileStructureUnavailable( false ) );
        _commandRouter.Register( "file-move-down", () => ChangeSelectedFileAsync( ( session, path ) => session.MoveInSpineAsync( path, 1 ), UiText.DocumentMoved ), () => FileStructureUnavailable( true ) );
    }

    private const string SectionBreakCommand = "insert-section-break", FileReferencesCommand = "file-references";
    private const int MaximumSectionNameNumber = 1000;

    /// <summary>
    /// Splits the active document at the caret into a new spine document after it, named by the user, and opens the new
    /// document. The caret and source are rechecked after the name is chosen; the split and link updates are one Undo step.
    /// </summary>
    private Task InsertSectionBreakAsync() => RunContentDialogAsync( SectionBreakCommand,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var path = input.Source.Buffer.Path;
        var book = Session.Project.After!;
        var extension = Path.GetExtension( path );
        var stem = Path.GetFileNameWithoutExtension( path );
        var suggested = Enumerable.Range( 2, MaximumSectionNameNumber )
            .Select( number => $"{stem}-{number}{extension}" )
            .First( name => !book.Resources.ContainsKey( BookFiles.Folder( path ) + name ) );
        var choice = await Dialogs.FileNameAsync( this, new( UiText.Format( UiText.SectionBreakHeading, path ), suggested ) ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.SectionBreakTargetChanged;
            return;
        }

        var caret = Math.Max( input.Range.Anchor, input.Range.Active );
        if ( await RunFileStructureAsync( session => session.SplitDocumentAsync( path, input.Source.Text, caret, choice.Name, work.Token ) ).ConfigureAwait(false) is not { } created )
            return;
        State.ActiveSide = BookSide.Revision;
        State.ActivePath = created;
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.SectionBreakInserted, path, created );
    } );

    /// <summary>The revision file selected in Book, or the document of a selected heading.</summary>
    private string? SelectedRevisionFile() => ( _navigation.Tree.SelectedItem as TreeViewItem )?.Tag switch
    {
        DocumentLocation { Side: BookSide.Revision } location => location.Path,
        ExplorerResource { Side: BookSide.Revision } resource => resource.Path,
        ExplorerHeading { Location.Side: BookSide.Revision } heading => heading.Location.Path,
        _ => null
    };

    /// <summary>
    /// Lists where the Revision's sources name the selected file: Find searches the raw source of the whole Revision for
    /// the file name, which is how links, images and stylesheets refer to it. Nothing in the book changes.
    /// </summary>
    private async Task FindSelectedFileReferencesAsync()
    {
        if ( Refused( FileStructureUnavailable( true ) ) )
            return;
        var name = Path.GetFileName( SelectedRevisionFile()! );
        await FocusToolAsync( WorkspaceDockingState.FindPane ).ConfigureAwait(false);
        _findPanel.FocusRevisionSource( name );
        QueueFind( true );
        // Changing the panel's scope and query queues searches of its own; the count belongs to the last one.
        Task search;
        do
        {
            search = FindTask;
            await search.ConfigureAwait(false);
        }
        while ( !ReferenceEquals( search, FindTask ) );

        if ( _closed )
            return;
        GlobalStatus.Text = UiText.Format( UiText.FileReferencesListed, name, _findPanel.Results.ItemCount );
    }

    private string? FileStructureUnavailable( bool needsSelection )
    {
        if ( Session.Project.After is not { IsEpub: true } )
            return UiText.OpenAnEPUBRevisionToChangeItsFiles;
        return needsSelection && SelectedRevisionFile() is null ? UiText.SelectARevisionFileInBook : null;
    }

    /// <summary>Adds a document after the selected spine document, or at the end, and opens it.</summary>
    private async Task AddRevisionDocumentAsync()
    {
        if ( FileStructureUnavailable( false ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var revision = Session.Project.After!;
        var after = SelectedRevisionFile() is { } selected && revision.Documents.Any( document => document.Path == selected ) ? selected : revision.Documents is [ .., var last ] ? last.Path : null;
        var choice = await Dialogs.FileNameAsync( this, new( UiText.AddDocument, NewDocumentName, UiText.NewDocumentTitle ) ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( await RunFileStructureAsync( session => session.AddDocumentAsync( choice.Name, choice.DocumentTitle ?? "", after ) ).ConfigureAwait(false) is not { } path )
            return;
        State.ActiveSide = BookSide.Revision;
        State.ActivePath = path;
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.DocumentAdded, path );
    }

    private async Task RenameSelectedFileAsync()
    {
        if ( FileStructureUnavailable( true ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var path = SelectedRevisionFile()!;
        var choice = await Dialogs.FileNameAsync( this, new( UiText.RenameFile, Path.GetFileName( path ) ) ).ConfigureAwait(false);
        if ( choice is null || choice.Name == Path.GetFileName( path ) )
            return;
        if ( await RunFileStructureAsync( session => session.RenameResourceAsync( path, choice.Name ) ).ConfigureAwait(false) is { } renamed )
        {
            await RefreshLiveAsync().ConfigureAwait(false);
            GlobalStatus.Text = UiText.Format( UiText.FileRenamed, path, renamed );
        }
    }

    private async Task ChangeSelectedFileAsync( Func<EditingSession, string, Task> change, string status )
    {
        if ( FileStructureUnavailable( true ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var path = SelectedRevisionFile()!;
        if ( await RunFileStructureAsync( async session =>
            {
                await change( session, path ).ConfigureAwait(false);
                return path;
            } ).ConfigureAwait(false) is null )
            return;
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( status, path );
    }

    /// <summary>Runs a file operation on the current session; a refusal is shown and leaves the book unchanged.</summary>
    private async Task<string?> RunFileStructureAsync( Func<EditingSession, Task<string>> operation )
    {
        try
        {
            return await operation( Session ).ConfigureAwait(false);
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Book, UiText.FileOperationFailed );
            return null;
        }
    }
}

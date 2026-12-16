using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NewDocumentName = "new-document.xhtml";

    private EpubStructureSession? StructureSession => SessionParticipants?.Find<EpubStructureSession>();

    private void RegisterFileStructureCommands()
    {
        EpubFileCommands commands = new( () => StructureSession, SelectedRevisionFile, UiText.Lookup );
        commands.Register( _commandRouter, ChangeRevisionFileAsync, FindSelectedFileReferencesAsync, InsertSectionBreakAsync,
            () => ContentEditingUnavailable() );
    }

    private const int MaximumSectionNameNumber = 1000;

    /// <summary>
    /// Splits the active document at the caret into a new spine document after it, named by the user, and opens the new
    /// document. The caret and source are rechecked after the name is chosen; the split and link updates are one Undo step.
    /// </summary>
    private Task InsertSectionBreakAsync() => ContentEdits.RunDialogAsync( EpubFileCommands.SectionBreak,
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
        var choice = await Dialogs.FileNameAsync( this, new( UiText.Format( UiText.SectionBreakHeading, path ), suggested ) );
        if ( choice is null )
            return;
        if ( !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
        {
            GlobalStatus.Text = UiText.SectionBreakTargetChanged;
            return;
        }

        var caret = Math.Max( input.Range.Anchor, input.Range.Active );
        if ( await RunFileStructureAsync( () => Session.SplitDocumentAsync( path, input.Source.Text, caret, choice.Name, work.Token ) ) is not { } created )
            return;
        SelectDocumentForRebuild( BookSide.Revision, created );
        await RefreshAfterStructureChangeAsync();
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
    private async Task FindSelectedFileReferencesAsync( string path )
    {
        var name = Path.GetFileName( path );
        await FocusToolAsync( WorkspaceDockingState.FindPane );
        _findPanel.FocusRevisionSource( name );
        QueueFind( true );
        // Changing the panel's scope and query queues searches of its own; the count belongs to the last one.
        Task search;
        do
        {
            search = FindTask;
            await search;
        }
        while ( !ReferenceEquals( search, FindTask ) );

        if ( _closed )
            return;
        GlobalStatus.Text = UiText.Format( UiText.FileReferencesListed, name, _findPanel.Results.ItemCount );
    }

    private async Task<( string Name, string? Title )?> ChooseRevisionFileNameAsync( string? original )
    {
        FileNameRequest request = original is null ? new( EpubStructureText.AddDocument, NewDocumentName, UiText.NewDocumentTitle ) : new( EpubStructureText.RenameFile, original );
        var choice = await Dialogs.FileNameAsync( this, request );
        return choice is null || _closed ? null : ( choice.Name, choice.DocumentTitle );
    }

    private async Task ChangeRevisionFileAsync( EpubFileAction action )
    {
        if ( StructureSession is not { } view )
            return;
        var changed = await RunFileStructureAsync( () => view.ChangeAsync( action, SelectedRevisionFile, ChooseRevisionFileNameAsync ) );
        if ( changed is null || !ReferenceEquals( view, StructureSession ) )
            return;
        var path = changed.Path;
        if ( action == EpubFileAction.Add )
        {
            SelectDocumentForRebuild( BookSide.Revision, path );
        }
        await RefreshAfterStructureChangeAsync();
        if ( !ReferenceEquals( view, StructureSession ) )
            return;
        GlobalStatus.Text = action switch
        {
            EpubFileAction.Add => UiText.Format( UiText.DocumentAdded, path ),
            EpubFileAction.Rename => UiText.Format( UiText.FileRenamed, changed.Previous!, path ),
            EpubFileAction.Remove => UiText.Format( UiText.FileRemoved, path ),
            EpubFileAction.MoveUp or EpubFileAction.MoveDown => UiText.Format( UiText.DocumentMoved, path ),
            _ => throw new ArgumentOutOfRangeException( nameof( action ) )
        };
    }

    /// <summary>Runs a file operation on the current session; a refusal is shown and leaves the book unchanged.</summary>
    private async Task<T?> RunFileStructureAsync<T>( Func<Task<T>> operation ) where T : class?
    {
        try
        {
            return await operation();
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Book, UiText.FileOperationFailed );
            return null;
        }
    }
}

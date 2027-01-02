using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

public sealed partial class EpubStructureEditor<TOwner>
{
    private const int MaximumSectionNameNumber = 1000;

    /// <summary>Changes a file or the reading order as one Undo step; an added document opens.</summary>
    public async Task ChangeFileAsync( EpubFileAction action, Func<string?> file )
    {
        if ( host.Files is not { } files )
            return;
        var changed = await ApplyToFilesAsync( ChangeAsync );
        if ( changed is null || !ReferenceEquals( files, host.Files ) )
            return;
        var path = changed.Path;
        if ( action == EpubFileAction.Add )
        {
            host.SelectDocument( path, focus: PrepareChapterCaret( path ) );
        }
        await host.RefreshAfterStructureChangeAsync();
        if ( !ReferenceEquals( files, host.Files ) )
            return;
        host.Status = action switch
        {
            EpubFileAction.Add => ControlsText.Format( EpubStructureText.DocumentAdded, path ),
            EpubFileAction.Rename => ControlsText.Format( EpubStructureText.FileRenamed, changed.Previous!, path ),
            EpubFileAction.Remove => ControlsText.Format( EpubStructureText.FileRemoved, path ),
            EpubFileAction.MoveUp or EpubFileAction.MoveDown => ControlsText.Format( EpubStructureText.DocumentMoved, path ),
            EpubFileAction.MergeNext => ControlsText.Format( EpubStructureText.DocumentsMerged, changed.Previous!, path ),
            _ => throw new ArgumentOutOfRangeException( nameof( action ) )
        };
        return;

        async Task<EpubFileChange?> ChangeAsync()
        {
            if ( action is EpubFileAction.MoveUp or EpubFileAction.MoveDown && !await ConfirmMoveAsync() )
                return null;
            return await files.ChangeAsync( action, file, ChooseFileNameAsync );
        }

        async Task<bool> ConfirmMoveAsync()
        {
            if ( file() is not { } pathToMove || files.Revision is not { } revision )
                return false;
            var session = Session;
            var version = session.ChangeVersion;
            var snapshot = await session.ReadRevisionAsync();
            var review = await Task.Run( () => SpineMoveReview.Read( snapshot, pathToMove, action == EpubFileAction.MoveUp ) );
            return Current() && await host.Dialogs.ReviewSpineMoveAsync( host.Owner, review ) && Current();

            bool Current() => !host.Closed && ReferenceEquals( session, Session ) && ReferenceEquals( files, host.Files )
                && ReferenceEquals( revision, files.Revision ) && version == session.ChangeVersion && file() == pathToMove;
        }
    }

    /// <summary>Start typing in the first body paragraph, leaving the heading and any remembered selection in the previous chapter alone.</summary>
    private bool PrepareChapterCaret( string path )
    {
        var source = Session.Project.After!.GetDocumentSource( path );
        using var model = new DesignDocument( source );
        var paragraph = model.Blocks.FirstOrDefault( block => block.LocalName == HtmlTags.Paragraph );
        if ( paragraph is null || model.CurrentSourceOffset( paragraph ) is not { } start )
            return false;
        var offset = SourceXml.TagEnd( source, start );
        var caret = model.LocationAtSource( BookSide.Revision, path, offset );
        Session.Workspace.WorkIn( null );
        var view = Session.Workspace.ViewFor( BookSide.Revision, path );
        view.Position = caret;
        view.Selection = new( caret, caret );
        view.SelectionStart = view.SelectionEnd = offset;
        return true;
    }

    /// <summary>
    /// Splits the document at the caret into a new spine document after it, named by the user, and opens the new document.
    /// The caret and source are checked again after the name is chosen; the split and link updates are one Undo step.
    /// </summary>
    public Task InsertSectionBreakAsync() => host.RunAtSelectionAsync( EpubFileCommands.SectionBreak,
        edit => SplitAsync( new( edit.Buffer.Path, edit.Text, Math.Max( edit.Anchor, edit.Active ) ),
            EpubStructureText.SectionBreakHeading,
            () => edit.CanApply( EpubStructureText.SectionBreakTargetChanged ),
            edit.Cancellation ) );

    /// <summary>Splits a document before one of its blocks, as the section break does at the caret.</summary>
    public Task SplitAsync( StructurePlace boundary ) => SplitAsync( boundary, EpubStructureText.SplitBeforeBlockHeading, () => !host.Closed, CancellationToken.None );

    private async Task SplitAsync( StructurePlace boundary, string heading, Func<bool> canApply, CancellationToken cancellation )
    {
        var ( session, path ) = ( Session, boundary.Path );
        var resources = session.Project.After!.Resources;
        var extension = Path.GetExtension( path );
        var stem = Path.GetFileNameWithoutExtension( path );
        var suggested = Enumerable.Range( 2, MaximumSectionNameNumber )
            .Select( number => $"{stem}-{number}{extension}" )
            .First( name => !resources.ContainsKey( BookFiles.Folder( path ) + name ) );
        var choice = await host.Dialogs.FileNameAsync( host.Owner, new( ControlsText.Format( heading, path ), suggested ) );
        if ( choice is null || !canApply() || !ReferenceEquals( session, Session ) )
            return;
        if ( await ApplyToFilesAsync( () => session.SplitDocumentAsync( path, boundary.Source, boundary.Offset, choice.Name, cancellation ) ) is not { } created )
            return;
        host.SelectDocument( created );
        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.SectionBreakInserted, path, created );
    }

    /// <summary>Moves the blocks that the selection touches to the end of the document before theirs or to the start of the one after it.</summary>
    public Task MoveSelectedBlocksAsync( int direction ) => host.RunAtSelectionAsync( direction < 0 ? EpubFileCommands.BlocksToPrevious : EpubFileCommands.BlocksToNext,
        edit => MoveBlocksAsync( new( edit.Buffer.Path, edit.Text, edit.Anchor ), edit.Active, direction, edit.Cancellation ) );

    public Task MoveBlocksAsync( StructurePlace from, int active, int direction ) => MoveBlocksAsync( from, active, direction, CancellationToken.None );

    /// <summary>The document that the blocks came to opens at them. The change is one Undo step.</summary>
    private async Task MoveBlocksAsync( StructurePlace from, int active, int direction, CancellationToken cancellation )
    {
        var session = Session;
        if ( await ApplyToFilesAsync( () => session.MoveBlocksAsync( from.Path, from.Source, from.Offset, active, direction, cancellation ) ) is not { } move )
            return;
        host.SelectDocument( move.To.Path );
        await host.RefreshAfterStructureChangeAsync();
        await host.OpenAsync( new( BookSide.Revision, move.To.Path )
        {
            SourceOffset = move.To.Start
        } );
        host.Status = ControlsText.Format( EpubStructureText.BlocksMoved, move.To.Path );
    }

    private async Task<( string Name, string? Title )?> ChooseFileNameAsync( string? original )
    {
        FileNameRequest request = original is null
            ? new( EpubStructureText.AddDocument, EpubStructureSession.SuggestChapterName( Session.Project.After! ), EpubStructureText.NewDocumentTitle )
            : new( EpubStructureText.RenameFile, original );
        var choice = await host.Dialogs.FileNameAsync( host.Owner, request );
        return choice is null || host.Closed ? null : ( choice.Name, choice.DocumentTitle );
    }

    /// <summary>Runs a file operation; a refusal is shown and leaves the book unchanged.</summary>
    private async Task<T?> ApplyToFilesAsync<T>( Func<Task<T>> operation ) where T : class?
    {
        try
        {
            return await operation();
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, host.BookTitle, EpubStructureText.FileOperationFailed );
            return null;
        }
    }
}

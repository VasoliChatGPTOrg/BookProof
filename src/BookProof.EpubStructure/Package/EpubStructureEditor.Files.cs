using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

public sealed partial class EpubStructureEditor<TOwner>
{
    private const string NewDocumentName = "new-document.xhtml";
    private const int MaximumSectionNameNumber = 1000;

    /// <summary>Changes the selected file or the reading order as one Undo step; an added document opens.</summary>
    public async Task ChangeFileAsync( EpubFileAction action )
    {
        if ( host.Files is not { } files )
            return;
        var changed = await ApplyToFilesAsync( () => files.ChangeAsync( action, host.SelectedFile, ChooseFileNameAsync ) );
        if ( changed is null || !ReferenceEquals( files, host.Files ) )
            return;
        var path = changed.Path;
        if ( action == EpubFileAction.Add )
        {
            host.SelectDocument( path );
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
            _ => throw new ArgumentOutOfRangeException( nameof( action ) )
        };
    }

    /// <summary>
    /// Splits the document at the caret into a new spine document after it, named by the user, and opens the new document.
    /// The caret and source are checked again after the name is chosen; the split and link updates are one Undo step.
    /// </summary>
    public Task InsertSectionBreakAsync() => host.RunAtSelectionAsync( EpubFileCommands.SectionBreak,
        async edit =>
    {
        var path = edit.Buffer.Path;
        var resources = edit.Book.Resources;
        var extension = Path.GetExtension( path );
        var stem = Path.GetFileNameWithoutExtension( path );
        var suggested = Enumerable.Range( 2, MaximumSectionNameNumber )
            .Select( number => $"{stem}-{number}{extension}" )
            .First( name => !resources.ContainsKey( BookFiles.Folder( path ) + name ) );
        var choice = await host.Dialogs.FileNameAsync( host.Owner, new( ControlsText.Format( EpubStructureText.SectionBreakHeading, path ), suggested ) );
        if ( choice is null || !edit.CanApply( EpubStructureText.SectionBreakTargetChanged ) )
            return;
        var caret = Math.Max( edit.Anchor, edit.Active );
        if ( await ApplyToFilesAsync( () => edit.Session.SplitDocumentAsync( path, edit.Text, caret, choice.Name, edit.Cancellation ) ) is not { } created )
            return;
        host.SelectDocument( created );
        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.SectionBreakInserted, path, created );
    } );

    private async Task<( string Name, string? Title )?> ChooseFileNameAsync( string? original )
    {
        FileNameRequest request = original is null
            ? new( EpubStructureText.AddDocument, NewDocumentName, EpubStructureText.NewDocumentTitle )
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

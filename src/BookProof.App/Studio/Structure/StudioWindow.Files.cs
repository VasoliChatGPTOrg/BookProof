namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string NewDocumentName = "new-document.xhtml";

    private void RegisterFileStructureCommands()
    {
        _commandRouter.Register( "file-add-document", AddRevisionDocumentAsync, () => FileStructureUnavailable( false ) );
        _commandRouter.Register( "file-rename", RenameSelectedFileAsync, () => FileStructureUnavailable( true ) );
        _commandRouter.Register( "file-remove", () => ChangeSelectedFileAsync( ( session, path ) => session.RemoveResourceAsync( path ), UiText.FileRemoved ), () => FileStructureUnavailable( true ) );
        _commandRouter.Register( "file-move-up", () => ChangeSelectedFileAsync( ( session, path ) => session.MoveInSpineAsync( path, - 1 ), UiText.DocumentMoved ), () => FileStructureUnavailable( true ) );
        _commandRouter.Register( "file-move-down", () => ChangeSelectedFileAsync( ( session, path ) => session.MoveInSpineAsync( path, 1 ), UiText.DocumentMoved ), () => FileStructureUnavailable( true ) );
    }

    /// <summary>The revision file selected in Book, or the document of a selected heading.</summary>
    private string? SelectedRevisionFile() => ( _bookTreeControl.SelectedItem as TreeViewItem )?.Tag switch
    {
        DocumentLocation { Side: BookSide.Revision } location => location.Path,
        ExplorerResource { Side: BookSide.Revision } resource => resource.Path,
        ExplorerHeading { Location.Side: BookSide.Revision } heading => heading.Location.Path,
        _ => null
    };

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
        var after = SelectedRevisionFile() is { } selected && revision.Documents.Any( document => document.Path == selected ) ? selected : revision.Documents.LastOrDefault()?.Path;
        var choice = await Dialogs.FileNameAsync( this, new( UiText.AddDocument, NewDocumentName, UiText.NewDocumentTitle ) );
        if ( choice is null )
            return;
        if ( await RunFileStructureAsync( session => session.AddDocumentAsync( choice.Name, choice.DocumentTitle ?? "", after ) ) is not { } path )
            return;
        State.ActiveSide = BookSide.Revision;
        State.ActivePath = path;
        await RefreshLiveAsync();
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
        var choice = await Dialogs.FileNameAsync( this, new( UiText.RenameFile, Path.GetFileName( path ) ) );
        if ( choice is null || choice.Name == Path.GetFileName( path ) )
            return;
        if ( await RunFileStructureAsync( session => session.RenameResourceAsync( path, choice.Name ) ) is { } renamed )
        {
            await RefreshLiveAsync();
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
            await change( session, path );
            return path;
        } ) is null )
            return;
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( status, path );
    }

    /// <summary>Runs a file operation on the current session; a refusal is shown and leaves the book unchanged.</summary>
    private async Task<string?> RunFileStructureAsync( Func<EditingSession, Task<string>> operation )
    {
        try
        {
            return await operation( Session );
        }
        catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
        {
            GlobalStatus.Text = UiText.Format( UiText.FileOperationFailed, error.Message );
            return null;
        }
    }
}

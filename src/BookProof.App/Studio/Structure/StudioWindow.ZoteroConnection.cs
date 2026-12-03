using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Shows the state of Zotero Desktop and saves the reader's choice to connect or disconnect. Nothing in the project
    /// changes: a connection only allows later commands to read the library, and disconnecting keeps saved citations.
    /// </summary>
    private async Task ConnectZoteroAsync()
    {
        var zotero = _runtime.Zotero;
        using var dialog = new ZoteroConnectionDialog( zotero.Connected, zotero.CheckAsync );
        if ( await dialog.ShowDialog<bool?>( this ) is not { } connect || _closed )
            return;
        zotero.Remember( connect );
        UpdateContentCommands();
        GlobalStatus.Text = connect ? UiText.ZoteroConnected : UiText.ZoteroDisconnected;
    }

    private string? ZoteroLibraryUnavailable() =>
        OperatingSystem.IsBrowser() ? UiText.ZoteroDesktopOnly : !_runtime.Zotero.Connected ? UiText.ZoteroConnectFirst : RevisionUnavailable();

    /// <summary>
    /// Lets the reader search the connected library and adds the chosen records to the project's library as one Undo
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Refresh.
    /// </summary>
    private Task BrowseZoteroLibraryAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var zotero = _runtime.Zotero;
        var libraries = await zotero.LibrariesAsync( work.Token );
        if ( !Current() )
            return;
        if ( libraries.IsEmpty )
        {
            GlobalStatus.Text = UiText.ZoteroLibraryUnreachable;
            return;
        }

        var project = session.Project.Citations;
        using var dialog = new ZoteroLibraryDialog( zotero.Reader, libraries, project.Items.Select( item => item.Key ).ToHashSet() );
        if ( await dialog.ShowDialog<BibliographicItem[]?>( this ) is not { Length: > 0 } chosen || !Current() )
            return;
        var preview = new ReferenceImport( [ .. chosen ], 0 ).Preview( project, work.Token );
        session.ChangeCitations( project, preview.Apply( project ) );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.ZoteroRecordsAdded, preview.Added.Length, preview.Duplicates, preview.Conflicts );

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && session.Project.After is not null;
    } );
}

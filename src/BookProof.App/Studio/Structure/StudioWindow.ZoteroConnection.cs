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
        var dialog = new ZoteroConnectionDialog( zotero.Connected, zotero.CheckAsync );
        if ( await dialog.ShowDialog<bool?>( this ) is not { } connect || _closed )
            return;
        zotero.Remember( connect );
        GlobalStatus.Text = connect ? UiText.ZoteroConnected : UiText.ZoteroDisconnected;
    }
}

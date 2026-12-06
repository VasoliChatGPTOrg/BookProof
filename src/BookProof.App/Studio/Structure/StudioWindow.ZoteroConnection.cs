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
        if ( await dialog.ShowDialog<bool?>( this ).ConfigureAwait(false) is not { } connect || _closed )
            return;
        zotero.Remember( connect );
        UpdateContentCommands();
        GlobalStatus.Text = connect ? UiText.ZoteroConnected : UiText.ZoteroDisconnected;
    }

    private string? ZoteroLibraryUnavailable() =>
        OperatingSystem.IsBrowser() ? UiText.ZoteroDesktopOnly : !_runtime.ReferenceProviders.AnyReadable ? UiText.ZoteroConnectFirst : RevisionUnavailable();

    /// <summary>The background work of the web API commands; closing the window or a newer request cancels it.</summary>
    private readonly LatestOperation _zoteroWebWork = new();

    internal ZoteroWebConnection ZoteroWeb => _runtime.ReferenceProviders.Web;

    /// <summary>Connect is offered until a key is accepted; once connected, its reason names the connected account.</summary>
    private string? ZoteroWebConnectUnavailable() => OperatingSystem.IsBrowser() ? UiText.ZoteroWebDesktopOnly
        : ZoteroWeb.Status == ReferenceProviderStatus.Connected ? ZoteroWebConnectionDialog.Describe( ReferenceProviderStatus.Connected, ZoteroWeb.AccountName ) : null;

    /// <summary>Refresh needs a key the API has not refused; Disconnect needs only a key.</summary>
    private string? ZoteroWebRefreshUnavailable() => ZoteroWebDisconnectUnavailable()
        ?? ( ZoteroWeb.Status == ReferenceProviderStatus.Unauthorized ? UiText.ZoteroWebStatusRefused : null );

    private string? ZoteroWebDisconnectUnavailable() => OperatingSystem.IsBrowser() ? UiText.ZoteroWebDesktopOnly : !ZoteroWeb.HasKey ? UiText.ZoteroWebConnectFirst : null;

    /// <summary>
    /// Shows the web API's true state on its ribbon command, as help text and in the tooltip, which also appears while
    /// the command is unavailable because a key is connected.
    /// </summary>
    private void ShowZoteroWebState()
    {
        var state = ZoteroWeb.Status is { } status ? ZoteroWebConnectionDialog.Describe( status, ZoteroWeb.AccountName ) : UiText.ZoteroWebNotConnected;
        foreach ( var control in Commands.GetValueOrDefault( "zotero-web-connect" ) ?? [] )
        {
            Avalonia.Automation.AutomationProperties.SetHelpText( control, state );
            ToolTip.SetShowOnDisabled( control, true );
            ToolTip.SetTip( control, UiText.Format( UiText.TwoPartDetail, CommandTip( "zotero-web-connect", UiText.ZoteroWebConnectionTitle ), state ) );
        }
    }

    /// <summary>
    /// Asks for a web API key and connects once the API accepted it. Nothing in the project changes, and the key appears
    /// in no message: the status line names only the account.
    /// </summary>
    private async Task ConnectZoteroWebAsync()
    {
        var web = ZoteroWeb;
        using var dialog = new ZoteroWebConnectionDialog( web.KeepsKeyAcrossSessions, web.ConnectAsync );
        if ( await dialog.ShowDialog<bool?>( this ).ConfigureAwait(false) is not true || _closed )
            return;
        UpdateContentCommands();
        GlobalStatus.Text = ZoteroWebConnectionDialog.Describe( ReferenceProviderStatus.Connected, web.AccountName );
    }

    /// <summary>Asks the API again what the key may read and reports its true state; records read earlier stay available.</summary>
    private Task RefreshZoteroWebAsync() => _zoteroWebWork.RunAsync( async work =>
    {
        var web = ZoteroWeb;
        var status = await web.RefreshAsync( work.Token ).ConfigureAwait(false);
        if ( !work.IsCurrent || _closed )
            return;
        UpdateContentCommands();
        GlobalStatus.Text = status is { } answer ? ZoteroWebConnectionDialog.Describe( answer, web.AccountName ) : UiText.ZoteroWebNoStoredKey;
    } );

    /// <summary>Removes the key and the connection state; records and citations already in the project stay.</summary>
    private void DisconnectZoteroWeb()
    {
        _zoteroWebWork.Cancel();
        ZoteroWeb.Disconnect();
        UpdateContentCommands();
        GlobalStatus.Text = UiText.ZoteroWebDisconnected;
    }

    /// <summary>
    /// Lets the reader search the libraries of the connected sources and adds the chosen records to the project's library as one Undo
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Refresh.
    /// </summary>
    private Task BrowseZoteroLibraryAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var libraries = await _runtime.ReferenceProviders.LibrariesAsync( work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( libraries.IsEmpty )
        {
            GlobalStatus.Text = UiText.ZoteroLibraryUnreachable;
            return;
        }

        var project = session.Project.Citations;
        using var dialog = new ZoteroLibraryDialog( libraries, project.Items.Select( item => item.Key ).ToHashSet() );
        if ( await dialog.ShowDialog<BibliographicItem[]?>( this ).ConfigureAwait(false) is not { Length: > 0 } chosen || !Current() )
            return;
        var preview = new ReferenceImport( [ .. chosen ], 0 ).Preview( project, work.Token );
        session.ChangeCitations( project, preview.Apply( project ) );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.ZoteroRecordsAdded, preview.Added.Length, preview.Duplicates, preview.Conflicts );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && session.Project.After is not null;
    } );
}

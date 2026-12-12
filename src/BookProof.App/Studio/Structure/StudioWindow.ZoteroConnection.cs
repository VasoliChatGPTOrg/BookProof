using Avalonia.Automation;
using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    partial void RegisterZoteroCommands()
    {
        _commandRouter.Register( "citation-library", BrowseZoteroLibraryAsync, ZoteroLibraryUnavailable );
        _commandRouter.Register( "zotero-connect", ConnectZoteroAsync, () => OperatingSystem.IsBrowser() ? ZoteroUiText.ZoteroDesktopOnly : null );
        _commandRouter.Register( "zotero-web-connect", ConnectZoteroWebAsync, ZoteroWebConnectUnavailable );
        _commandRouter.Register( "zotero-web-refresh", RefreshZoteroWebAsync, ZoteroWebRefreshUnavailable );
        _commandRouter.Register( "zotero-web-disconnect", DisconnectZoteroWebAsync, ZoteroWebDisconnectUnavailable );
    }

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
        GlobalStatus.Text = connect ? ZoteroUiText.ZoteroConnected : ZoteroUiText.ZoteroDisconnected;
    }

    private string? ZoteroLibraryUnavailable() =>
        OperatingSystem.IsBrowser() ? ZoteroUiText.ZoteroDesktopOnly : !_runtime.ReferenceProviders.AnyReadable ? ZoteroUiText.ZoteroConnectFirst : RevisionUnavailable();

    /// <summary>The background work of the web API commands; closing the window or a newer request cancels it.</summary>
    // Session: kept, the Zotero web connection belongs to the application, not to a session.
    private readonly LatestOperation _zoteroWebWork = new();

    internal ZoteroWebConnection ZoteroWeb => _runtime.ReferenceProviders.Web;

    /// <summary>Connect is offered until a key is accepted; once connected, its reason names the connected account.</summary>
    private string? ZoteroWebConnectUnavailable() => OperatingSystem.IsBrowser() ? ZoteroUiText.ZoteroWebDesktopOnly
        : ZoteroWeb.Status == ReferenceProviderStatus.Connected ? ZoteroWebConnectionDialog.Describe( ReferenceProviderStatus.Connected, ZoteroWeb.AccountName ) : null;

    /// <summary>Refresh needs a key the API has not refused; Disconnect needs only a key.</summary>
    private string? ZoteroWebRefreshUnavailable() => ZoteroWebDisconnectUnavailable()
        ?? ( ZoteroWeb.Status == ReferenceProviderStatus.Unauthorized ? ZoteroUiText.ZoteroWebStatusRefused : null );

    private string? ZoteroWebDisconnectUnavailable() => OperatingSystem.IsBrowser() ? ZoteroUiText.ZoteroWebDesktopOnly : !ZoteroWeb.HasKey ? ZoteroUiText.ZoteroWebConnectFirst : null;

    /// <summary>
    /// Shows the web API's true state on its ribbon command, as help text and in the tooltip, which also appears while
    /// the command is unavailable because a key is connected.
    /// </summary>
    partial void ShowZoteroWebState()
    {
        var state = ZoteroWeb.Status is { } status ? ZoteroWebConnectionDialog.Describe( status, ZoteroWeb.AccountName )
            : ZoteroWeb.KeyRemembered ? ZoteroUiText.ZoteroWebKeyRemembered : ZoteroUiText.ZoteroWebNotConnected;
        foreach ( var control in Commands.GetValueOrDefault( "zotero-web-connect" ) ?? [] )
        {
            AutomationProperties.SetHelpText( control, state );
            ToolTip.SetShowOnDisabled( control, true );
            ToolTip.SetTip( control, UiText.Format( UiText.TwoPartDetail, CommandTip( "zotero-web-connect", UiText.ZoteroWebConnectionTitle ), state ) );
        }
    }

    /// <summary>
    /// Asks for a web API key and connects once the API accepted it, keeping the key on this device only when the reader
    /// asked and the device can. Nothing in the project changes, and the key appears in no message: the status line names
    /// the account and, unless the key lasts for the session as chosen, where it is kept.
    /// </summary>
    private async Task ConnectZoteroWebAsync()
    {
        var web = ZoteroWeb;
        var storage = await web.StorageAsync( CancellationToken.None );
        if ( _closed )
            return;
        using var dialog = new ZoteroWebConnectionDialog( storage, web.KeyRemembered, web.ConnectAsync );
        if ( await dialog.ShowDialog<bool?>( this ) is not true || _closed )
            return;
        UpdateContentCommands();
        var connected = ZoteroWebConnectionDialog.Describe( ReferenceProviderStatus.Connected, web.AccountName );
        GlobalStatus.Text = web.KeyKept switch
        {
            ZoteroWebKeyKept.OnDevice => UiText.Format( UiText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyKeptOnDevice ),
            ZoteroWebKeyKept.StoreRefused => UiText.Format( UiText.TwoPartDetail, connected, ZoteroUiText.ZoteroWebKeyStoreRefused ),
            _ => connected
        };
    }

    /// <summary>
    /// Asks the API again what the key may read and reports its true state; records read earlier stay available. A key
    /// remembered on this device is read from the credential store here, and a refusal of the store is reported.
    /// </summary>
    private Task RefreshZoteroWebAsync() => _zoteroWebWork.RunAsync( async work =>
    {
        var web = ZoteroWeb;
        ReferenceProviderStatus? status;
        try
        {
            status = await web.RefreshAsync( work.Token );
        }
        catch ( CredentialStoreException )
        {
            if ( work.IsCurrent && !_closed )
            {
                GlobalStatus.Text = ZoteroUiText.ZoteroWebKeyUnreadable;
            }

            return;
        }

        if ( !work.IsCurrent || _closed )
            return;
        UpdateContentCommands();
        GlobalStatus.Text = status is { } answer ? ZoteroWebConnectionDialog.Describe( answer, web.AccountName ) : ZoteroUiText.ZoteroWebNoStoredKey;
    } );

    /// <summary>
    /// Removes the connection state at once and the stored key after it; records and citations already in the project
    /// stay. A key the credential store refused to remove is named, so the reader can remove it there.
    /// </summary>
    private async Task DisconnectZoteroWebAsync()
    {
        _zoteroWebWork.Cancel();
        var removal = ZoteroWeb.DisconnectAsync();
        UpdateContentCommands();
        GlobalStatus.Text = ZoteroUiText.ZoteroWebDisconnected;
        if ( await removal || _closed )
            return;
        GlobalStatus.Text = UiText.Format( ZoteroUiText.ZoteroWebKeyNotRemoved, ZoteroWebConnection.KeyIdentity.QualifiedName );
    }

    /// <summary>
    /// Lets the reader search the libraries of the connected sources and adds the chosen records to the project's library as one Undo
    /// step. Records already there are kept; one whose metadata differs from the project's snapshot is left for Refresh.
    /// </summary>
    private Task BrowseZoteroLibraryAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var libraries = await _runtime.ReferenceProviders.LibrariesAsync( work.Token );
        if ( !Current() )
            return;
        if ( libraries.IsEmpty )
        {
            GlobalStatus.Text = ZoteroUiText.ZoteroLibraryUnreachable;
            return;
        }

        var project = session.Project.Citations;
        using var dialog = new ZoteroLibraryDialog( libraries, project.Items.Select( item => item.Key ).ToHashSet() );
        if ( await dialog.ShowDialog<BibliographicItem[]?>( this ) is not { Length: > 0 } chosen || !Current() )
            return;
        var preview = new ReferenceImport( [ .. chosen ], 0 ).Preview( project, work.Token );
        session.ChangeCitations( project, preview.Apply( project ) );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( ZoteroUiText.ZoteroRecordsAdded, preview.Added.Length, preview.Duplicates, preview.Conflicts );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && session.Project.After is not null;
    } );
}

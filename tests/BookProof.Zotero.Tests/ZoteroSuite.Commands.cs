using System.Globalization;
using System.Net;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #659 and #384. A delayed Desktop choice must not change the connection after its workspace closed.
    [ Fact( DisplayName = "A Desktop connection choice applies only while the provider host is open" ) ]
    public async Task ConnectionLifetime()
    {
        using var store = new PendingCredentialStore();
        var connected = false;
        var closed = false;
        var changes = 0;
        List<string> messages = [];
        using var desktop = new ZoteroConnection( () => connected, value => connected = value );
        TaskCompletionSource<bool?> choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        using var workflow = new ZoteroConnectionWorkflow( new( desktop, store.Web ),
            new( () => choice.Task, _ => throw new InvalidOperationException(), () => closed, () => changes ++, messages.Add ),
            isBrowser: false );
        Dictionary<string, Func<Task>> bindings = [];
        workflow.Register( ( id, run, _ ) => bindings.Add( id, run ), () => null, () => Task.CompletedTask, () => Task.CompletedTask );
        var pending = bindings[ "zotero-connect" ]();
        closed = true;
        choice.SetResult( true );
        await pending;
        Assert.False( connected );
        Assert.True( changes == 0 && messages.Count == 0 );
        closed = false;
        await bindings[ "zotero-connect" ]();
        Assert.True( connected );
        Assert.True( changes == 1 && messages.Single() == ZoteroUiText.ZoteroConnected );
    }

    // #659 and #646. The optional provider owns exactly its bindings and reads the current revision on each query.
    // #687 (from #394) adds the explicit metadata re-read as a sixth binding with the same refusals as browsing: it needs a readable
    // source and a revision. The five original bindings, their refusal priority and their order are unchanged.
    // #659, #385 and #646. Preserve provider refusal priority, live revision state and the original asynchronous actions.
    [ Fact( DisplayName = "Zotero binds its actions without borrowing a revision for connection management" ) ]
    public async Task ProviderBindings()
    {
        using var store = new PendingCredentialStore();
        var connected = false;
        using var desktop = new ZoteroConnection( () => connected, value => connected = value );
        ZoteroCommandState commands = new( new( desktop, store.Web ), isBrowser: false );
        Dictionary<string, ( Func<Task> Run, Func<string?> Reason )> bindings = [];
        var revision = "revision";
        List<string> calls = [];
        commands.Register( ( id, run, reason ) => bindings.Add( id, ( run, reason ) ),
            () => revision,
            new( Record( "citation-library" ), Record( "zotero-update-records" ), Record( "zotero-connect" ), Record( "zotero-web-connect" ), Record( "zotero-web-refresh" ), Record( "zotero-web-disconnect" ) ) );
        var browse = bindings[ "citation-library" ];
        var update = bindings[ ZoteroCommandState.UpdateRecords ];
        Assert.True( browse.Reason() == ZoteroUiText.ZoteroConnectFirst && update.Reason() == ZoteroUiText.ZoteroConnectFirst && calls.Count == 0 );
        desktop.Remember( true );
        Assert.True( browse.Reason() == revision && update.Reason() == revision && bindings[ "zotero-connect" ].Reason() is null );
        revision = null;
        string[] expected = [ "citation-library", "zotero-update-records", "zotero-connect", "zotero-web-connect", "zotero-web-refresh", "zotero-web-disconnect" ];
        Assert.True( bindings.Count == expected.Length );
        foreach ( var id in expected )
        {
            var action = bindings[ id ];
            Assert.True( action.Reason() is null );
            await action.Run();
        }

        Assert.True( calls.SequenceEqual( expected ) );
        return;
        Func<Task> Record( string id ) => () =>
        {
            calls.Add( id );
            return Task.CompletedTask;
        };
    }

    // #659, #385 and #603. Querying a command must never perform the connection it offers.
    // The ribbon and keyboard share the same translated explanation, including after a language change.
    [ Fact( DisplayName = "Zotero command availability follows the current platform, sources and language without opening a connection" ) ]
    public void CommandAvailability()
    {
        using var store = new PendingCredentialStore();
        var connected = false;
        using var desktop = new ZoteroConnection( () => connected, value => connected = value );
        var providers = new ReferenceProviders( desktop, store.Web );
        var browser = new ZoteroCommandState( providers, isBrowser: true );
        Assert.True( browser.DesktopUnavailable() == ZoteroUiText.ZoteroDesktopOnly && browser.LibraryUnavailable() == ZoteroUiText.ZoteroDesktopOnly );
        Assert.True( browser.WebConnectUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly );
        Assert.True( browser.WebDisconnectUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly
            && browser.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly );
        var commands = new ZoteroCommandState( providers, isBrowser: false );
        Assert.True( commands.DesktopUnavailable() is null && commands.LibraryUnavailable() == ZoteroUiText.ZoteroConnectFirst );
        Assert.True( commands.WebConnectUnavailable() is null && commands.WebRefreshUnavailable() is null && commands.WebDisconnectUnavailable() is null );
        Assert.True( commands.WebDescription == ZoteroUiText.ZoteroWebKeyRemembered && commands.StorageNotice is null );
        desktop.Remember( true );
        Assert.True( commands.LibraryUnavailable() is null && browser.LibraryUnavailable() == ZoteroUiText.ZoteroDesktopOnly );
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
            var latin = commands.WebDescription;
            Assert.True( latin == ZoteroUiText.ZoteroWebKeyRemembered );
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            Assert.True( commands.WebDescription == ZoteroUiText.ZoteroWebKeyRemembered && commands.WebDescription != latin );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        Assert.True( store is { ReadCount: 0, Api.Requests.Count: 0 } );
    }

    // #659 and #385. A refused key cannot be refreshed but may be disconnected or replaced.
    // A provider must keep previously loaded records available while the network is down.
    [ Fact( DisplayName = "The Zotero commands track connected, offline, refused and disconnected states" ) ]
    public async Task CommandTransitions()
    {
        using var store = new PendingCredentialStore();
        using var desktop = new ZoteroConnection( () => false, _ => throw new InvalidOperationException() );
        var commands = new ZoteroCommandState( new( desktop, store.Web ), isBrowser: false );
        store.Read.SetResult( SimulatedZoteroWeb.ValidKey );
        await store.Web.RefreshAsync( CancellationToken.None );
        Assert.True( commands.WebConnectUnavailable() == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" ) );
        Assert.True( commands.StorageNotice == ZoteroUiText.ZoteroWebKeyKeptOnDevice && commands.LibraryUnavailable() is null );
        Assert.False( commands.WebDescription.Contains( SimulatedZoteroWeb.ValidKey, StringComparison.Ordinal ) );
        store.Api.Offline = true;
        await store.Web.RefreshAsync( CancellationToken.None );
        Assert.True( commands.WebDescription == ZoteroUiText.ZoteroWebStatusUnreachable && commands.LibraryUnavailable() is null );
        Assert.True( commands.WebConnectUnavailable() is null && commands.WebRefreshUnavailable() is null && commands.StorageNotice is null );
        store.Api.Offline = false;
        store.Api.Override = _ => new( HttpStatusCode.Forbidden );
        store.Removed.SetResult();
        await store.Web.RefreshAsync( CancellationToken.None );
        Assert.True( commands.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebStatusRefused
            && commands.WebDescription == ZoteroUiText.ZoteroWebStatusRefused );
        Assert.True( commands.WebConnectUnavailable() is null && commands.WebDisconnectUnavailable() is null );
        await store.Web.DisconnectAsync();
        Assert.True( commands.WebDescription == ZoteroUiText.ZoteroWebNotConnected && commands.LibraryUnavailable() == ZoteroUiText.ZoteroConnectFirst );
        Assert.True( commands.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebConnectFirst
            && commands.WebDisconnectUnavailable() == ZoteroUiText.ZoteroWebConnectFirst );
    }
}

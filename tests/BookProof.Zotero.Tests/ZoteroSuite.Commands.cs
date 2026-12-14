using System.Globalization;
using System.Net;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;

namespace Vipl.BookProof.Zotero.Tests;

internal sealed partial class ZoteroSuite
{
    // #659, #385 and #646. Preserve provider refusal priority, live revision state and the original asynchronous actions.
    private static async Task ProviderBindings()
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
            new( Record( "citation-library" ), Record( "zotero-connect" ), Record( "zotero-web-connect" ),
                Record( "zotero-web-refresh" ), Record( "zotero-web-disconnect" ) ) );

        var browse = bindings[ "citation-library" ];
        Check( browse.Reason() == ZoteroUiText.ZoteroConnectFirst && calls.Count == 0 );
        desktop.Remember( true );
        Check( browse.Reason() == revision && bindings[ "zotero-connect" ].Reason() is null );
        revision = null;
        string[] expected = [ "citation-library", "zotero-connect", "zotero-web-connect", "zotero-web-refresh", "zotero-web-disconnect" ];
        Check( bindings.Count == expected.Length );
        foreach ( var id in expected )
        {
            var action = bindings[ id ];
            Check( action.Reason() is null );
            await action.Run();
        }
        Check( calls.SequenceEqual( expected ) );
        return;

        Func<Task> Record( string id ) => () =>
        {
            calls.Add( id );
            return Task.CompletedTask;
        };
    }

    // #659, #385 and #603. Querying a command must never perform the connection it offers.
    // The ribbon and keyboard share the same translated explanation, including after a language change.
    private static Task CommandAvailability()
    {
        using var store = new PendingCredentialStore();
        var connected = false;
        using var desktop = new ZoteroConnection( () => connected, value => connected = value );
        var providers = new ReferenceProviders( desktop, store.Web );
        var browser = new ZoteroCommandState( providers, isBrowser: true );
        Check( browser.DesktopUnavailable() == ZoteroUiText.ZoteroDesktopOnly && browser.LibraryUnavailable() == ZoteroUiText.ZoteroDesktopOnly );
        Check( browser.WebConnectUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly );
        Check( browser.WebDisconnectUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly && browser.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebDesktopOnly );

        var commands = new ZoteroCommandState( providers, isBrowser: false );
        Check( commands.DesktopUnavailable() is null && commands.LibraryUnavailable() == ZoteroUiText.ZoteroConnectFirst );
        Check( commands.WebConnectUnavailable() is null && commands.WebRefreshUnavailable() is null && commands.WebDisconnectUnavailable() is null );
        Check( commands.WebDescription == ZoteroUiText.ZoteroWebKeyRemembered && commands.StorageNotice is null );
        desktop.Remember( true );
        Check( commands.LibraryUnavailable() is null && browser.LibraryUnavailable() == ZoteroUiText.ZoteroDesktopOnly );

        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Latn" );
            var latin = commands.WebDescription;
            Check( latin == ZoteroUiText.ZoteroWebKeyRemembered );
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( "sr-Cyrl" );
            Check( commands.WebDescription == ZoteroUiText.ZoteroWebKeyRemembered && commands.WebDescription != latin );
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        Check( store is { ReadCount: 0, Api.Requests.Count: 0 } );
        return Task.CompletedTask;
    }

    // #659 and #385. A refused key cannot be refreshed but may be disconnected or replaced.
    // A provider must keep previously loaded records available while the network is down.
    private static async Task CommandTransitions()
    {
        using var store = new PendingCredentialStore();
        using var desktop = new ZoteroConnection( () => false, _ => throw new InvalidOperationException() );
        var commands = new ZoteroCommandState( new( desktop, store.Web ), isBrowser: false );
        store.Read.SetResult( SimulatedZoteroWeb.ValidKey );
        await store.Web.RefreshAsync( CancellationToken.None );
        Check( commands.WebConnectUnavailable() == ZoteroUiText.DescribeWebStatus( ReferenceProviderStatus.Connected, "reader" ) );
        Check( commands.StorageNotice == ZoteroUiText.ZoteroWebKeyKeptOnDevice && commands.LibraryUnavailable() is null );
        Check( !commands.WebDescription.Contains( SimulatedZoteroWeb.ValidKey, StringComparison.Ordinal ) );

        store.Api.Offline = true;
        await store.Web.RefreshAsync( CancellationToken.None );
        Check( commands.WebDescription == ZoteroUiText.ZoteroWebStatusUnreachable && commands.LibraryUnavailable() is null );
        Check( commands.WebConnectUnavailable() is null && commands.WebRefreshUnavailable() is null && commands.StorageNotice is null );

        store.Api.Offline = false;
        store.Api.Override = _ => new( HttpStatusCode.Forbidden );
        store.Removed.SetResult();
        await store.Web.RefreshAsync( CancellationToken.None );
        Check( commands.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebStatusRefused && commands.WebDescription == ZoteroUiText.ZoteroWebStatusRefused );
        Check( commands.WebConnectUnavailable() is null && commands.WebDisconnectUnavailable() is null );

        await store.Web.DisconnectAsync();
        Check( commands.WebDescription == ZoteroUiText.ZoteroWebNotConnected && commands.LibraryUnavailable() == ZoteroUiText.ZoteroConnectFirst );
        Check( commands.WebRefreshUnavailable() == ZoteroUiText.ZoteroWebConnectFirst && commands.WebDisconnectUnavailable() == ZoteroUiText.ZoteroWebConnectFirst );
    }
}

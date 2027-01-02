using System.Globalization;
using System.Net;
using Vipl.BookProof.References;
using Vipl.BookProof.Zotero.Presentation;
using Xunit;

namespace Vipl.BookProof.Zotero.Tests;

public sealed partial class ZoteroSuite
{
    // #387 and #659: provider offsets count skipped and repeated entries. Only unique works appear in the picker.
    [ Fact( DisplayName = "Zotero paging counts all provider rows and preserves chosen works across searches" ) ]
    public async Task LibraryPages()
    {
        using var transport = new HttpMessageInvoker( new ScriptedTransport( _ => ZoteroAnswer( ZoteroItemsPage, 8 ) ) );
        var reader = new ReferenceLibraryReader( new ZoteroLocalProvider( transport ) );
        var results = new ZoteroLibraryResults();
        var first = await reader.ReadAsync( new( "user:7001" ), ct: TestContext.Current.CancellationToken );
        results.Show( first );
        Assert.True( results.Shown.Count == 2 && results.NextStart == 4 );
        var second = await reader.ReadAsync( new( "user:7001", Start: results.NextStart.GetValueOrDefault() ), ct: TestContext.Current.CancellationToken );
        results.Show( second );
        Assert.True( second.Page.Start == 4 && results.NextStart is null && results.Shown.SequenceEqual( first.Page.Items ) );
        // A page containing only notes advances. A provider returning nothing must not offer a loop on the same offset.
        results.Show( new( new( [], 10, 0, 3 ), false ) );
        Assert.True( results.Shown.Count == 0 && results.NextStart == 3 && results.Status != ZoteroUiText.ZoteroLibraryEmpty );
        results.Show( new( new( [], 10, 3, 0 ), false ) );
        Assert.True( results.NextStart is null && results.Status == ZoteroUiText.ZoteroLibraryEmpty );
        // Keep a chosen edition when a different search hides it. Deselect only visible records, including offline.
        var ( firstWork, secondWork ) = ( first.Page.Items[ 0 ], first.Page.Items[ 1 ] );
        results.Show( first );
        results.Choose( [ secondWork, firstWork, secondWork ] );
        Assert.True( results.Chosen.SequenceEqual( [ secondWork, firstWork ] ) );
        results.Show( new( new( [ secondWork ], 1, 0, 0 ), true, ReferenceProviderStatus.Throttled ) );
        Assert.True( results.Status == string.Format( CultureInfo.CurrentCulture, ZoteroUiText.ZoteroLibraryThrottled, 1, 1 ) );
        results.Choose( [] );
        Assert.True( results.Chosen.SequenceEqual( [ firstWork ] ) && results.IsChosen( firstWork.Key ) && !results.IsChosen( secondWork.Key ) );
        results.Choose( [ secondWork ] );
        Assert.True( results.Chosen.SequenceEqual( [ firstWork, secondWork ] ) );
    }

    // #754: "Show Zotero connection state and preserve local work during disconnect and retry." The page that was not read is the one asked for
    // again, and a refused key is not sent again (#385).
    [ Theory( DisplayName = "A page that Zotero did not give can be asked for again unless the key was refused" ) ]
    [ InlineData( ReferenceProviderStatus.NotRunning, 100 ) ]
    [ InlineData( ReferenceProviderStatus.Throttled, 0 ) ]
    [ InlineData( ReferenceProviderStatus.Unauthorized, null ) ]
    public void PageToReadAgain( ReferenceProviderStatus status, int? start )
    {
        ZoteroLibraryResults results = new();
        results.Show( new( new( [], 0, start ?? 0, 0 ), true, status ) );
        Assert.Equal( start, results.RetryStart );
        results.Show( new( new( [], 0, 0, 0 ), false ) );
        Assert.Null( results.RetryStart );
    }

    // #754: "Show Zotero connection state". The state comes from what Zotero last answered, and reading it asks nothing (#659).
    [ Fact( DisplayName = "The Zotero Desktop command describes the last answer of Zotero without asking for another" ) ]
    public async Task DesktopStateFollowsTheLastAnswer()
    {
        var ( running, connected ) = ( false, false );
        ScriptedTransport transport = new( request => running
            ? request.RequestUri!.AbsolutePath == "/connector/ping" ? new( HttpStatusCode.OK ) : ZoteroAnswer( ZoteroCollections )
            : throw new HttpRequestException( "Connection refused" ) );
        using var store = new PendingCredentialStore();
        using var desktop = new ZoteroConnection( () => connected, value => connected = value, () => new HttpMessageInvoker( transport ) );
        ZoteroCommandState state = new( new( desktop, store.Web ), isBrowser: false );
        Assert.Equal( ZoteroUiText.ZoteroDisconnected, state.DesktopDescription );
        desktop.Remember( true );
        Assert.Equal( ZoteroUiText.ZoteroConnected, state.DesktopDescription );
        Assert.Empty( transport.Requests );

        await desktop.LibrariesAsync( TestContext.Current.CancellationToken );
        Assert.StartsWith( ZoteroUiText.ZoteroStatusNotRunning, state.DesktopDescription, StringComparison.Ordinal );
        Assert.EndsWith( ZoteroUiText.ZoteroStartInstructions, state.DesktopDescription, StringComparison.Ordinal );
        running = true;
        await desktop.Reader.Provider.CollectionsAsync( "user:7001", TestContext.Current.CancellationToken );
        Assert.Equal( ZoteroUiText.ZoteroConnected, state.DesktopDescription );
        running = false;
        await desktop.CheckAsync( TestContext.Current.CancellationToken );
        Assert.StartsWith( ZoteroUiText.ZoteroStatusNotRunning, state.DesktopDescription, StringComparison.Ordinal );
        Assert.Equal( ZoteroUiText.ZoteroDesktopOnly, new ZoteroCommandState( new( desktop, store.Web ), isBrowser: true ).DesktopDescription );
    }
}

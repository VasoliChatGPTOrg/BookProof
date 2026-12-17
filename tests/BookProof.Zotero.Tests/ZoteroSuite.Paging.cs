using System.Globalization;
using Vipl.BookProof.References;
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
}

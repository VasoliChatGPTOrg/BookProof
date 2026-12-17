using Vipl.BookProof.Lexicon.Localization;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

public sealed partial class LexiconChecks
{
    // #653, #440: the dialog must not offer an online page for an empty query or crash while a pasted word is incomplete.
    [ Fact( DisplayName = "Offline and explicit online lookup reject invalid words without opening a dictionary page" ) ]
    public void InvalidWordLookup()
    {
        foreach ( var input in new[]
        {
            ".",
            "..",
            " — ",
            "\uD800",
            "a\uDC00"
        }

        )
        {
            Assert.Equal( LexicalLookupStatus.NoWord, Find( [], input, "sr", cancellationToken: TestContext.Current.CancellationToken ).Status );
            Assert.True( OnlineLexicalLookup.Address( input, "sr" ) is null );
        }

        const string decomposed = " rec\u030C ";
        Assert.Equal( "reč", Find( [], decomposed, "sr", cancellationToken: TestContext.Current.CancellationToken ).Word );
        Assert.Equal( "/wiki/re%C4%8D", OnlineLexicalLookup.Address( decomposed, "sr-Latn" )?.AbsolutePath );
        // MediaWiki Manual:Page_title counts UTF-8 bytes, independently of the length accepted by System.Uri.
        var stem = new string( 'ч', 127 );
        Assert.True( OnlineLexicalLookup.Address( stem + "a", "sr" ) is not null );
        Assert.True( OnlineLexicalLookup.Address( stem + "ч", "sr" ) is null );
        Assert.Equal( LexicalLookupStatus.NoDictionary, Find( [], stem + "ч", "sr", cancellationToken: TestContext.Current.CancellationToken ).Status );
        Assert.True( OnlineLexicalLookup.Address( new string( 'a', 70_000 ), "en" ) is null );
    }

    private static async Task<IReadOnlyList<string>> RunRemoval( LexicalDictionaryLibrary library, string word, string language, Func<DictionaryLookupRequest, Task<DictionaryLookupChoice?>> choose )
    {
        List<string> statuses = [];
        DictionaryLookupHost host = new( () => true, choose, () => throw new InvalidOperationException(), _ => throw new InvalidOperationException(), statuses.Add );
        await DictionaryLookup.RunAsync( library, host, word, language, CancellationToken.None );
        return statuses;
    }

    // #653 and #440 (435f5b07). Removing an unavailable source cannot discard a later language assignment.
    private static async Task StaleRemoval( string folder )
    {
        var path = Path.Combine( folder, "missing.ifo" );
        var store = new MemorySourceStore
        {
            AcceptsWrites = true
        };
        LexicalDictionarySource saved = new( path, "en" );
        Assert.True( store.TryWrite( [ saved ] ) );
        var library = new LexicalDictionaryLibrary( store, tag => tag );
        var original = store.Current;
        Assert.True( !library.Remove( Path.Combine( folder, "unknown.ifo" ) )
            && ReferenceEquals( original, store.Current ), "Removing an absent dictionary rewrote the preferences" );
        var changed = saved with
        {
            Language = "sr"
        };
        var requests = 0;
        var statuses = await RunRemoval( library, "reč", "sr", Choose );
        Assert.True( requests == 2 && library.Sources.Single() == changed, "The old selection deleted the replacement source" );
        Assert.True( statuses.Count == 1 && statuses.Single() == DictionaryUiText.DictionaryLookupSourceChanged );
        return;
        Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
        {
            var selected = request.Dictionaries.Unavailable.Single().Source;
            if ( ++ requests == 1 )
            {
                Assert.True( selected == saved && store.TryWrite( [ changed ] ) );
                return Task.FromResult<DictionaryLookupChoice?>( new( DictionaryLookupAction.RemoveDictionary, request.Word, request.Language, selected.Path ) );
            }

            Assert.True( selected == changed, "The next dialog did not show the updated language" );
            return Task.FromResult<DictionaryLookupChoice?>( null );
        }
    }

    private static async Task LookupActions( string folder )
    {
        var path = WriteStarDict( folder, "words", [ ( "reč", [ .. "word"u8 ] ) ] );
        var library = new LexicalDictionaryLibrary( new MemorySourceStore
        {
            AcceptsWrites = true
        }, tag => tag );
        List<DictionaryLookupRequest> requests = [];
        List<string> statuses = [];
        List<Uri> opened = [];
        DictionaryLookupHost host = new( () => true, Choose, () => Task.FromResult<string?>( path ), Open, statuses.Add );
        await DictionaryLookup.RunAsync( library, host, "bank", "en", CancellationToken.None );
        Assert.True( requests is [ { Word: "bank", Language: "en", Dictionaries.Available.IsEmpty: true }, { Word: "reč", Language: "sr-Latn", Dictionaries.Available: [ { Info.Language: "sr-Latn" } ] }, { Word: "reč", Language: "sr-Latn" }, { Dictionaries.Available.IsEmpty: true } ] );
        Assert.True( library.Sources.IsEmpty && File.Exists( path ) );
        Assert.True( statuses.Count == 3 && opened is [ { Host: "sr.wiktionary.org", AbsolutePath: "/wiki/re%C4%8D" } ] );
        return;
        Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
        {
            requests.Add( request );
            return Task.FromResult<DictionaryLookupChoice?>( requests.Count switch
            {
                1 => new( DictionaryLookupAction.AddDictionary, "reč", "sr-Latn" ),
                2 => new( DictionaryLookupAction.OpenOnline, request.Word, request.Language ),
                3 => new( DictionaryLookupAction.RemoveDictionary, request.Word, request.Language, path ),
                _ => null
            } );
        }

        Task<bool> Open( Uri address )
        {
            Assert.Equal( 2, requests.Count );
            opened.Add( address );
            return Task.FromResult( true );
        }
    }

    // #653 and #440: use the visible word's original language for selections in either direction.
    // #440, #652 and #653: dictionary lookup must keep the source offset through markup, and only open for the active source.
    [ Fact( DisplayName = "Lookup resolves the selected word before its language and skips superseded work" ) ]
    public async Task SelectedWord()
    {
        const string source = "<p lang='en'>see <em lang='sr' title='a > b'>&#114;<i>e</i>č</em> here</p>";
        var start = source.IndexOf( "<em", StringComparison.Ordinal );
        var end = source.IndexOf( " here", StringComparison.Ordinal );
        var offset = source.IndexOf( '&' );
        var current = true;
        var library = new LexicalDictionaryLibrary( new MemorySourceStore(), tag => tag );
        List<DictionaryLookupRequest> requests = [];
        List<( int Anchor, int Active, string Source, CancellationToken Token )> resolved = [];
        DictionaryLookupHost host = new( () => current,
            request =>
        {
            requests.Add( request );
            return Task.FromResult<DictionaryLookupChoice?>( null );
        },
            () => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException() );
        await Lookup( end, start, token: TestContext.Current.CancellationToken );
        await Lookup( offset + 2, offset + 2, token: TestContext.Current.CancellationToken );
        await Lookup( start + 1, start + 3, token: TestContext.Current.CancellationToken );
        Assert.True( requests is [ { Word: "reč", Language: "sr" }, { Word: "reč", Language: "sr" }, { Word: "", Language: "en" } ] );
        Assert.Equal( [ ( offset, offset ), ( offset, offset ), ( start + 1, start + 3 ) ], resolved.Select( item => ( item.Anchor, item.Active ) ) );
        // A reloaded book invalidates the dialog even when the background language check finished successfully.
        await Lookup( start, end, replace: true, token: TestContext.Current.CancellationToken );
        await Lookup( start, end, token: TestContext.Current.CancellationToken );
        Assert.True( !current && requests.Count == 3 && resolved.Count == 4 );
        current = true;
        Assert.True( await Refuses<OperationCanceledException>( () => Lookup( start, end, token: new( canceled: true ) ) ) );
        Assert.True( requests.Count == 3 && resolved.Count == 4 );
        Assert.All( resolved, item =>
        {
            Assert.Equal( source, item.Source );
            Assert.Equal( TestContext.Current.CancellationToken, item.Token );
        } );
        return;
        Task Lookup( int anchor, int active, bool replace = false, CancellationToken token = default ) => DictionaryLookup.RunAtSelectionAsync( library,
            host,
            source,
            anchor,
            active,
            ( text, first, last, ct ) =>
        {
            resolved.Add( ( first, last, text, ct ) );
            current = !replace;
            return first == offset ? "sr" : "en";
        },
            token );
    }

    private static async Task SupersededImport( string folder )
    {
        var path = WriteStarDict( folder, "stale", [ ( "bank", [ .. "riverbank"u8 ] ) ] );
        var current = true;
        var library = new LexicalDictionaryLibrary( new MemorySourceStore
        {
            AcceptsWrites = true
        }, tag =>
        {
            current = false;
            return tag;
        } );
        List<string> statuses = [];
        DictionaryLookupHost host = new( () => current,
            request => Task.FromResult<DictionaryLookupChoice?>( new( DictionaryLookupAction.AddDictionary, request.Word, request.Language ) ),
            () => Task.FromResult<string?>( path ),
            _ => throw new InvalidOperationException( "Offline import requested a browser" ),
            statuses.Add );
        await DictionaryLookup.RunAsync( library, host, "bank", "en", CancellationToken.None );
        Assert.True( !current && library.Sources.IsEmpty && statuses.Count == 0 );
    }
}

using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
{
    // #653, #440: the dialog must not offer an online page for an empty query or crash while a pasted word is incomplete.
    private static Task InvalidWordLookup()
    {
        foreach ( var input in new[]
        {
            ".", "..", " — ", "\uD800", "a\uDC00"
        } )
        {
            Check( Find( [], input, "sr" ).Status == LexicalLookupStatus.NoWord );
            Check( OnlineLexicalLookup.Address( input, "sr" ) is null );
        }

        const string decomposed = " rec\u030C ";
        Check( Find( [], decomposed, "sr" ).Word == "reč" );
        Check( OnlineLexicalLookup.Address( decomposed, "sr-Latn" )?.AbsolutePath == "/wiki/re%C4%8D" );
        // MediaWiki Manual:Page_title counts UTF-8 bytes, independently of the length accepted by System.Uri.
        var stem = new string( 'ч', 127 );
        Check( OnlineLexicalLookup.Address( stem + "a", "sr" ) is not null );
        Check( OnlineLexicalLookup.Address( stem + "ч", "sr" ) is null );
        Check( Find( [], stem + "ч", "sr" ).Status == LexicalLookupStatus.NoDictionary );
        Check( OnlineLexicalLookup.Address( new string( 'a', 70_000 ), "en" ) is null );
        return Task.CompletedTask;
    }

    private static async Task<IReadOnlyList<string>> RunRemoval( LexicalDictionaryLibrary library, string word, string language,
        Func<DictionaryLookupRequest, Task<DictionaryLookupChoice?>> choose )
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
        Check( store.TryWrite( [ saved ] ) );
        var library = new LexicalDictionaryLibrary( store, tag => tag );
        var original = store.Current;
        Check( !library.Remove( Path.Combine( folder, "unknown.ifo" ) ) && ReferenceEquals( original, store.Current ),
            "Removing an absent dictionary rewrote the preferences" );

        var changed = saved with
        {
            Language = "sr"
        };
        var requests = 0;
        var statuses = await RunRemoval( library, "reč", "sr", Choose );
        Check( requests == 2 && library.Sources.Single() == changed, "The old selection deleted the replacement source" );
        Check( statuses.Count == 1 && statuses.Single() == DictionaryUiText.DictionaryLookupSourceChanged );
        return;

        Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
        {
            var selected = request.Dictionaries.Unavailable.Single().Source;
            if ( ++ requests == 1 )
            {
                Check( selected == saved && store.TryWrite( [ changed ] ) );
                return Task.FromResult<DictionaryLookupChoice?>( new( DictionaryLookupAction.RemoveDictionary, request.Word, request.Language, selected.Path ) );
            }
            Check( selected == changed, "The next dialog did not show the updated language" );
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

        Check( requests is [ { Word: "bank", Language: "en", Dictionaries.Available.IsEmpty: true },
        { Word: "reč", Language: "sr-Latn", Dictionaries.Available: [ { Info.Language: "sr-Latn" } ] },
        { Word: "reč", Language: "sr-Latn" }, { Dictionaries.Available.IsEmpty: true } ] );
        Check( library.Sources.IsEmpty && File.Exists( path ) );
        Check( statuses.Count == 3 && opened is [ { Host: "sr.wiktionary.org", AbsolutePath: "/wiki/re%C4%8D" } ] );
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
            Check( requests.Count == 2 );
            opened.Add( address );
            return Task.FromResult( true );
        }
    }

    // #440, #652 and #653: dictionary lookup must keep the source offset through markup, and only open for the active source.
    private static async Task SelectedWord()
    {
        const string source = "<p lang='en'>see <em lang='sr' title='a > b'>&#114;<i>e</i>č</em> here</p>";
        var start = source.IndexOf( "<em", StringComparison.Ordinal );
        var end = source.IndexOf( " here", StringComparison.Ordinal );
        var offset = source.IndexOf( '&' );
        var current = true;
        var library = new LexicalDictionaryLibrary( new MemorySourceStore(), tag => tag );
        List<DictionaryLookupRequest> requests = [];
        List<( int Anchor, int Active )> resolved = [];
        DictionaryLookupHost host = new( () => current,
            request =>
        {
            requests.Add( request );
            return Task.FromResult<DictionaryLookupChoice?>( null );
        },
            () => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException() );

        await Lookup( end, start );
        await Lookup( offset + 2, offset + 2 );
        await Lookup( start + 1, start + 3 );
        Check( requests is [ { Word: "reč", Language: "sr" }, { Word: "reč", Language: "sr" }, { Word: "", Language: "en" } ] );
        Check( resolved.SequenceEqual( [ ( offset, offset ), ( offset, offset ), ( start + 1, start + 3 ) ] ) );

        // A reloaded book invalidates the dialog even when the background language check finished successfully.
        await Lookup( start, end, replace: true );
        await Lookup( start, end );
        Check( !current && requests.Count == 3 && resolved.Count == 4 );

        current = true;
        Check( await Refuses<OperationCanceledException>( () => Lookup( start, end, token: new( canceled: true ) ) ) );
        Check( requests.Count == 3 && resolved.Count == 4 );
        return;

        Task Lookup( int anchor, int active, bool replace = false, CancellationToken token = default ) =>
            DictionaryLookup.RunAtSelectionAsync( library,
                host,
                source,
                anchor,
                active,
                ( text, first, last, ct ) =>
            {
                Check( text == source && ct == token );
                resolved.Add( ( first, last ) );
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
        Check( !current && library.Sources.IsEmpty && statuses.Count == 0 );
    }
}

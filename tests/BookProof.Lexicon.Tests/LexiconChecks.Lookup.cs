namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
{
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

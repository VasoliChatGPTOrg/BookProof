using System.Collections.Immutable;
using System.Text.Json;
using Vipl.BookProof.Lexicon.Localization;
using Xunit;

namespace Vipl.BookProof.Lexicon.Tests;

public sealed partial class LexiconChecks
{
    // #653 and #440: read the desktop's original JSON without losing missing entries or loading aliases twice.
    private static Task SavedSources( string folder )
    {
        const string legacy = """
            [null,{"Path":" ","Language":null},{"Path":"missing.ifo","Language":null},{"Path":"missing.ifo","Language":"en"}]
            """;
        var type = DictionaryPreferenceJson.Default.LexicalDictionarySourceArray;
        var saved = JsonSerializer.Deserialize( legacy, type )!;
        var kept = LexicalDictionaryLibrary.NormalizeSources( saved );
        Assert.True( DictionaryPreferenceJson.SettingsFile == "lexical-dictionaries.json" );
        Assert.True( JsonSerializer.Serialize( kept, type ) == """[{"Path":"missing.ifo","Language":null}]""" );
        var first = new LexicalDictionarySource( Path.Combine( folder, ".", "one.ifo" ), "en" );
        var alias = new LexicalDictionarySource( Path.Combine( folder, "one.ifo" ), "de" );
        var differentCase = new LexicalDictionarySource( Path.Combine( folder, "ONE.ifo" ), "sr" );
        var sources = LexicalDictionaryLibrary.NormalizeSources( [ first, .. kept, alias, differentCase ] );
        Assert.True( sources.Length == ( OperatingSystem.IsWindows() ? 2 : 3 ) );
        Assert.True( sources[ 0 ] == first && sources[ 1 ] == kept[ 0 ] );
        if ( !OperatingSystem.IsWindows() )
        {
            Assert.True( sources[ 2 ] == differentCase );
        }

        return Task.CompletedTask;
    }

    // #440 and #653. A second window can change the saved list after the first loaded it.
    // Removal applies only to the displayed path and language, preserving unrelated additions.
    private static async Task SharedLibrary( string folder )
    {
        var path = WriteStarDict( folder, "shared", [ ( "reč", [ .. "word"u8 ] ) ] );
        LexicalDictionarySource english = new( Path.Combine( folder, "first.ifo" ), "en" );
        LexicalDictionarySource other = new( Path.Combine( folder, "second.ifo" ), "sr" );
        var store = new SharedSources( english );
        var library = new LexicalDictionaryLibrary( store, tag => tag );
        store.Latest = [ english, other ];
        Assert.True( library.Remove( english.Path ) && library.Sources.SequenceEqual( [ other ] ) );
        var changed = other with
        {
            Language = "de"
        };
        store.Latest = [ changed ];
        Assert.True( !library.Remove( other.Path ) && library.Sources.SequenceEqual( [ changed ] ) );
        Assert.True( store.Writes == 1 );
        store.Latest = [ changed, english ];
        Assert.True( await library.AddAsync( path, "sr", CancellationToken.None ) is not null );
        Assert.True( library.Sources.SequenceEqual( [ changed, english, new( path, "sr" ) ] ) );
        Assert.True( store.Writes == 2 );
    }

    // #653, #440. Extend the shared preferences cases from 2c394284 to imports of the same path.
    private static async Task ConcurrentImport( string folder )
    {
        var path = WriteStarDict( folder, "import", [ ( "reč", [ .. "word"u8 ] ) ] );
        LexicalDictionarySource original = new( path, "en" );
        LexicalDictionarySource changed = new( path, "de" );
        await Import( [ original ], [ changed ] );
        await Import( [ original ], [] );
        await Import( [], [ changed ] );
        return;
        async Task Import( LexicalDictionarySource[] displayed, LexicalDictionarySource[] latest )
        {
            var store = new SharedSources( displayed );
            var library = new LexicalDictionaryLibrary( store, tag => tag );
            List<string> statuses = [];
            List<DictionaryLookupRequest> requests = [];
            DictionaryLookupHost host = new( () => true, Choose, Pick, _ => throw new InvalidOperationException(), statuses.Add );
            await DictionaryLookup.RunAsync( library, host, "reč", "sr", CancellationToken.None );
            Assert.True( store.Writes == 0 && library.Sources.SequenceEqual( latest ), "A stale import overwrote a concurrent edit" );
            Assert.True( statuses.Single() == DictionaryUiText.DictionaryLookupSourceChanged );
            Assert.True( requests.Count == 2 && requests.All( request => request is { Word: "reč", Language: "sr" } ) );
            Assert.True( requests.Last().Dictionaries.Available.Select( item => item.Info.Language ).SequenceEqual( latest.Select( source => source.Language ) ) );
            return;
            Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
            {
                requests.Add( request );
                return Task.FromResult<DictionaryLookupChoice?>( requests.Count == 1 ? new( DictionaryLookupAction.AddDictionary, request.Word, request.Language ) : null );
            }

            Task<string?> Pick()
            {
                store.Latest = latest;
                // A second operation can refresh the same store before the picker returns.
                if ( displayed.Length == 0 )
                {
                    Assert.True( !store.TryUpdate( _ => null ) );
                }

                return Task.FromResult<string?>( Path.Combine( folder, ".", "import.ifo" ) );
            }
        }
    }

    private sealed class DelayedProvider : ILexicalDictionaryProvider
    {
        internal TaskCompletionSource<ILexicalDictionary> First { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        internal int Reads { get; private set; }

        public ImmutableArray<string> FilePatterns => [ "*.ifo", "*.test" ];

        public async Task<ILexicalDictionary> LoadAsync( string path, string? language, CancellationToken cancellationToken ) => ++ Reads == 1 ? await First.Task : await ReadDictionaryAsync( path, language, cancellationToken );
    }

    // #653, #440 and 54cf084b. Hold an old compressed article in memory so a later read of
    // the same file can only show the new definition if the old cache entry lost ownership.
    private static async Task LateDictionaryRead( string folder )
    {
        var path = WriteStarDict( folder, "reload", [ ( "bank", [ .. "old"u8 ] ) ], compressed: true );
        var original = await ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
        var store = new SharedSources( new LexicalDictionarySource( path, "en" ) );
        var provider = new DelayedProvider();
        var library = new LexicalDictionaryLibrary( store, provider );
        Assert.True( library.FilePatterns is [ "*.ifo", "*.test" ] );
        var pending = library.LoadAsync( CancellationToken.None );
        Assert.True( !pending.IsCompleted && provider.Reads == 1 );
        WriteStarDict( folder, "reload", [ ( "bank", [ .. "new"u8 ] ) ], compressed: true );
        Assert.True( await library.AddAsync( path, "en", CancellationToken.None ) is not null );
        provider.First.SetResult( original );
        var opened = await pending;
        var warm = await library.LoadAsync( CancellationToken.None );
        Assert.True( warm.Available.Single().Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Text: "new" } ] } ], "The delayed read replaced the newly imported dictionary in the cache" );
        Assert.True( provider.Reads == 2 && ReferenceEquals( opened.Available.Single(), warm.Available.Single() ) );
        provider = new();
        library = new( store, provider );
        pending = library.LoadAsync( CancellationToken.None );
        Assert.True( library.Remove( path ) );
        provider.First.SetException( new IOException( "retired dictionary" ) );
        Assert.True( await pending is { Available.IsEmpty: true, Unavailable.IsEmpty: true } );
        Assert.True( store.Writes == 2 && library.Sources.IsEmpty && File.Exists( path ) );
    }

    private static async Task Reimport( LexicalDictionaryLibrary library, string folder, string name, string word, byte[] article )
    {
        var path = WriteStarDict( folder, name, [ ( word, article ) ] );
        Assert.True( await library.AddAsync( path, "en", CancellationToken.None ) is not null );
    }

    // #653 and #440 (08b08fcf, 54cf084b). Two imports can return different articles under the same assignment.
    private static async Task ConcurrentReimport( string folder )
    {
        var path = WriteStarDict( folder, "replace", [ ( "bank", [ .. "first"u8 ] ) ] );
        var stale = await ReadDictionaryAsync( path, "en", cancellationToken: TestContext.Current.CancellationToken );
        var provider = new DelayedProvider();
        var store = new SharedSources( new LexicalDictionarySource( path, "en" ) );
        var library = new LexicalDictionaryLibrary( store, provider );
        var delayed = library.AddAsync( Path.Combine( folder, ".", "replace.ifo" ), "en", CancellationToken.None );
        Assert.True( provider.Reads == 1 && !delayed.IsCompleted );
        await Reimport( library, folder, "replace", "bank", [ .. "second"u8 ] );
        provider.First.SetResult( stale );
        Assert.True( await delayed is null && store.Writes == 1, "The older import overwrote a newer copy of the same dictionary" );
        var loaded = await library.LoadAsync( CancellationToken.None );
        Assert.True( loaded.Available.Single().Find( "bank", cancellationToken: TestContext.Current.CancellationToken ) is [ { Entry.Parts: [ { Text: "second" } ] } ] );
        Assert.True( provider.Reads == 2 );
    }

    // #653 and #440 (2c394284, 08b08fcf). Only the reimported path loses its old dialog choices.
    private static async Task ReplacedChoice( string folder )
    {
        var path = WriteStarDict( folder, "selected", [ ( "book", [ .. "old"u8 ] ) ] );
        var other = WriteStarDict( folder, "other", [ ( "book", [ .. "other"u8 ] ) ] );
        var store = new SharedSources( new LexicalDictionarySource( path, "en" ), new LexicalDictionarySource( other, "en" ) );
        var library = new LexicalDictionaryLibrary( store, tag => tag );
        var requests = 0;
        var statuses = await RunRemoval( library, "book", "en", Choose );
        Assert.True( requests == 3 && store.Writes == 3 );
        Assert.True( statuses.Count == 2 && statuses[ 0 ] == DictionaryUiText.DictionaryLookupSourceChanged );
        Assert.True( library.Sources.Single().Path == path && File.Exists( other ) );
        return;
        async Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
        {
            if ( ++ requests == 3 )
                return null;
            Assert.True( requests < 3 && request.Dictionaries.Available.Length == 2, "Removing a stale selection discarded the new dictionary" );
            await Reimport( library, folder, "selected", "book", [ .. "fresh"u8 ] );
            return new( DictionaryLookupAction.RemoveDictionary, request.Word, request.Language, requests == 1 ? path : other );
        }
    }

    private sealed class SharedSources( params LexicalDictionarySource[] initial ) : ILexicalDictionarySourceStore
    {
        public IReadOnlyList<LexicalDictionarySource> Current { get; private set; } = initial;
        internal LexicalDictionarySource[] Latest { get; set; } = initial;
        internal int Writes { get; private set; }

        public bool TryWrite( LexicalDictionarySource[] sources )
        {
            Writes ++;
            Latest = sources;
            Current = sources;
            return true;
        }

        public bool TryUpdate( Func<IReadOnlyList<LexicalDictionarySource>, LexicalDictionarySource[]?> change )
        {
            Current = Latest;
            return change( Current ) is { } updated && TryWrite( updated );
        }
    }
}

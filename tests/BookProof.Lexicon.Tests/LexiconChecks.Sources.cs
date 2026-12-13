using System.Text.Json;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon.Tests;

internal static partial class LexiconChecks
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
        Check( DictionaryPreferenceJson.SettingsFile == "lexical-dictionaries.json" );
        Check( JsonSerializer.Serialize( kept, type ) == """[{"Path":"missing.ifo","Language":null}]""" );

        var first = new LexicalDictionarySource( Path.Combine( folder, ".", "one.ifo" ), "en" );
        var alias = new LexicalDictionarySource( Path.Combine( folder, "one.ifo" ), "de" );
        var differentCase = new LexicalDictionarySource( Path.Combine( folder, "ONE.ifo" ), "sr" );
        var sources = LexicalDictionaryLibrary.NormalizeSources( [ first, .. kept, alias, differentCase ] );
        Check( sources.Length == ( OperatingSystem.IsWindows() ? 2 : 3 ) );
        Check( sources[ 0 ] == first && sources[ 1 ] == kept[ 0 ] );
        if ( !OperatingSystem.IsWindows() )
        {
            Check( sources[ 2 ] == differentCase );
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
        Check( library.Remove( english.Path ) && library.Sources.SequenceEqual( [ other ] ) );

        var changed = other with
        {
            Language = "de"
        };
        store.Latest = [ changed ];
        Check( !library.Remove( other.Path ) && library.Sources.SequenceEqual( [ changed ] ) );
        Check( store.Writes == 1 );

        store.Latest = [ changed, english ];
        Check( await library.AddAsync( path, "sr", CancellationToken.None ) is not null );
        Check( library.Sources.SequenceEqual( [ changed, english, new( path, "sr" ) ] ) );
        Check( store.Writes == 2 );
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

            Check( store.Writes == 0 && library.Sources.SequenceEqual( latest ), "A stale import overwrote a concurrent edit" );
            Check( statuses.Single() == DictionaryUiText.DictionaryLookupSourceChanged );
            Check( requests.Count == 2 && requests.All( request => request is { Word: "reč", Language: "sr" } ) );
            Check( requests.Last().Dictionaries.Available.Select( item => item.Info.Language ).SequenceEqual( latest.Select( source => source.Language ) ) );
            return;

            Task<DictionaryLookupChoice?> Choose( DictionaryLookupRequest request )
            {
                requests.Add( request );
                return Task.FromResult<DictionaryLookupChoice?>( requests.Count == 1
                    ? new( DictionaryLookupAction.AddDictionary, request.Word, request.Language )
                    : null );
            }

            Task<string?> Pick()
            {
                store.Latest = latest;
                // A second operation can refresh the same store before the picker returns.
                if ( displayed.Length == 0 )
                {
                    Check( !store.TryUpdate( _ => null ) );
                }
                return Task.FromResult<string?>( Path.Combine( folder, ".", "import.ifo" ) );
            }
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

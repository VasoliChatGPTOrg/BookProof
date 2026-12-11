using System.Text.Json.Serialization;
using Vipl.BookProof.Lexicon;

namespace Vipl.BookProof.App.Lexicon;

/// <summary>An imported dictionary: the information file it is read from and the language assigned to its headwords.</summary>
internal sealed record LexicalDictionarySource( string Path, string? Language );

[ JsonSerializable( typeof( LexicalDictionarySource[] ) ) ]
internal sealed partial class DictionaryPreferenceJson : JsonSerializerContext;

/// <summary>The dictionaries that could be read and, for each one that could not, why.</summary>
internal sealed record LexicalDictionaries( ImmutableArray<ILexicalDictionary> Available, ImmutableArray<( LexicalDictionarySource Source, string Reason )> Unavailable );

/// <summary>
/// The reader's imported lexical dictionaries (#440). Only the place and language of each dictionary are saved; the
/// dictionary files stay where the user keeps them and are only read. A dictionary is read once and kept while the
/// application runs. Members are called on the UI thread.
/// </summary>
internal sealed class LexicalDictionaryLibrary( string path )
{
    internal const string SettingsFileName = "lexical-dictionaries.json";

    private readonly PreferenceStore<LexicalDictionarySource[]> _store = new( path, [], DictionaryPreferenceJson.Default.LexicalDictionarySourceArray, normalize: Distinct );
    private readonly Dictionary<LexicalDictionarySource, ILexicalDictionary> _loaded = [];

    internal string SettingsPath => _store.FilePath;

    internal ImmutableArray<LexicalDictionarySource> Sources => [ .. _store.Current ];

    /// <summary>
    /// Reads the dictionary to make sure it can be used and then remembers it, replacing an earlier entry for the same
    /// file. Returns null when the list could not be saved; the dictionary is then not remembered.
    /// </summary>
    internal async Task<LexicalDictionaryInfo?> AddAsync( string infoPath, string? language, CancellationToken cancellationToken )
    {
        var dictionary = await StarDictDictionary.LoadAsync( infoPath, language, LanguageTag.Normalize, cancellationToken );
        var source = new LexicalDictionarySource( infoPath, dictionary.Info.Language );
        if ( !_store.TryWrite( [ .. _store.Current.Where( kept => kept.Path != infoPath ), source ] ) )
            return null;
        Forget( infoPath );
        _loaded[ source ] = dictionary;
        return dictionary.Info;
    }

    /// <summary>Forgets the dictionary read from <paramref name="infoPath"/>; its files are not touched.</summary>
    internal bool Remove( string infoPath )
    {
        if ( !_store.TryWrite( [ .. _store.Current.Where( kept => kept.Path != infoPath ) ] ) )
            return false;
        Forget( infoPath );
        return true;
    }

    /// <summary>Every remembered dictionary, read now if it was not yet; one that cannot be read is listed with its reason.</summary>
    internal async Task<LexicalDictionaries> LoadAsync( CancellationToken cancellationToken )
    {
        var available = ImmutableArray.CreateBuilder<ILexicalDictionary>();
        var unavailable = ImmutableArray.CreateBuilder<( LexicalDictionarySource, string )>();
        foreach ( var source in _store.Current )
        {
            try
            {
                if ( !_loaded.TryGetValue( source, out var dictionary ) )
                {
                    _loaded[ source ] = dictionary = await StarDictDictionary.LoadAsync( source.Path, source.Language, LanguageTag.Normalize, cancellationToken );
                }

                available.Add( dictionary );
            }
            catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
            {
                unavailable.Add( ( source, error.Message ) );
            }
        }

        return new( available.ToImmutable(), unavailable.ToImmutable() );
    }

    private void Forget( string infoPath )
    {
        foreach ( var source in _loaded.Keys.Where( source => source.Path == infoPath ).ToArray() )
        {
            _loaded.Remove( source );
        }
    }

    private static LexicalDictionarySource[] Distinct( LexicalDictionarySource[] sources ) => [ .. sources
        .Where( source => !string.IsNullOrWhiteSpace( source.Path ) )
        .DistinctBy( source => source.Path, StringComparer.Ordinal ) ];
}

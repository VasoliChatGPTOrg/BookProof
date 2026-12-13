using System.Collections.Immutable;

namespace Vipl.BookProof.Lexicon;

/// <summary>An imported dictionary: the information file it is read from and the language assigned to its headwords.</summary>
public sealed record LexicalDictionarySource( string Path, string? Language );

/// <summary>The workspace's saved dictionary sources. A refused write leaves the current snapshot intact.</summary>
public interface ILexicalDictionarySourceStore
{
    IReadOnlyList<LexicalDictionarySource> Current { get; }

    bool TryWrite( LexicalDictionarySource[] sources );

    /// <summary>
    /// Apply an edit to the latest list. A null result refuses the edit without a write. Shared
    /// stores must reload and apply it under the same lock. The default serves a single owner.
    /// </summary>
    bool TryUpdate( Func<IReadOnlyList<LexicalDictionarySource>, LexicalDictionarySource[]?> change ) =>
        change( Current ) is { } updated && TryWrite( updated );
}

/// <summary>The dictionaries that could be read and, for each one that could not, why.</summary>
public sealed record LexicalDictionaries( ImmutableArray<ILexicalDictionary> Available, ImmutableArray<( LexicalDictionarySource Source, string Reason )> Unavailable )
{
    // Keep the original language assignment even when a provider normalizes the displayed language tag.
    internal ImmutableArray<LexicalDictionarySource> Sources { get; init; } = [];
}

internal enum DictionaryRemoval
{
    Removed, SourceChanged, NotSaved
}

/// <summary>
/// The reader's imported lexical dictionaries (#440). Only the place and language of each dictionary are saved; the
/// dictionary files stay where the user keeps them and are only read. A dictionary is read once and kept while the
/// application runs. The workspace serializes calls to its library.
/// </summary>
public sealed class LexicalDictionaryLibrary( ILexicalDictionarySourceStore store, Func<string, string> normalizeLanguage )
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly Dictionary<LexicalDictionarySource, ILexicalDictionary> _loaded = [];

    public ImmutableArray<LexicalDictionarySource> Sources => [ .. store.Current ];

    /// <summary>
    /// Reads the dictionary to make sure it can be used and then remembers it, replacing an earlier entry for the same
    /// file. Returns null when the list could not be saved; the dictionary is then not remembered.
    /// </summary>
    public Task<LexicalDictionaryInfo?> AddAsync( string infoPath, string? language, CancellationToken cancellationToken ) =>
        AddAsync( infoPath, language, () => true, cancellationToken );

    internal async Task<LexicalDictionaryInfo?> AddAsync( string infoPath, string? language, Func<bool> isCurrent, CancellationToken cancellationToken )
    {
        var dictionary = await StarDictDictionary.LoadAsync( infoPath, language, normalizeLanguage, cancellationToken );
        cancellationToken.ThrowIfCancellationRequested();
        // The source can change while the index is being read, even with the same window open.
        if ( !isCurrent() )
            return null;
        var path = PathKey( infoPath );
        var source = new LexicalDictionarySource( path, dictionary.Info.Language );
        if ( !store.TryUpdate( current => [ .. current.Where( kept => !PathComparer.Equals( PathKey( kept.Path ), path ) ), source ] ) )
            return null;
        Forget( path );
        _loaded[ source ] = dictionary;
        return dictionary.Info;
    }

    /// <summary>Forgets the dictionary read from <paramref name="infoPath"/>; its files are not touched.</summary>
    public bool Remove( string infoPath ) => Remove( infoPath, null ) == DictionaryRemoval.Removed;

    /// <summary>Remove only the source the reader saw. Retain unrelated additions made while the dialog was open.</summary>
    internal DictionaryRemoval Remove( string? infoPath, LexicalDictionaries? displayed )
    {
        if ( infoPath is null )
            return DictionaryRemoval.SourceChanged;
        var path = PathKey( infoPath );
        var sources = displayed?.Sources ?? Sources;
        var selected = sources.FirstOrDefault( source => PathComparer.Equals( PathKey( source.Path ), path ) );
        if ( selected is null )
            return DictionaryRemoval.SourceChanged;
        var refusal = DictionaryRemoval.NotSaved;
        if ( !store.TryUpdate( RemoveSelected ) )
            return refusal;
        Forget( path );
        return DictionaryRemoval.Removed;

        LexicalDictionarySource[]? RemoveSelected( IReadOnlyList<LexicalDictionarySource> latest )
        {
            if ( latest.Contains( selected ) )
                return [ .. latest.Where( source => source != selected ) ];
            refusal = DictionaryRemoval.SourceChanged;
            return null;
        }
    }

    /// <summary>Every remembered dictionary, read now if it was not yet; one that cannot be read is listed with its reason.</summary>
    public async Task<LexicalDictionaries> LoadAsync( CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var available = ImmutableArray.CreateBuilder<ILexicalDictionary>();
        var unavailable = ImmutableArray.CreateBuilder<( LexicalDictionarySource, string )>();
        var sources = Sources;
        foreach ( var source in sources )
        {
            try
            {
                if ( !_loaded.TryGetValue( source, out var dictionary ) )
                {
                    _loaded[ source ] = dictionary = await StarDictDictionary.LoadAsync( source.Path, source.Language, normalizeLanguage, cancellationToken );
                }

                available.Add( dictionary );
            }
            catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
            {
                unavailable.Add( ( source, error.Message ) );
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new( available.ToImmutable(), unavailable.ToImmutable() )
        {
            Sources = sources
        };
    }

    private void Forget( string path )
    {
        foreach ( var source in _loaded.Keys.Where( source => PathComparer.Equals( PathKey( source.Path ), path ) ).ToArray() )
        {
            _loaded.Remove( source );
        }
    }

    /// <summary>Keep the first saved language for each dictionary, using the same path identity as import and removal.</summary>
    public static LexicalDictionarySource[] NormalizeSources( LexicalDictionarySource?[] sources ) => [ .. sources
        .OfType<LexicalDictionarySource>()
        .Where( source => !string.IsNullOrWhiteSpace( source.Path ) )
        .DistinctBy( source => PathKey( source.Path ), PathComparer ) ];

    /// <summary>Normalizes absolute aliases while leaving unavailable legacy paths removable as saved.</summary>
    private static string PathKey( string path )
    {
        if ( !Path.IsPathFullyQualified( path ) )
            return path;
        try
        {
            return Path.GetFullPath( path );
        }
        catch ( Exception error ) when ( error is ArgumentException or NotSupportedException or IOException )
        {
            return path;
        }
    }
}

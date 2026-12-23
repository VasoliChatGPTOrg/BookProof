using Vipl.BookProof.BookModel.Localization;
using System.Collections.Immutable;

namespace Vipl.BookProof.Lexicon;

/// <summary>An imported dictionary: the information file it is read from and the language assigned to its headwords.</summary>
public sealed record LexicalDictionarySource( string Path, string? Language );

/// <summary>The file choices and reader for an offline dictionary format.</summary>
public interface ILexicalDictionaryProvider
{
    ImmutableArray<string> FilePatterns { get; }

    Task<ILexicalDictionary> LoadAsync( string path, string? language, CancellationToken cancellationToken );
}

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

internal readonly record struct DictionaryAssignments( ImmutableArray<LexicalDictionarySource> Sources, long Revision );

/// <summary>The dictionaries that could be read and, for each one that could not, why.</summary>
public sealed record LexicalDictionaries( ImmutableArray<ILexicalDictionary> Available, ImmutableArray<( LexicalDictionarySource Source, string Reason )> Unavailable )
{
    // Keep the original language assignment even when a provider normalizes the displayed language tag.
    internal DictionaryAssignments Assignments { get; init; } = new( [], 0 );
}

internal enum DictionaryEdit
{
    Saved, SourceChanged, NotSaved
}

/// <summary>
/// The reader's imported lexical dictionaries (#440). Only the place and language of each dictionary are saved; the
/// dictionary files stay where the user keeps them and are only read. A dictionary is read once and kept while the
/// application runs. The workspace serializes calls to its library.
/// </summary>
public sealed class LexicalDictionaryLibrary( ILexicalDictionarySourceStore store, ILexicalDictionaryProvider provider )
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly Dictionary<LexicalDictionarySource, ( ILexicalDictionary Dictionary, long ImportedAt )> _loaded = [];
    private long _sourceRevision;

    public LexicalDictionaryLibrary( ILexicalDictionarySourceStore store, Func<string, string> normalizeLanguage )
        : this( store, new StarDictProvider( normalizeLanguage ) )
    {
    }

    public ImmutableArray<string> FilePatterns => provider.FilePatterns;

    public ImmutableArray<LexicalDictionarySource> Sources => [ .. store.Current ];

    private DictionaryAssignments Assignments => new( Sources, _sourceRevision );

    /// <summary>
    /// Reads the dictionary to make sure it can be used and then remembers it, replacing an earlier entry for the same
    /// file. Returns null when the assignment changed during import or the list could not be saved.
    /// </summary>
    public async Task<LexicalDictionaryInfo?> AddAsync( string infoPath, string? language, CancellationToken cancellationToken )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ( result, info ) = await AddAsync( infoPath, language, Assignments, () => true, cancellationToken );
        return result == DictionaryEdit.Saved ? info : null;
    }

    internal async Task<( DictionaryEdit Result, LexicalDictionaryInfo Info )> AddAsync( string infoPath, string? language,
        DictionaryAssignments displayed, Func<bool> isCurrent, CancellationToken cancellationToken )
    {
        var dictionary = await provider.LoadAsync( infoPath, language, cancellationToken );
        cancellationToken.ThrowIfCancellationRequested();
        // The source can change while the index is being read, even with the same window open.
        if ( !isCurrent() )
            return ( DictionaryEdit.NotSaved, dictionary.Info );
        var path = PathKey( infoPath );
        var source = new LexicalDictionarySource( path, dictionary.Info.Language );
        var result = Edit( path, displayed, source );
        if ( result == DictionaryEdit.Saved )
        {
            _loaded[ source ] = ( dictionary, _sourceRevision );
        }
        return ( result, dictionary.Info );
    }

    /// <summary>Forgets the dictionary read from <paramref name="infoPath"/>; its files are not touched.</summary>
    public bool Remove( string infoPath ) => Remove( infoPath, null ) == DictionaryEdit.Saved;

    /// <summary>Remove only the source the reader saw. Retain unrelated additions made while the dialog was open.</summary>
    internal DictionaryEdit Remove( string? infoPath, LexicalDictionaries? displayed ) =>
        infoPath is null ? DictionaryEdit.SourceChanged : Edit( PathKey( infoPath ), displayed?.Assignments ?? Assignments, null );

    // Compare the chosen path under the store's edit lock. An absent path is part of the snapshot too.
    private DictionaryEdit Edit( string path, DictionaryAssignments displayed, LexicalDictionarySource? replacement )
    {
        var selected = displayed.Sources.FirstOrDefault( Matches );
        // A new edition can replace the articles without changing the saved path or language.
        if ( selected is not null && _loaded.TryGetValue( selected, out var cached ) && cached.ImportedAt > displayed.Revision )
            return DictionaryEdit.SourceChanged;
        if ( selected is null && replacement is null )
            return DictionaryEdit.SourceChanged;
        var refusal = DictionaryEdit.NotSaved;
        if ( !store.TryUpdate( Apply ) )
            return refusal;
        // Re-importing a changed file can keep exactly the same path and language.
        _sourceRevision ++;
        Forget( path );
        return DictionaryEdit.Saved;

        bool Matches( LexicalDictionarySource source ) => PathComparer.Equals( PathKey( source.Path ), path );

        LexicalDictionarySource[]? Apply( IReadOnlyList<LexicalDictionarySource> latest )
        {
            if ( latest.FirstOrDefault( Matches ) != selected )
            {
                refusal = DictionaryEdit.SourceChanged;
                return null;
            }
            var kept = latest.Where( source => !Matches( source ) );
            return replacement is null ? [ .. kept ] : [ .. kept, replacement ];
        }
    }

    /// <summary>Every remembered dictionary, read now if it was not yet; one that cannot be read is listed with its reason.</summary>
    public async Task<LexicalDictionaries> LoadAsync( CancellationToken cancellationToken )
    {
        while ( true )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = await ReadSnapshotAsync( Assignments, cancellationToken );
            if ( snapshot is not null )
                return snapshot;
        }
    }

    private async Task<LexicalDictionaries?> ReadSnapshotAsync( DictionaryAssignments assignments, CancellationToken cancellationToken )
    {
        var available = ImmutableArray.CreateBuilder<ILexicalDictionary>();
        var unavailable = ImmutableArray.CreateBuilder<( LexicalDictionarySource, string )>();
        foreach ( var source in assignments.Sources )
        {
            try
            {
                if ( !_loaded.TryGetValue( source, out var cached ) )
                {
                    var dictionary = await provider.LoadAsync( source.Path, source.Language, cancellationToken );
                    cancellationToken.ThrowIfCancellationRequested();
                    if ( assignments.Revision != _sourceRevision )
                        return null;
                    // A cold read does not supersede any pending edit.
                    cached = ( dictionary, 0 );
                    _loaded[ source ] = cached;
                }

                available.Add( cached.Dictionary );
            }
            catch ( Exception error ) when ( error is IOException or InvalidDataException or UnauthorizedAccessException )
            {
                if ( assignments.Revision != _sourceRevision )
                    return null;
                unavailable.Add( ( source, FailureReason.Of( error ) ) );
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new( available.ToImmutable(), unavailable.ToImmutable() )
        {
            Assignments = assignments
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

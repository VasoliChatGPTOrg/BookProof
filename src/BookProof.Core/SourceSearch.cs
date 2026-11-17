namespace BookProof.Core;

public sealed record SourceSearchInput( BookSide Side, string Path, string Source, bool ReadOnly )
{
    public bool RequireXhtml
    {
        get; init;
    }
}
public sealed record SourceSearchMatch( SourceSearchInput Document, int Offset, int Length, int Line, int Column, string Excerpt )
{
    public DocumentSelection? Selection
    {
        get; init;
    }
    public IReadOnlyList<SourceTextRange>? TextRanges
    {
        get; init;
    }
    public bool UsesRegex
    {
        get; init;
    }
}
public sealed record SourceTextRange( int Offset, int Length );
public sealed record SourceSearchResult( IReadOnlyList<SourceSearchMatch> Matches, bool Truncated )
{
    public int Unmapped
    {
        get; init;
    }
    public IReadOnlyList<string> SkippedResources
    {
        get; init;
    } = [ ];
}

public static partial class SourceSearch
{
    public static SourceSearchResult Find( IReadOnlyList<SourceSearchInput> documents, string query, int limit = 1000, CancellationToken ct = default, SourceSearchOptions? options = null )
    {
        if ( limit < 1 )
        {
            throw new ArgumentOutOfRangeException( nameof( limit ) );
        }

        var matches = new List<SourceSearchMatch>( );
        if ( query.Length == 0 )
            return new( matches, false );
        var settings = options ?? new( );
        var pattern = SearchPattern( query, settings );
        foreach ( var document in documents )
        {
            ct.ThrowIfCancellationRequested( );
            var source = document.Source;
            var starts = SourceText.LineStarts( source, ct );
            foreach ( var ( offset, length ) in SearchMatches( source, query, settings, pattern, ct ) )
            {
                if ( matches.Count == limit )
                    return new( matches, true );
                var line = Array.BinarySearch( starts, offset );
                if ( line < 0 )
                {
                    line = ~ line - 1;
                }

                var excerptStart = Math.Max( 0, offset - 30 );
                var excerptLength = Math.Min( source.Length - excerptStart, 100 );
                var excerpt = new string( source.AsSpan( excerptStart, excerptLength ).ToArray( ).Select( c=>char.IsControl( c ) ? ' ':c ).ToArray( ) );
                matches.Add( new( document, offset, length, line + 1, offset - starts[ line ] + 1, excerpt )
                {
                    UsesRegex = settings.UseRegex
                } );
            }
        }
        return new( matches, false );
    }
}

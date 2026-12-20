using System.Text.RegularExpressions;
using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.DocumentNavigation;

public sealed record SourceSearchResult( IReadOnlyList<SourceSearchMatch> Matches, bool Truncated )
{
    public int Unmapped { get; init; }
    public IReadOnlyList<string> SkippedResources { get; init; } = [];
}

public static partial class SourceSearch
{
    private const int DefaultMatchLimit = 1000;
    private const int ExcerptLead = 30;
    private const int RawExcerptLength = 100;

    /// <summary>Full and Reading both search the open draft when present. Only Full can offer replacement.</summary>
    public static SourceSearchInput CaptureInput( EditingSession session, BookSide side, string path, bool readOnly )
    {
        var book = session.BookFor( side ) ?? throw new BookOperationRefusedException( ProjectsErrors.OpenABookFirst );
        return new( side, path, session.FindBuffer( side, path )?.Draft ?? book.GetResourceSource( path ), readOnly || !session.CanEditSource( side, path ) )
        {
            RequireXhtml = book.IsEpub && book.FindDocument( path ) is not null
        };
    }

    public static SourceSearchResult Find( IReadOnlyList<SourceSearchInput> documents, string query, int limit = DefaultMatchLimit, SourceSearchOptions? options = null, CancellationToken ct = default )
    {
        RequireMatchLimit( limit );
        return Search( query, options, ( settings, pattern ) => FindInSources( documents, query, limit, settings, pattern, ct ) );
    }

    private static SourceSearchResult FindInSources( IReadOnlyList<SourceSearchInput> documents, string query, int limit, SourceSearchOptions settings, Regex? pattern, CancellationToken ct )
    {
        var matches = new List<SourceSearchMatch>();
        foreach ( var document in documents )
        {
            ct.ThrowIfCancellationRequested();
            var source = document.Source;
            var starts = SourceText.LineStarts( source, ct );
            foreach ( var ( offset, length ) in SearchMatches( source, query, settings, pattern, ct ) )
            {
                if ( matches.Count == limit )
                    return new( matches, true );
                var ( line, column ) = SourceText.CoordinatesAt( starts, offset );
                matches.Add( new( document, offset, length, line, column, Excerpt( source, offset, RawExcerptLength ) )
                {
                    UsesRegex = settings.UseRegex
                } );
            }
        }
        return new( matches, false );
    }

    private static string Excerpt( string text, int offset, int length )
    {
        var start = Math.Max( 0, offset - ExcerptLead );
        return string.Create( Math.Min( text.Length - start, length ),
            ( Text: text, Start: start ),
            static ( target, excerpt ) =>
        {
            for ( var index = 0; index < target.Length; index ++ )
            {
                var character = excerpt.Text[ excerpt.Start + index ];
                target[ index ] = char.IsControl( character ) ? ' ' : character;
            }
        } );
    }
}

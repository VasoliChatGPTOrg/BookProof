using Vipl.BookProof.BookModel.Localization;
using System.Text.RegularExpressions;
using System.Xml;
using Vipl.BookProof.DocumentNavigation.Localization;

namespace Vipl.BookProof.DocumentNavigation;

public static partial class SourceSearch
{
    public static SourceSearchResult FindRendered( IReadOnlyList<SourceSearchInput> documents, string query, IReadOnlyDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>> resources, int limit = DefaultMatchLimit, SourceSearchOptions? options = null, CancellationToken ct = default )
    {
        RequireMatchLimit( limit );
        return Search( query, options, ( settings, pattern ) => FindInRenderedText( documents, query, resources, limit, settings, pattern, ct ) );
    }

    private static SourceSearchResult FindInRenderedText( IReadOnlyList<SourceSearchInput> documents, string query, IReadOnlyDictionary<BookSide, IReadOnlyDictionary<string, ImmutableArray<byte>>> resources, int limit, SourceSearchOptions settings, Regex? pattern, CancellationToken ct )
    {
        var matches = new List<SourceSearchMatch>();
        var unmapped = 0;
        var skipped = new List<string>();
        foreach ( var group in documents.GroupBy( d => d.Side ) )
        {
            ct.ThrowIfCancellationRequested();
            var valid = new List<SourceSearchInput>();
            foreach ( var document in group )
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if ( document.RequireXhtml )
                    {
                        SourceText.ValidateXhtml( document.Source );
                    }

                    valid.Add( document );
                }
                catch ( Exception ex ) when ( ex is XmlException or InvalidDataException )
                {
                    skipped.Add( document.Path + ": " + FailureReason.Of( ex ) );
                }
            }
            var byPath = valid.ToDictionary( d => d.Path, StringComparer.Ordinal );
            var lines = valid.ToDictionary( d => d.Path, d => SourceText.LineStarts( d.Source, ct ), StringComparer.Ordinal );
            var input = new NavigationInput( DocumentNavigationErrors.RenderedSearchSource,
                valid.Select( d => new NavigationDocument( d.Path, d.Source, true ) ).ToArray(),
                resources.GetValueOrDefault( group.Key ) ?? new Dictionary<string, ImmutableArray<byte>>() );
            using var map = new NavigationMap( group.Key == BookSide.Original ? input : null, group.Key == BookSide.Revision ? input : null, ct: ct );
            var text = map.ProjectionText( group.Key ) ?? "";
            foreach ( var ( offset, length ) in SearchMatches( text, query, settings, pattern, ct ) )
            {
                if ( matches.Count + unmapped == limit )
                {
                    return new( matches, true )
                    {
                        Unmapped = unmapped,
                        SkippedResources = skipped
                    };
                }

                var range = map.RangeAt( group.Key, offset, length );
                if ( range is not { Truncated: false, Start.SourceOffset: { } start, End.SourceOffset: { } end } || !byPath.TryGetValue( range.Start.Path, out var document ) || end < start || length > 0 && end == start || end > document.Source.Length )
                {
                    unmapped ++;
                    continue;
                }
                var ( line, column ) = SourceText.CoordinatesAt( lines[ document.Path ], start );
                matches.Add( new( document, start, end - start, line, column, Excerpt( text, offset, length + ExcerptLead * 2 ) )
                {
                    Selection = new( range.Start, range.End ),
                    TextRanges = map.TextRangesAt( group.Key, offset, length, ct ),
                    UsesRegex = settings.UseRegex
                } );
            }
        }
        return new( matches, false )
        {
            Unmapped = unmapped,
            SkippedResources = skipped
        };
    }
}

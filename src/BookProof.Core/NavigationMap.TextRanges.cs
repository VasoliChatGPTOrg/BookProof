using System.Net;

namespace BookProof.Core;

public sealed partial class NavigationMap
{
    /// <summary>Map only literal text contributions, never intervening tags, hidden nodes or generated separators.</summary>
    internal IReadOnlyList<SourceTextRange>? TextRangesAt( BookSide side, int offset, int length, CancellationToken ct )
    {
        var source = For( side );
        if ( source == null || offset < 0 || length < 0 || offset > source.Projection.Text.Length - length )
            return null;
        if ( length == 0 )
        {
            var point = LocationAtProjection( source.Projection, side, offset )?.Location;
            if ( point?.SourceOffset is not { } raw || ! source.Models.TryGetValue( point.Path, out var model ) )
                return null;
            // A UTF-16 position inside an encoded scalar or a generated gap has no exact source caret.
            var actual = model.LocationAtSource( side, point.Path, raw );
            if ( actual.BlockIndex != point.BlockIndex || actual.TextOffset != point.TextOffset || ProjectionOffset( actual ) != offset )
                return null;
            return Array.AsReadOnly( new[ ]
            {
                new SourceTextRange( raw, 0 )
            } );
        }
        var ranges = new List<SourceTextRange>( );
        string? path = null;
        var covered = 0;
        foreach ( var segment in source.Projection.Segments )
        {
            ct.ThrowIfCancellationRequested( );
            var start = Math.Max( offset, segment.Start );
            var end = Math.Min( offset + length, segment.Start + segment.Length );
            if ( end <= start )
                continue;
            path ??= segment.Document.Path;
            if ( segment.Document.Path != path )
                return null;
            var a = LocationAtProjection( source.Projection, side, start )?.Location;
            var b = LocationAtProjection( source.Projection, side, end, preferPrevious:true )?.Location;
            var html = segment.Document.OriginalHtml;
            if ( a?.Path != path || b?.Path != path || a.SourceOffset is not { } first || b.SourceOffset is not { } last || first < 0 || last < first || last > html.Length )
                return null;
            var raw = html[ first .. last ];
            if ( raw.Contains( '<' ) )
                return null;
            var decoded = WebUtility.HtmlDecode( raw.Replace( "\r\n", "\n" ).Replace( '\r', '\n' ) );
            if ( decoded != segment.Node.Data.Substring( start - segment.Start, end - start ) )
                return null;
            ranges.Add( new( first, last - first ) );
            covered += end - start;
        }
        return covered == length && ranges.Count > 0 ? Array.AsReadOnly( ranges.ToArray( ) ):null;
    }
}

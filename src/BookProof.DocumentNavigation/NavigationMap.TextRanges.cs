using System.Net;

namespace Vipl.BookProof.DocumentNavigation;

public sealed partial class NavigationMap
{
    /// <summary>Map only literal text contributions, never intervening tags, hidden nodes or generated separators.</summary>
    internal IReadOnlyList<SourceTextRange>? TextRangesAt( BookSide side, int offset, int length, CancellationToken ct )
    {
        var source = For( side );
        if ( source is null || offset < 0 || length < 0 || offset > source.Projection.Text.Length - length )
            return null;
        if ( length == 0 )
        {
            var point = LocationAtProjection( source.Projection, side, offset )?.Location;
            if ( point?.SourceOffset is not { } raw || !source.Models.TryGetValue( point.Path, out var model ) )
                return null;
            // A UTF-16 position inside an encoded scalar or a generated gap has no exact source caret.
            var actual = model.LocationAtSource( side, point.Path, raw );
            if ( actual.BlockIndex != point.BlockIndex || actual.TextOffset != point.TextOffset || ProjectionOffset( actual ) != offset )
                return null;
            return Array.AsReadOnly( [ new SourceTextRange( raw, 0 ) ] );
        }
        var ranges = new List<SourceTextRange>();
        string? path = null;
        var covered = 0;
        foreach ( var segment in source.Projection.Segments )
        {
            ct.ThrowIfCancellationRequested();
            var start = Math.Max( offset, segment.Start );
            var end = Math.Min( offset + length, segment.Start + segment.Length );
            if ( end <= start )
                continue;
            path ??= segment.Document.Path;
            if ( segment.Document.Path != path )
                return null;
            var a = LocationAtProjection( source.Projection, side, start )?.Location;
            var b = LocationAtProjection( source.Projection, side, end, preferPrevious: true )?.Location;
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
        return covered == length && ranges.Count > 0 ? Array.AsReadOnly( [ .. ranges ] ) : null;
    }

    // The scan's text layer gives a passage its place on the page, not only its page (#740).

    /// <summary>The physical PDF page whose text matches an offset of a book's text, when the PDF has a text layer aligned to this book.</summary>
    public int? PdfPageAt( BookSide side, int offset ) => For( side )?.PdfAlignment?.PageAt( offset );

    /// <summary>The lines of a scan page that show the passage at a location, or null when its place on that page is not known.</summary>
    public ScanPassage? ScanPassageAt( DocumentLocation location, int page )
    {
        // A caret in Code can name only its place in the source.
        var named = location is not { BlockIndex: null, ElementId: null } ? location
            : ProjectionOffset( location ) is { } offset ? LocationAt( location.Side, offset )?.Location : null;
        return named is not null && PassageOf( named ) is { } passage ? For( named.Side )?.PdfAlignment?.PassageOn( page, passage.Start, passage.End ) : null;
    }

    /// <summary>
    /// The lines of a scan page that show a range of a book's text. A range that the scan reads otherwise, such as one word that OCR
    /// misread, is shown by the lines of its passage.
    /// </summary>
    public ScanPassage? ScanPassageAt( BookSide side, int start, int length, int page ) =>
        For( side )?.PdfAlignment?.PassageOn( page, start, start + length )
        ?? ( LocationAt( side, start ) is { } target ? ScanPassageAt( target.Location, page ) : null );

    /// <summary>The book location of the word at a place in the text of a physical PDF page, or of the nearest matched word of that page.</summary>
    public NavigationTarget? FromPdfText( int page, int place, BookSide side ) =>
        For( side )?.PdfAlignment?.OffsetAt( page, place ) is var ( offset, exact ) ? LocationAt( side, offset, !exact ) : null;
}

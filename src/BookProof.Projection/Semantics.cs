using Vipl.BookProof.Projection.Localization;
using AngleSharp.Dom;

namespace Vipl.BookProof.Projection;

public static class Semantics
{
    private static string? Types( IElement element ) => element.GetAttribute( MarkupAttributes.EpubType ) ?? element.GetAttribute( MarkupAttributes.Type, XmlNamespaces.Epub );

    public static bool HasType( IElement e, string type ) => NoteSemantics.HasType( Types( e ), type );

    public static bool IsPage( IElement e ) => PageSemantics.IsMarker( Types( e ), e.GetAttribute( MarkupAttributes.Role ) );

    public static bool IsNote( IElement e ) => NoteSemantics.IsNote( Types( e ), e.GetAttribute( MarkupAttributes.Role ) );

    public static bool IsNoteRef( IElement e ) => NoteSemantics.IsReference( Types( e ), e.GetAttribute( MarkupAttributes.Role ) );

    public static bool IsBacklink( IElement e ) => NoteSemantics.IsBacklink( Types( e ), e.GetAttribute( MarkupAttributes.Role ) );

    public static string PageLabel( IElement e ) => e.GetAttribute( MarkupAttributes.AriaLabel ) ?? e.GetAttribute( MarkupAttributes.Title ) ?? e.GetAttribute( MarkupAttributes.DataPage ) ?? e.TextContent.Trim();

    public static string Key( string path, IElement e ) => path + "#" + e.Id;

    public static IElement? ResolveLink( Book book, ContentDocument doc, string href, out ContentDocument? targetDoc )
    {
        targetDoc = null;
        if ( Book.IsRemote( href ) )
            return null;
        var parts = href.Split( '#', 2 );
        var targetPath = parts[ 0 ].Length == 0 ? doc.Path : Book.ResolvePath( doc.Path, parts[ 0 ] );
        targetDoc = book.FindDocument( targetPath );
        return parts.Length == 2 ? targetDoc?.Dom.GetElementById( Uri.UnescapeDataString( parts[ 1 ] ) ) : null;
    }
}

public sealed record PageMarker( string Key, string Label, string Document, int Position, int Order );

public sealed record PageCalibration( string MarkerKey, int PdfPage );

public enum PageMappingBasis
{
    Unresolved, Offset, ExplicitAnchor, NumericFromAnchor, OrdinalFromAnchor
}

public sealed record PageMappingResolution( int? PdfPage, PageMappingBasis Basis, PageCalibration? Anchor, PageMarker? AnchorMarker, string? Problem );

public sealed class PageMapping
{
    /// <summary>Largest fallback page offset the alignment controls accept in either direction.</summary>
    public const int MaximumOffset = 10_000;

    public int Offset { get; set; }
    public List<PageCalibration> Anchors { get; init; } = [];

    public int? Resolve( PageMarker marker, IReadOnlyList<PageMarker> pages ) => Describe( marker, pages ).PdfPage;

    public PageMappingResolution Describe( PageMarker marker, IReadOnlyList<PageMarker> pages )
    {
        var identities = pages.Where( p => p.Key == marker.Key ).Select( p => p.Order ).Distinct().Count();
        if ( identities != 1 )
            return new( null, PageMappingBasis.Unresolved, null, null, identities == 0 ? ProjectionErrors.SourceMarkerMissing : ProjectionErrors.SourceMarkerAmbiguous );
        var anchor = Anchors
            .Select( a => ( a, p: pages.FirstOrDefault( p => p.Key == a.MarkerKey ) ) )
            .Where( x => x.p is not null && x.p.Order <= marker.Order )
            .OrderByDescending( x => x.p!.Order ).FirstOrDefault();
        if ( anchor.p is null )
        {
            return int.TryParse( marker.Label, out var printed ) ? Result( ( long ) printed + Offset, PageMappingBasis.Offset, null, null ) :
                new( null, PageMappingBasis.Unresolved, null, null, ProjectionErrors.NonnumericLabelRequiresCalibration );
        }

        if ( pages.Where( p => p.Key == anchor.p.Key ).Select( p => p.Order ).Distinct().Count() != 1 || Anchors.Count( a => a.MarkerKey == anchor.p.Key ) != 1 )
            return new( null, PageMappingBasis.Unresolved, anchor.a, anchor.p, ProjectionErrors.CalibrationAnchorAmbiguous );
        if ( marker.Key == anchor.p.Key )
            return Result( anchor.a.PdfPage, PageMappingBasis.ExplicitAnchor, anchor.a, anchor.p );
        if ( int.TryParse( marker.Label, out var current ) && int.TryParse( anchor.p.Label, out var start ) )
            return Result( ( long ) anchor.a.PdfPage + current - start, PageMappingBasis.NumericFromAnchor, anchor.a, anchor.p );
        return Result( ( long ) anchor.a.PdfPage + marker.Order - anchor.p.Order, PageMappingBasis.OrdinalFromAnchor, anchor.a, anchor.p );
    }

    private static int? ValidIndex( long value ) => value is >= 1 and <= int.MaxValue ? ( int ) value : null;

    private static PageMappingResolution Result( long value, PageMappingBasis basis, PageCalibration? anchor, PageMarker? marker )
        => new( ValidIndex( value ), basis, anchor, marker, ValidIndex( value ) is null ? ProjectionErrors.PhysicalPdfIndexRequired : null );

    public void Calibrate( PageMarker marker, int pdfPage )
    {
        Anchors.RemoveAll( x => x.MarkerKey == marker.Key );
        Anchors.Add( new PageCalibration( marker.Key, Math.Max( 1, pdfPage ) ) );
    }

    internal bool RemoveAnchors( string markerKey ) => Anchors.RemoveAll( anchor => anchor.MarkerKey == markerKey ) > 0;
}

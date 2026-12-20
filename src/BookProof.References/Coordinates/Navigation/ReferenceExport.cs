using System.Xml.Linq;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.References;

/// <summary>What became of the page list a reference export was asked to write.</summary>
public enum ReferencePageListOutcome
{
    /// <summary>Only readable markers were asked for.</summary>
    NotRequested,

    /// <summary>The page-list nav lists the scheme's unambiguous markers, which carry the standard page-break semantics.</summary>
    Written,

    /// <summary>
    /// The book already has a page list or page-break markers, which belong to the pagination it reproduces; EPUB has one page list, so
    /// they are kept and the scheme's markers stay readable markers.
    /// </summary>
    ExistingPagination,

    /// <summary>The book has no EPUB 3 navigation document to hold a page list.</summary>
    NoNavigation,

    /// <summary>The scheme is canonical for the work (Stephanus, a versification), not the pagination of one source edition.</summary>
    NotAPagination
}

/// <summary>
/// The counts of a reference export: the markers written, the page-list entries among them, the scheme's coordinates left out because
/// they do not resolve, those written without page-break semantics because their label is repeated or uncertain, and those placed
/// before their anchor element's text because the anchored text is not written in the source as it reads.
/// </summary>
public sealed record ReferenceExportReport( string Scheme, int Markers, int PageListEntries, int Unresolved, int Ambiguous, int Approximate, ReferencePageListOutcome PageList )
{
    /// <summary>The explicit ranges whose end got a marker of its own (#686); a milestone's end is the next marker and gets none.</summary>
    public int RangeEnds { get; init; }

    /// <summary>
    /// The scheme's coordinates whose marker the book already carried (#686), as when an exported copy is exported again: they are kept
    /// as the book has them and not written a second time.
    /// </summary>
    public int Carried { get; init; }

    /// <summary>
    /// The identifier of the source edition written as the copy's page break source (#686), or null where no page list was written, the
    /// scheme's source states no identifier or the package is not EPUB 3.
    /// </summary>
    public string? PageBreakSource { get; init; }

    /// <summary>Describes the markers, omissions and page list of this exported copy in the current interface language.</summary>
    public string Describe( ReferenceSystemLibrary library )
    {
        var name = library.FindScheme( Scheme )?.Name ?? Scheme;
        List<string> parts = [ ReferenceUiText.Format( ReferenceUiText.ReferenceExportDone, Markers, name, PageListEntries ) ];
        if ( Carried > 0 )
        {
            parts.Add( ReferenceUiText.Format( ReferenceUiText.ReferenceExportCarried, Carried ) );
        }
        if ( Unresolved + Ambiguous + Approximate > 0 )
        {
            parts.Add( ReferenceUiText.Format( ReferenceUiText.ReferenceExportLeftOut, Unresolved, Ambiguous, Approximate ) );
        }

        parts.Add( PageList switch
        {
            ReferencePageListOutcome.ExistingPagination => ReferenceUiText.ReferenceExportExistingPagination,
            ReferencePageListOutcome.NotAPagination => ReferenceUiText.Format( ReferenceUiText.ReferenceExportCanonical, name ),
            ReferencePageListOutcome.NoNavigation => ReferenceUiText.ReferenceExportNoNavigation,
            _ => ""
        } );
        return string.Join( " ", parts.Where( part => part.Length > 0 ) );
    }
}

/// <summary>An exported EPUB with reference markers and its report.</summary>
public sealed record ReferenceExportResult( byte[] Bytes, ReferenceExportReport Report );

/// <summary>
/// A readable reference marker found in an EPUB, as a reference export wrote it. An explicit range also names the end marker after its
/// last characters (#686); without one the passage runs to the next marker of its scheme.
/// </summary>
public sealed record ExportedReference( string Scheme, string Label, string Path, string Id, bool PageBreak )
{
    /// <summary>The document of the range's end marker, or null for a milestone.</summary>
    public string? EndPath { get; init; }

    /// <summary>The ID of the range's end marker, or null for a milestone.</summary>
    public string? EndId { get; init; }

    /// <summary>The other readings an uncertain marker shows after its label (#686), as written; empty for a certain label.</summary>
    public ImmutableArray<string> Alternatives { get; init; } = [];
}

/// <summary>
/// Writes a copy of the revision whose text carries one scheme's labels for readers without BookProof (#608), and reads them back.
/// Each placed coordinate becomes a visible bracketed marker such as [A51] before its text; for the pagination of one source edition the
/// markers can also be the standard EPUB page breaks (epub:type pagebreak, role doc-pagebreak, aria-label) listed in the page-list nav.
/// Two data attributes name the scheme and label for a later reopen; other readers ignore them. The revision, the project and every
/// private datum (notes, annotations, provenance and its evidence, scan hashes, coordinate IDs, citation records) stay out of the copy:
/// only the scheme ID and the labels are written. A marker of the scheme that the book already carries for a label in a document is
/// kept and not written again (#686), so a copy that is opened, read back and exported again shows each label once. Decisions:
/// docs/design/reference-coordinates.md.
/// </summary>
public static class ReferenceExport
{
    /// <summary>Names the scheme of a written marker; not a standard attribute, documented as BookProof's own extension.</summary>
    public const string SchemeAttribute = "data-reference-scheme";

    /// <summary>The label of a written marker as its scheme formats it.</summary>
    public const string LabelAttribute = "data-reference-label";

    /// <summary>
    /// Marks the end of an explicit range with the label it ends (#686). The marker is empty, since printed editions show where a passage
    /// starts, not where it stops; other readers ignore it, and it carries neither the label attribute nor page-break semantics.
    /// </summary>
    public const string EndAttribute = "data-reference-end";

    /// <summary>Surrounds the visible label, the form printed editions use for marginal and inline references.</summary>
    private const string OpeningBracket = "[";
    private const string ClosingBracket = "]";

    /// <summary>Separates the readings of an uncertain label in its visible marker.</summary>
    private const string ReadingSeparator = " / ";

    private const string MarkerIdStem = "bookproof-reference";

    /// <summary>
    /// The EPUB Accessibility 1.1 page source property and the schema.org accessibility features a page list with page-break markers
    /// adds (#686); <c>a11y</c> and <c>schema</c> are reserved prefixes of the EPUB 3 package document.
    /// </summary>
    private const string PageBreakSourceProperty = "a11y:pageBreakSource", AccessibilityFeatureProperty = "schema:accessibilityFeature";

    private static readonly string[] PageListFeatures = [ "pageNavigation", "pageBreakMarkers" ];

    /// <summary>
    /// Writes the EPUB copy with the scheme's markers and, when <paramref name="pageList"/> is asked and allowed, its page list. Call it
    /// on the thread that owns the book; the copy is built from a snapshot of it.
    /// </summary>
    public static async Task<ReferenceExportResult> ExportAsync( Book revision, ReferenceSystemLibrary library, string scheme, bool pageList, CancellationToken ct = default )
    {
        var copy = new EpubMarkerCopy( revision, ct );
        var map = ReferenceMap.Build( revision, library, scheme, ct );
        var definition = map.Scheme;
        var outcome = !pageList ? ReferencePageListOutcome.NotRequested
            : definition.Source is null ? ReferencePageListOutcome.NotAPagination
            : !copy.HasNavigation ? ReferencePageListOutcome.NoNavigation
            : copy.HasPagination ? ReferencePageListOutcome.ExistingPagination
            : ReferencePageListOutcome.Written;
        var carried = Carried( revision, definition.Id );
        List<ReferenceExtent> written = [];
        var rangeEnds = 0;
        foreach ( var extent in map.Extents )
        {
            ct.ThrowIfCancellationRequested();
            var label = definition.Format( extent.Coordinate.Label );
            var place = ( extent.Start.Path, label );
            if ( carried.GetValueOrDefault( place ) > 0 )
            {
                carried[ place ] --;
                continue;
            }

            var pageBreak = outcome == ReferencePageListOutcome.Written && !extent.Ambiguous;
            copy.Insert( extent.Start.Path, extent.MarkerOffset, MarkerIdStem, Marker( definition, extent, label, pageBreak ), pageBreak ? label : null );
            written.Add( extent );
            if ( extent.EndMarkerOffset is not { } end )
                continue;

            copy.Insert( extent.End.Path, end, MarkerIdStem, EndMarker( definition, label ), null );
            rangeEnds ++;
        }

        var pageBreakSource = PageBreakSource( copy, library, definition, outcome );
        var report = new ReferenceExportReport( definition.Id,
            written.Count,
            copy.PageListEntries,
            map.Unresolved.Length,
            written.Count( extent => extent.Ambiguous ),
            written.Count( extent => !extent.Exact ),
            outcome )
        {
            RangeEnds = rangeEnds,
            Carried = map.Extents.Length - written.Count,
            PageBreakSource = pageBreakSource
        };
        return new( await copy.ExportAsync( ct ).ConfigureAwait( false ), report );
    }

    /// <summary>
    /// How many markers of the scheme the book already carries for each label in each document (#686). An export writes a marker only
    /// for the coordinates beyond them, so a copy that is exported again does not show a label twice.
    /// </summary>
    private static Dictionary<( string Path, string Label ), int> Carried( Book book, string scheme ) => Read( book )
        .Where( marker => marker.Scheme == scheme )
        .CountBy( marker => ( marker.Path, marker.Label ) )
        .ToDictionary();

    /// <summary>
    /// The markers an exported book carries, in reading order. An end marker closes the nearest earlier marker of its scheme and label
    /// that has no end yet; an end marker without such a start is not a reference and is left out.
    /// </summary>
    public static ImmutableArray<ExportedReference> Read( Book book )
    {
        ArgumentNullException.ThrowIfNull( book );
        List<ExportedReference> references = [];
        foreach ( var document in book.Documents )
        {
            foreach ( var element in document.Dom.All.Where( element => element.HasAttribute( SchemeAttribute ) ) )
            {
                var scheme = element.GetAttribute( SchemeAttribute )!;
                if ( element.GetAttribute( LabelAttribute ) is { } label )
                {
                    references.Add( new( scheme, label, document.Path, element.Id ?? "",
                        PageSemantics.IsMarker( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) ) )
                    {
                        Alternatives = Alternatives( element.TextContent, label )
                    } );
                    continue;
                }

                if ( element.GetAttribute( EndAttribute ) is { } ended && references.FindLastIndex( start => start.Scheme == scheme && start.Label == ended && start.EndId is null ) is var index and >= 0 )
                {
                    references[ index ] = references[ index ] with
                    {
                        EndPath = document.Path,
                        EndId = element.Id ?? ""
                    };
                }
            }
        }

        return [ .. references ];
    }

    /// <summary>
    /// The readings a visible marker lists after its label, as <see cref="Marker"/> writes an uncertain label. A marker whose visible
    /// text is not that bracketed list (a certain label, or text edited since) states no other reading.
    /// </summary>
    private static ImmutableArray<string> Alternatives( string shown, string label )
    {
        var text = shown.Trim();
        var listed = OpeningBracket + label + ReadingSeparator;
        return text.StartsWith( listed, StringComparison.Ordinal ) && text.EndsWith( ClosingBracket, StringComparison.Ordinal ) && text.Length > listed.Length + ClosingBracket.Length
            ? [ .. text[ listed.Length .. ^ ClosingBracket.Length ].Split( ReadingSeparator ) ]
            : [];
    }

    /// <summary>
    /// A visible marker. A page break also gets the EPUB and DPUB-ARIA page-break semantics and its label as accessible name; any other
    /// marker is titled with its scheme's name. An uncertain label shows every reading, so no reading is chosen for the reader.
    /// </summary>
    private static XElement Marker( ReferenceScheme scheme, ReferenceExtent extent, string label, bool pageBreak )
    {
        var visible = extent.State.Uncertain ? string.Join( ReadingSeparator, extent.Coordinate.Readings().Select( scheme.Format ) ) : label;
        var span = new XElement( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ) );
        if ( !pageBreak )
        {
            span.Add( new XAttribute( MarkupAttributes.Title, scheme.Name ) );
        }

        span.Add( new XAttribute( SchemeAttribute, scheme.Id ), new XAttribute( LabelAttribute, label ), new XText( OpeningBracket + visible + ClosingBracket ) );
        return span;
    }

    /// <summary>
    /// Names the source edition of a written page list in the copy's package (#686, runner decision of 2026-12-18): its identifier as the
    /// page break source and the page navigation and page-break marker features. Nothing is written without a page list, a source with
    /// an identifier or an EPUB 3 package, so no page source is claimed that the library cannot back.
    /// </summary>
    private static string? PageBreakSource( EpubMarkerCopy copy, ReferenceSystemLibrary library, ReferenceScheme scheme, ReferencePageListOutcome outcome )
    {
        if ( outcome != ReferencePageListOutcome.Written || copy.PageListEntries == 0 )
            return null;
        if ( library.Sources.FirstOrDefault( source => source.Id == scheme.Source ) is not { Identifier: { } identifier } || !copy.AddPackageMetadata( PageBreakSourceProperty, identifier ) )
            return null;

        foreach ( var feature in PageListFeatures )
        {
            copy.AddPackageMetadata( AccessibilityFeatureProperty, feature );
        }

        return identifier;
    }

    /// <summary>The empty marker after an explicit range's last characters, naming the scheme and the label it ends; written with a closing tag so that an HTML parser does not open it over the following text.</summary>
    private static XElement EndMarker( ReferenceScheme scheme, string label ) =>
        new( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ), new XAttribute( SchemeAttribute, scheme.Id ), new XAttribute( EndAttribute, label ), string.Empty );
}

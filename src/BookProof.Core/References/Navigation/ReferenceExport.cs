using System.Xml.Linq;

namespace Vipl.BookProof.Core;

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
public sealed record ReferenceExportReport( string Scheme, int Markers, int PageListEntries, int Unresolved, int Ambiguous, int Approximate, ReferencePageListOutcome PageList );

/// <summary>An exported EPUB with reference markers and its report.</summary>
public sealed record ReferenceExportResult( byte[] Bytes, ReferenceExportReport Report );

/// <summary>A readable reference marker found in an EPUB, as a reference export wrote it.</summary>
public sealed record ExportedReference( string Scheme, string Label, string Path, string Id, bool PageBreak );

/// <summary>
/// Writes a copy of the revision whose text carries one scheme's labels for readers without BookProof (#608), and reads them back.
/// Each placed coordinate becomes a visible bracketed marker such as [A51] before its text; for the pagination of one source edition the
/// markers can also be the standard EPUB page breaks (epub:type pagebreak, role doc-pagebreak, aria-label) listed in the page-list nav.
/// Two data attributes name the scheme and label for a later reopen; other readers ignore them. The revision, the project and every
/// private datum (notes, annotations, provenance and its evidence, scan hashes, coordinate IDs, citation records) stay out of the copy:
/// only the scheme ID and the labels are written. Decisions: docs/design/reference-coordinates.md.
/// </summary>
public static class ReferenceExport
{
    /// <summary>Names the scheme of a written marker; not a standard attribute, documented as BookProof's own extension.</summary>
    public const string SchemeAttribute = "data-reference-scheme";

    /// <summary>The label of a written marker as its scheme formats it.</summary>
    public const string LabelAttribute = "data-reference-label";

    /// <summary>Surrounds the visible label, the form printed editions use for marginal and inline references.</summary>
    private const string OpeningBracket = "[";
    private const string ClosingBracket = "]";

    /// <summary>Separates the readings of an uncertain label in its visible marker.</summary>
    private const string ReadingSeparator = " / ";

    private const string MarkerIdStem = "bookproof-reference";

    /// <summary>
    /// Writes the EPUB copy with the scheme's markers and, when <paramref name="pageList"/> is asked and allowed, its page list. Call it
    /// on the thread that owns the book; the copy is built from a snapshot of it.
    /// </summary>
    public static async Task<ReferenceExportResult> ExportAsync( Book revision, ReferenceSystemLibrary library, string scheme, bool pageList, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        if ( !revision.IsEpub )
        {
            throw new BookOperationRefusedException( ErrorText.ExportEPUBRequiresARevisionEPUB );
        }

        var snapshot = BookSnapshot.Capture( revision, ct );
        var ( sources, report ) = Prepare( revision, library, scheme, pageList, snapshot.NavigationPath, ct );
        return new( await snapshot.WithDocuments( sources ).ExportAsync( ct ).ConfigureAwait( false ), report );
    }

    /// <summary>The markers an exported book carries, in reading order.</summary>
    public static ImmutableArray<ExportedReference> Read( Book book )
    {
        ArgumentNullException.ThrowIfNull( book );
        return [ .. book.Documents.SelectMany( document => document.Dom.All
            .Where( element => element.HasAttribute( SchemeAttribute ) && element.HasAttribute( LabelAttribute ) )
            .Select( element => new ExportedReference( element.GetAttribute( SchemeAttribute )!,
                element.GetAttribute( LabelAttribute )!,
                document.Path,
                element.Id ?? "",
                PageSemantics.IsMarker( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) ) ) ) ) ];
    }

    private static ( Dictionary<string, string> Sources, ReferenceExportReport Report ) Prepare( Book revision, ReferenceSystemLibrary library, string scheme, bool pageList,
        string? navigationPath, CancellationToken ct )
    {
        var map = ReferenceMap.Build( revision, library, scheme, ct );
        var definition = map.Scheme;
        var navigation = navigationPath is null ? null : revision.GetDocumentSource( navigationPath );
        var outcome = !pageList ? ReferencePageListOutcome.NotRequested
            : definition.Source is null ? ReferencePageListOutcome.NotAPagination
            : navigation is null ? ReferencePageListOutcome.NoNavigation
            : PageList.Exists( navigation ) || SourcePages.Read( revision ).Pages.Length > 0 ? ReferencePageListOutcome.ExistingPagination
            : ReferencePageListOutcome.Written;
        var ids = CitationLinks.ElementIds( revision, [] );
        Dictionary<string, List<( int Start, int Length, string Text )>> edits = new( StringComparer.Ordinal );
        List<PageListEntry> entries = [];
        foreach ( var extent in map.Extents )
        {
            var id = ids( MarkerIdStem );
            var label = definition.Format( extent.Coordinate.Label );
            var pageBreak = outcome == ReferencePageListOutcome.Written && !extent.Ambiguous;
            var path = extent.Start.Path;
            if ( !edits.TryGetValue( path, out var document ) )
            {
                document = [];
                edits[ path ] = document;
            }

            document.Add( ( extent.MarkerOffset, 0, Marker( definition, extent, id, label, pageBreak ) ) );
            if ( pageBreak )
            {
                entries.Add( new( label, SourceNavigation.Relative( navigationPath!, path ) + "#" + id ) );
            }
        }

        var sources = edits.ToDictionary( entry => entry.Key,
            entry => SourceText.ApplyEdits( revision.GetDocumentSource( entry.Key ), entry.Value.OrderBy( edit => edit.Start ), ct ),
            StringComparer.Ordinal );
        if ( entries.Count > 0 && PageList.WithEntries( navigation!, entries ) is { } listed )
        {
            sources[ navigationPath! ] = listed;
        }

        return ( sources, new( definition.Id,
            map.Extents.Length,
            entries.Count,
            map.Unresolved.Length,
            map.Extents.Count( extent => extent.Ambiguous ),
            map.Extents.Count( extent => !extent.Exact ),
            outcome ) );
    }

    /// <summary>
    /// A visible marker. A page break also gets the EPUB and DPUB-ARIA page-break semantics and its label as accessible name; any other
    /// marker is titled with its scheme's name. An uncertain label shows every reading, so no reading is chosen for the reader.
    /// </summary>
    private static string Marker( ReferenceScheme scheme, ReferenceExtent extent, string id, string label, bool pageBreak )
    {
        var visible = extent.State.Uncertain ? string.Join( ReadingSeparator, extent.Coordinate.Readings().Select( scheme.Format ) ) : label;
        var span = new XElement( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ), new XAttribute( MarkupAttributes.Id, id ) );
        if ( pageBreak )
        {
            span.Add( SourcePageMarkers.PageBreakSemantics(), new XAttribute( MarkupAttributes.AriaLabel, label ) );
        }
        else
        {
            span.Add( new XAttribute( MarkupAttributes.Title, scheme.Name ) );
        }

        span.Add( new XAttribute( SchemeAttribute, scheme.Id ), new XAttribute( LabelAttribute, label ), new XText( OpeningBracket + visible + ClosingBracket ) );
        return span.ToString( SaveOptions.DisableFormatting );
    }
}

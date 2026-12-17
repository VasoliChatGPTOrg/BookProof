using Vipl.BookProof.References.Localization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.References;

/// <summary>
/// A selected quotation, exactly as it reads, with its locator in each chosen scheme. <paramref name="Uncovered"/> names the schemes in
/// which the selection starts before the first coordinate or lies in a gap; nothing is invented for them.
/// </summary>
public sealed record ReferenceQuotation( string Text, ImmutableArray<ReferenceCitation> Citations, ImmutableArray<ReferenceScheme> Uncovered );

/// <summary>
/// Finds canonical locators in the revision and cites selections by them (#608). Every answer comes from the committed revision and the
/// reference systems, through <see cref="ReferenceMap"/>; nothing is changed.
/// </summary>
public static partial class ReferenceNavigation
{
    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    /// <summary>
    /// Reads the text as a label or range in each scheme (or only in <paramref name="scheme"/>) and looks it up in each scheme that reads
    /// it, in library order: A51 is read by the A pagination, B75 by the B pagination, a free-text page label by every page scheme. Empty
    /// when no scheme reads the text.
    /// </summary>
    public static ImmutableArray<ReferenceLookup> Search( Book revision, ReferenceSystemLibrary library, string text, string? scheme = null, CancellationToken ct = default ) =>
        Search( library, text, scheme, Maps( revision, library, ct ).ForScheme );

    /// <summary>The lookups of <see cref="Search(Book, ReferenceSystemLibrary, string, string?, CancellationToken)"/> in maps already built.</summary>
    internal static ImmutableArray<ReferenceLookup> Search( ReferenceSystemLibrary library, string text, string? scheme, Func<string, ReferenceMap> mapOf )
    {
        ArgumentNullException.ThrowIfNull( text );
        var written = text.Trim();
        if ( written.Length == 0 )
            return [];

        return [ .. library.Schemes
            .Where( candidate => scheme is null || candidate.Id == scheme )
            .Select( candidate => ( Scheme: candidate, Locator: candidate.ParseLocator( written ) ) )
            .Where( entry => entry.Locator is not null )
            .Select( entry => mapOf( entry.Scheme.Id ).Locate( library, entry.Locator! ) ) ];
    }

    /// <summary>The maps of one operation on the committed revision, each placed when the operation first asks for its scheme.</summary>
    private static ReferenceMap.Builder Maps( Book revision, ReferenceSystemLibrary library, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( revision );
        ArgumentNullException.ThrowIfNull( library );
        return new( revision, BookSide.Revision, library, ct );
    }

    /// <summary>
    /// The quotation between two source offsets of a committed revision document, as it reads (markup left out, character references
    /// decoded, white space collapsed as a reader sees it), with its locator in each scheme. A selection inside a tag, without text, in
    /// a resource outside the reading order or in a source that differs from the committed one (a pending draft) is refused.
    /// </summary>
    public static ReferenceQuotation Quote( Book revision, ReferenceSystemLibrary library, IEnumerable<string> schemes, string path, string source, int anchor, int active,
        CancellationToken ct = default ) =>
        Quote( revision, schemes, path, source, anchor, active, Maps( revision, library, ct ).ForScheme, ct );

    /// <summary>The quotation as <see cref="Quote(Book, ReferenceSystemLibrary, IEnumerable{string}, string, string, int, int, CancellationToken)"/> reads it, citing by maps already built.</summary>
    internal static ReferenceQuotation Quote( Book revision, IEnumerable<string> schemes, string path, string source, int anchor, int active, Func<string, ReferenceMap> mapOf,
        CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( source );
        if ( ReferenceMap.PlaceOf( revision, path, 0 ) is null )
        {
            throw new InvalidDataException( ReferencesErrors.SelectQuotationText );
        }
        if ( revision.GetDocumentSource( path ) != source )
        {
            throw new BookOperationRefusedException( ReferencesErrors.ReferenceQuotationDraftPending );
        }

        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        var selection = CitationAnchorSelection.VisibleText( source, start, end, ct );
        var text = Whitespace().Replace( selection ?? "", " " ).Trim();
        if ( text.Length == 0 )
        {
            throw new InvalidDataException( ReferencesErrors.SelectQuotationText );
        }

        var ( from, to ) = ( ReferenceMap.PlaceOf( revision, path, start )!, ReferenceMap.PlaceOf( revision, path, end )! );
        List<ReferenceCitation> citations = [];
        List<ReferenceScheme> uncovered = [];
        foreach ( var scheme in schemes.Distinct( StringComparer.Ordinal ) )
        {
            var map = mapOf( scheme );
            if ( map.Cite( from, to ) is { } citation )
            {
                citations.Add( citation );
            }
            else
            {
                uncovered.Add( map.Scheme );
            }
        }

        return new( text, [ .. citations ], [ .. uncovered ] );
    }
}

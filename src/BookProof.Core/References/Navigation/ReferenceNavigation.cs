using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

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
    public static ImmutableArray<ReferenceLookup> Search( Book revision, ReferenceSystemLibrary library, string text, string? scheme = null, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( text );
        var written = text.Trim();
        if ( written.Length == 0 )
            return [];

        return [ .. library.Schemes
            .Where( candidate => scheme is null || candidate.Id == scheme )
            .Select( candidate => ( Scheme: candidate, Locator: candidate.ParseLocator( written ) ) )
            .Where( entry => entry.Locator is not null )
            .Select( entry => ReferenceMap.Build( revision, library, entry.Scheme.Id, ct ).Locate( library, entry.Locator! ) ) ];
    }

    /// <summary>
    /// The quotation between two source offsets of a committed revision document, as it reads (markup left out, character references
    /// decoded, white space collapsed as a reader sees it), with its locator in each scheme. A selection inside a tag, without text, in
    /// a resource outside the reading order or in a source that differs from the committed one (a pending draft) is refused.
    /// </summary>
    public static ReferenceQuotation Quote( Book revision, ReferenceSystemLibrary library, IEnumerable<string> schemes, string path, string source, int anchor, int active,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( revision );
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( source );
        if ( ReferenceMap.PlaceOf( revision, path, 0 ) is null )
        {
            throw new InvalidDataException( ErrorText.SelectQuotationText );
        }
        if ( revision.GetDocumentSource( path ) != source )
        {
            throw new BookOperationRefusedException( ErrorText.ReferenceQuotationDraftPending );
        }

        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        if ( start < 0 || end > source.Length || SourceXml.Read( source, ct ).Any( element => CitationLinks.InsideTag( element, start ) || CitationLinks.InsideTag( element, end ) ) )
        {
            throw new InvalidDataException( ErrorText.SelectQuotationText );
        }

        var text = Whitespace().Replace( CitationLinks.Visible( source, start, end ), " " ).Trim();
        if ( text.Length == 0 )
        {
            throw new InvalidDataException( ErrorText.SelectQuotationText );
        }

        var ( from, to ) = ( ReferenceMap.PlaceOf( revision, path, start )!, ReferenceMap.PlaceOf( revision, path, end )! );
        List<ReferenceCitation> citations = [];
        List<ReferenceScheme> uncovered = [];
        foreach ( var scheme in schemes.Distinct( StringComparer.Ordinal ) )
        {
            var map = ReferenceMap.Build( revision, library, scheme, ct );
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

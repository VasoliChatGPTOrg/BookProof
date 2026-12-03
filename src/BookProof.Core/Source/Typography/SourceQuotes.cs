using System.Collections.Immutable;

namespace Vipl.BookProof.Core;

/// <summary>An opening and a closing quotation mark that an author chooses explicitly, whatever the text's language.</summary>
public sealed record QuotationPair( string Open, string Close );

public static class SourceQuotes
{
    /// <summary>The pairs offered to authors, in the order of the V8.2 reference.</summary>
    public static readonly ImmutableArray<QuotationPair> Pairs =
    [
        new( "\u201C", "\u201D" ),
        new( "\u2018", "\u2019" ),
        new( "\u201E", "\u201C" ),
        new( "\u201E", "\u201D" ),
        new( "\u00AB", "\u00BB" ),
        new( "\u00BB", "\u00AB" ),
        new( "\u2039", "\u203A" ),
        new( "\"", "\"" ),
        new( "'", "'" )
    ];

    /// <summary>
    /// Puts the pair around the selected source range, keeping the markup inside it, or inserts the pair at an empty caret
    /// and leaves the caret between the marks. The selection direction does not matter; nothing else in the source changes.
    /// </summary>
    public static SourceStructureResult Wrap( string source, int anchor, int active, QuotationPair pair, CancellationToken ct = default )
    {
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        var elements = SourceStructure.ReadRange( source, start, end, ct );
        SourceTextRuns.CheckBoundary( source, start );
        SourceTextRuns.CheckBoundary( source, end );
        // Both ends lie in the text of one phrasing element, so whole child elements stay inside the marks.
        var parent = SourceXml.At( elements, start, end );
        if ( parent is null || parent.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.PhrasingParents.Contains( parent.Local ) ||
            !( parent.InBody || parent.Local == HtmlTags.Body ) || start < parent.OpenEnd || end > parent.CloseStart )
        {
            throw new InvalidDataException( ErrorText.SelectTextInOneElementForQuotationMarks );
        }

        var updated = SourceText.ApplyEdits( source, [ ( start, 0, pair.Open ), ( end, 0, pair.Close ) ], ct );
        var inner = start + pair.Open.Length;
        return new( updated, inner, inner + ( end - start ) );
    }
}

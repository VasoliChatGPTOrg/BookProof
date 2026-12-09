using System.Collections.Frozen;
using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>
/// Replaces the indent that OCR and word processors type at the start of a paragraph as non-breaking or fixed-width spaces
/// (<c>&amp;nbsp;&amp;nbsp;&amp;nbsp;</c>, <c>&amp;emsp;</c>) with the CSS <c>text-indent</c> of the same width on the paragraph,
/// and removes the spaces. Only the run at the very start of a running-text paragraph counts, and only when nothing but white
/// space stands between the opening tag and the run, so no inline markup, note reference or page marker is crossed.
/// </summary>
/// <remarks>
/// An indent the document repeats on other paragraphs is a typed paragraph indent; a lone indent may align one paragraph on
/// purpose, and a paragraph with line breaks may be verse whose lines are aligned by spaces, so each lowers the confidence. A
/// paragraph that already declares an inline <c>text-indent</c> is left alone, because the spaces then add to an indent the
/// author stated.
/// </remarks>
internal static class EntityIndentHeuristic
{
    /// <summary>Two non-breaking spaces; one alone usually glues words or follows a dash instead of indenting.</summary>
    internal const double MinimumIndent = 0.5;

    /// <summary>An ordinary space as wide as the body font's word space renders it, in em.</summary>
    private const double WordSpace = 0.25;

    /// <summary>The typographic width of each space character, in em, as fonts conventionally draw it.</summary>
    private static readonly FrozenDictionary<char, double> IndentWidths = new Dictionary<char, double>
    {
        [ ' ' ] = WordSpace,
        [ ' ' ] = 0.5,
        [ ' ' ] = 1,
        [ ' ' ] = 0.5,
        [ ' ' ] = 1,
        [ ' ' ] = 1.0 / 3,
        [ ' ' ] = 0.25,
        [ ' ' ] = 1.0 / 6,
        [ ' ' ] = 0.5,
        [ ' ' ] = WordSpace,
        [ ' ' ] = 0.2,
        [ ' ' ] = 0.1,
        [ ' ' ] = 0.2,
        [ '　' ] = 1
    }.ToFrozenDictionary();

    /// <summary>A typed indent: how many space characters, their width, and where its source run ends.</summary>
    private sealed record TypedIndent( int Characters, double Width, int SourceEnd );

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, CancellationToken ct )
    {
        var indents = new Dictionary<HeuristicTextBlock, TypedIndent>();
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( Indent( document, block ) is { } indent )
            {
                indents.Add( block, indent );
            }
        }

        foreach ( var ( block, indent ) in indents )
        {
            ct.ThrowIfCancellationRequested();
            var width = Em( indent.Width );
            List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.TypedIndent, true, width, indent.Characters ) ];
            var repeated = indents.Values.Count( other => Em( other.Width ) == width );
            evidence.Add( repeated > 1
                ? new( HeuristicEvidenceKind.RepeatedIndent, true, width, repeated )
                : new( HeuristicEvidenceKind.SingleIndent, false, width ) );
            if ( HasLineBreak( document, block ) )
            {
                evidence.Add( new( HeuristicEvidenceKind.IndentedLines, false ) );
            }

            var element = block.Element;
            var source = document.Source;
            yield return new( HeuristicRule.EntityIndent,
                HeuristicAction.ReplaceEntityIndent,
                document.Path,
                element.Start,
                indent.SourceEnd - element.Start,
                source[ element.Start .. indent.SourceEnd ],
                HeuristicMarkup.WithInlineStyle( source, element, CssProperties.TextIndent, width ),
                HeuristicEvidence.Grade( evidence ),
                [ .. evidence ],
                width );
        }
    }

    /// <summary>
    /// The typed indent a running-text paragraph opens with: space characters that are at least <see cref="MinimumIndent"/> wide,
    /// with ordinary white space between and after them counted as one word space each, read from one stretch of source text
    /// right after the opening tag.
    /// </summary>
    private static TypedIndent? Indent( HeuristicDocumentModel document, HeuristicTextBlock block )
    {
        if ( block is not { RunningText: true, IsLine: true, IsBlank: false, HasOpaqueMarkup: false } || DeclaresIndent( block.Element ) )
            return null;

        var text = block.Text;
        var origins = block.Origins;
        var characters = 0;
        var width = 0.0;
        var end = 0;
        var spaced = false;
        for ( ; end < text.Length; end ++ )
        {
            if ( IndentWidths.TryGetValue( text[ end ], out var space ) )
            {
                characters ++;
                width += space;
                spaced = false;
            }
            else if ( HeuristicDocumentModel.IsXmlSpace( text[ end ] ) && origins[ end ].Length == 1 )
            {
                width += characters > 0 && !spaced ? WordSpace : 0;
                spaced = true;
            }
            else
            {
                break;
            }
        }

        if ( characters == 0 || width < MinimumIndent || end == text.Length || block.Breaks.Any( position => position < end ) )
            return null;
        if ( !document.OnlySpaceBetween( block.Element.OpenEnd, origins[ 0 ].Offset ) || !Contiguous( origins, end ) )
            return null;

        return new( characters, width, origins[ end - 1 ].Offset + origins[ end - 1 ].Length );
    }

    /// <summary>Whether the first characters come from one stretch of source text, with no markup between them.</summary>
    private static bool Contiguous( ImmutableArray<SourceTextRange> origins, int count )
    {
        for ( var index = 1; index < count; index ++ )
        {
            if ( origins[ index ].Offset != origins[ index - 1 ].Offset + origins[ index - 1 ].Length )
                return false;
        }

        return true;
    }

    private static bool DeclaresIndent( SourceElement element ) => InlineStyle.Parse( element.Attribute( MarkupAttributes.Style, "" ) )
        .Any( declaration => InlineStyle.SameProperty( declaration.Property, CssProperties.TextIndent ) );

    private static bool HasLineBreak( HeuristicDocumentModel document, HeuristicTextBlock block )
    {
        for ( var index = block.Index + 1; index < document.Elements.Length && document.Elements[ index ].Start < block.Element.CloseStart; index ++ )
        {
            if ( document.Elements[ index ].Local == HtmlTags.LineBreak )
                return true;
        }

        return false;
    }

    /// <summary>The width as a CSS length, to a hundredth of an em.</summary>
    private static string Em( double width ) => Math.Round( width, 2 ).ToString( "0.##", CultureInfo.InvariantCulture ) + "em";
}

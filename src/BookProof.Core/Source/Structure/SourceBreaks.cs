using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// Inserts a thematic break at a block boundary. A caret inside paragraph text splits the paragraph: the first part keeps
/// every attribute, the second keeps all of them except the ID, and the break goes between them. A caret between blocks
/// of the body or a sectioning container inserts the break there. Headings, lists, tables and other containers refuse.
/// </summary>
public static partial class SourceBreaks
{
    public static SourceStructureResult InsertThematicBreak( string source, int anchor, int active, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        if ( anchor != active )
        {
            throw new InvalidDataException( ErrorText.PlaceTheCaretWhereTheThematicBreakGoes );
        }

        // The innermost element whose content holds the caret; an element that starts at the caret is a following sibling.
        var container = elements.Where( element => !element.Empty && element.OpenEnd <= anchor && anchor <= element.CloseStart ).MaxBy( element => element.Depth );
        if ( container is null || container.Namespace != XmlNamespaces.Xhtml || !( container.InBody || container.Local == HtmlTags.Body ) )
        {
            throw new InvalidDataException( ErrorText.ThematicBreaksBelongBetweenBlocks );
        }

        var prefix = container.Name[ .. ( container.Name.IndexOf( ':' ) + 1 ) ];
        var rule = "<" + prefix + HtmlTags.HorizontalRule + "/>";
        if ( container.Local == HtmlTags.Paragraph )
            return SplitParagraph( source, container, anchor, rule, prefix );
        if ( !HtmlGrammar.ThematicBreakParents.Contains( container.Local ) )
        {
            throw new InvalidDataException( ErrorText.ThematicBreaksBelongBetweenBlocks );
        }

        return Insert( source, anchor, rule );
    }

    private static SourceStructureResult SplitParagraph( string source, SourceElement paragraph, int caret, string rule, string prefix )
    {
        if ( caret == paragraph.OpenEnd )
            return Insert( source, paragraph.Start, rule );
        if ( caret == paragraph.CloseStart )
            return Insert( source, paragraph.End, rule );
        var reopened = IdAttribute().Replace( source[ paragraph.Start .. paragraph.OpenEnd ], "" );
        var closing = "</" + prefix + HtmlTags.Paragraph + ">";
        return Insert( source, caret, closing + rule + reopened, closing.Length + rule.Length );
    }

    private static SourceStructureResult Insert( string source, int offset, string markup, int? caretAfter = null )
    {
        var result = source[ .. offset ] + markup + source[ offset .. ];
        SourceBuffer.ValidateXhtml( result );
        var caret = offset + ( caretAfter ?? markup.Length );
        return new( result, caret, caret );
    }

    [ GeneratedRegex( @"\s+id\s*=\s*(""[^""]*""|'[^']*')" ) ]
    private static partial Regex IdAttribute();
}

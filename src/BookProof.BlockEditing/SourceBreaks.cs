using Vipl.BookProof.BlockEditing.Localization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.BlockEditing;

/// <summary>
/// Inserts a thematic break, or another block such as a generated bibliography, at a block boundary. A caret inside
/// paragraph text splits the paragraph: the first part keeps every attribute, the second keeps all of them except the ID,
/// and the block goes between them. A caret between blocks of the body or a sectioning container inserts the block there.
/// Headings, lists, tables and other containers refuse.
/// </summary>
public static partial class SourceBreaks
{
    public static SourceStructureResult InsertThematicBreak( string source, int anchor, int active, CancellationToken ct = default ) =>
        InsertBlock( source, anchor, active, prefix => "<" + prefix + HtmlTags.HorizontalRule + "/>",
            new( BlockEditingErrors.PlaceTheCaretWhereTheThematicBreakGoes, BlockEditingErrors.ThematicBreaksBelongBetweenBlocks ), ct );

    /// <summary>The refusals of a block insertion: a selection instead of a caret, and a caret where the block cannot go.</summary>
    public sealed record BlockPlacement( string CaretRequired, string Misplaced );

    /// <summary>
    /// Inserts the block markup at the caret as <see cref="InsertThematicBreak"/> places a break: between blocks of the body or a
    /// sectioning container, or splitting the paragraph that holds the caret. <paramref name="markup"/> receives the namespace
    /// prefix of the container, empty for the default XHTML namespace.
    /// </summary>
    public static SourceStructureResult InsertBlock( string source, int anchor, int active, Func<string, string> markup, BlockPlacement placement, CancellationToken ct )
        => InsertBlock( source, SourceStructure.ReadRange( source, anchor, active, ct ), anchor, active, markup, placement );

    public static SourceStructureResult InsertBlock( string source, SourceElement[] elements, int anchor, int active, Func<string, string> markup, BlockPlacement placement )
    {
        if ( anchor != active )
        {
            throw new InvalidDataException( placement.CaretRequired );
        }

        // The innermost element whose content holds the caret; an element that starts at the caret is a following sibling.
        var container = elements.Where( element => !element.Empty && element.OpenEnd <= anchor && anchor <= element.CloseStart ).MaxBy( element => element.Depth );
        if ( container is null || container.Namespace != XmlNamespaces.Xhtml || !( container.InBody || container.Local == HtmlTags.Body ) )
        {
            throw new InvalidDataException( placement.Misplaced );
        }

        var prefix = container.Name[ .. ( container.Name.IndexOf( ':' ) + 1 ) ];
        var block = markup( prefix );
        if ( container.Local == HtmlTags.Paragraph )
            return SplitParagraph( source, container, anchor, block, prefix );
        return !HtmlGrammar.ThematicBreakParents.Contains( container.Local )
            ? throw new InvalidDataException( placement.Misplaced )
            : Insert( source, anchor, block );
    }

    private static SourceStructureResult SplitParagraph( string source, SourceElement paragraph, int caret, string block, string prefix )
    {
        if ( caret == paragraph.OpenEnd )
            return Insert( source, paragraph.Start, block );
        if ( caret == paragraph.CloseStart )
            return Insert( source, paragraph.End, block );
        var reopened = IdAttribute().Replace( source[ paragraph.Start .. paragraph.OpenEnd ], "" );
        var closing = "</" + prefix + HtmlTags.Paragraph + ">";
        return Insert( source, caret, closing + block + reopened, closing.Length + block.Length );
    }

    private static SourceStructureResult Insert( string source, int offset, string markup, int? caretAfter = null )
    {
        var result = source[ .. offset ] + markup + source[ offset .. ];
        SourceText.ValidateXhtml( result );
        var caret = offset + ( caretAfter ?? markup.Length );
        return new( result, caret, caret );
    }

    [ GeneratedRegex( """\s+id\s*=\s*("[^"]*"|'[^']*')""" ) ]
    private static partial Regex IdAttribute();
}

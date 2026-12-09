using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// Structure checks and source rewriting the rules share. Every rewrite produces the replacement for one exact source range and
/// keeps all markup it does not mean to change, so a proposal's result is well-formed whichever other proposals are accepted.
/// </summary>
internal static class HeuristicMarkup
{
    /// <summary>
    /// The block after <paramref name="first"/> when both are non-empty running-text paragraphs (or text divisions), only white
    /// space separates them, the editor's paragraph merge accepts the pair and no link targets the second block's ID. Two such
    /// blocks can join without crossing a heading, note, list, table, quotation or link target.
    /// </summary>
    internal static HeuristicTextBlock? SplitContinuation( HeuristicDocumentModel document, HeuristicTextBlock first, HeuristicBookContext context )
    {
        if ( !Joinable( first ) || document.BlockAt( document.NextSibling( first.Index ) ) is not { } second || !Joinable( second ) )
            return null;
        if ( !document.OnlySpaceBetween( first.Element.End, second.Element.Start ) || context.Targets( document.Path, second.Element.Id ) )
            return null;

        return document.Parent( first.Index ) is { } parent && SourceParagraphKeys.CompatibleMerge( document.Elements, parent, first.Element, second.Element ) ? second : null;

        static bool Joinable( HeuristicTextBlock block ) => block is { RunningText: true, IsLine: true, IsBlank: false, HasOpaqueMarkup: false };
    }

    /// <summary>
    /// The markup to keep from the source between a line-end hyphen and its continuation in the next block: closing and opening
    /// inline tags, empty anchors and page markers stay, white space and line breaks go. Text, comments or an element with
    /// content, such as a note reference, make the segment impossible to bridge.
    /// </summary>
    internal static string? Bridge( HeuristicDocumentModel document, int start, int end )
    {
        var source = document.Source;
        var kept = new StringBuilder();
        for ( var offset = start; offset < end; )
        {
            if ( source[ offset ] != '<' )
            {
                if ( !HeuristicDocumentModel.IsXmlSpace( source[ offset ] ) )
                    return null;
                offset ++;
                continue;
            }

            if ( source.AsSpan( offset ).StartsWith( "</" ) )
            {
                var tagEnd = SourceFormatting.TagEnd( source, offset );
                kept.Append( source, offset, tagEnd - offset );
                offset = tagEnd;
                continue;
            }

            if ( !document.TryElementAt( offset, out var element ) )
                return null;
            if ( element.Local == HtmlTags.LineBreak )
            {
                if ( element.AttributeCount > 0 )
                    return null;
                offset = element.End;
                continue;
            }

            if ( element.End > end )
            {
                kept.Append( source, element.Start, element.OpenEnd - element.Start );
                offset = element.OpenEnd;
                continue;
            }

            if ( !element.IsPageMarker && HasText( source, element ) )
                return null;
            kept.Append( source, element.Start, element.End - element.Start );
            offset = element.End;
        }

        return kept.ToString();
    }

    /// <summary>The element under another name, with its attributes, content and namespace prefix unchanged.</summary>
    internal static string Rename( string source, SourceElement element, string local )
    {
        var name = Prefix( element ) + local;
        var opening = "<" + name + source[ ( element.NameStart + element.Name.Length ) .. element.OpenEnd ];
        return element.Empty ? opening : opening + source[ element.OpenEnd .. element.CloseStart ] + "</" + name + ">";
    }

    /// <summary>
    /// A proposal that turns a whole block into a heading of the given level, with its attributes, content and namespace prefix
    /// unchanged, graded by its evidence.
    /// </summary>
    internal static HeuristicProposal HeadingProposal( HeuristicRule rule, HeuristicAction action, HeuristicDocumentModel document, HeuristicTextBlock block, int level,
        IReadOnlyCollection<HeuristicEvidence> evidence )
    {
        var element = block.Element;
        var source = document.Source;
        return new( rule,
            action,
            document.Path,
            element.Start,
            element.End - element.Start,
            source[ element.Start .. element.End ],
            Rename( source, element, HtmlGrammar.Headings[ level - 1 ] ),
            HeuristicEvidence.Grade( evidence ),
            [ .. evidence ],
            block.VisibleText,
            level );
    }

    /// <summary>A thematic break that keeps every attribute of the replaced block except its class, which becomes the given one.</summary>
    internal static string ThematicBreak( string source, SourceElement element, string className )
    {
        var attributes = element.Attributes
            .Where( attribute => !IsClass( attribute ) )
            .Select( attribute => " " + source[ attribute.Start .. attribute.End ] );
        var classAttribute = className.Trim() is { Length: > 0 } stated ? $" {MarkupAttributes.Class}=\"{XmlSyntax.EscapeAttribute( stated )}\"" : "";
        return "<" + Prefix( element ) + HtmlTags.HorizontalRule + string.Concat( attributes ) + classAttribute + "/>";
    }

    /// <summary>The element with its tags and attributes unchanged and the given text as its only content.</summary>
    internal static string ReplaceContent( string source, SourceElement element, string text ) =>
        source[ element.Start .. element.OpenEnd ] + XmlSyntax.EscapeText( text ) + source[ element.CloseStart .. element.End ];

    /// <summary>
    /// The element's opening tag with one inline style declaration set: added to its style attribute after the declarations it
    /// keeps, in the attribute's own quotes, or as a new style attribute at the end of the tag.
    /// </summary>
    internal static string WithInlineStyle( string source, SourceElement element, string property, string value )
    {
        var opening = source[ element.Start .. element.OpenEnd ];
        var declaration = new InlineDeclaration( property, value, false );
        if ( element.Attributes.FirstOrDefault( attribute => attribute is { Local: MarkupAttributes.Style, Namespace.Length: 0 } ) is not { } style )
        {
            var close = element.Empty ? opening.Length - 2 : opening.Length - 1;
            var assignment = " " + MarkupAttributes.Style + "=\"" + XmlSyntax.EscapeQuoted( InlineStyle.Serialize( [ declaration ] ), '"' ) + "\"";
            return opening[ .. close ] + assignment + opening[ close .. ];
        }

        List<InlineDeclaration> declarations = [ .. InlineStyle.Parse( style.Value ) ];
        InlineStyle.Apply( declarations, [], declaration );
        var quote = source[ style.ValueStart - 1 ];
        var valueStart = style.ValueStart - element.Start;
        return opening[ .. valueStart ] + XmlSyntax.EscapeQuoted( InlineStyle.Serialize( declarations ), quote ) + opening[ ( valueStart + style.ValueLength ) .. ];
    }

    /// <summary>Where the white space before an element starts when a tag precedes it, so removing both leaves no empty line.</summary>
    internal static int SpaceBefore( string source, int start )
    {
        var first = start;
        while ( first > 0 && HeuristicDocumentModel.IsXmlSpace( source[ first - 1 ] ) )
        {
            first --;
        }

        return first > 0 && source[ first - 1 ] == '>' ? first : start;
    }

    private static bool IsClass( SourceAttribute attribute ) => attribute is { Local: MarkupAttributes.Class, Namespace.Length: 0 };

    internal static string Prefix( SourceElement element ) => element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ];

    private static bool HasText( string source, SourceElement element )
    {
        if ( element.Empty )
            return false;

        for ( var offset = element.OpenEnd; offset < element.CloseStart; offset ++ )
        {
            if ( source[ offset ] == '<' )
            {
                offset = SourceFormatting.TagEnd( source, offset ) - 1;
            }
            else if ( !HeuristicDocumentModel.IsXmlSpace( source[ offset ] ) )
            {
                return true;
            }
        }

        return false;
    }
}

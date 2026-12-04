using System.Globalization;

namespace Vipl.BookProof.Core;

public static partial class SourceParagraphKeys
{
    private static SourceStructureResult BreakCollapsed( string source, SourceElement[] elements, SourceElement block, SourceElement[] inline, int caret,
        bool soft, CancellationToken ct )
    {
        if ( block.Local == HtmlTags.Preformatted )
        {
            var newline = source.Contains( "\r\n", StringComparison.Ordinal ) ? "\r\n" : "\n";
            return InsertAt( source, caret, newline, caret + newline.Length );
        }
        var parent = ParentOf( elements, block ) ?? throw Refused();
        if ( parent.Namespace != XmlNamespaces.Xhtml )
        {
            throw Refused();
        }
        var end = AdvanceThroughClosings( inline, caret );
        if ( soft )
        {
            if ( end != caret && inline.Any( item => item.Local == HtmlTags.Anchor && item.End <= end ) )
            {
                caret = end;
            }
            return LineBreakAt( source, block, caret );
        }
        caret = end;
        inline = InlineAt( elements, block, caret );
        var atStart = caret == block.OpenEnd || inline.Length > 0 && OpensAt( inline, block.OpenEnd, caret );
        var empty = IsEmptyText( source, elements, block );
        if ( atStart )
        {
            caret = block.OpenEnd;
            inline = [];
        }

        if ( HtmlGrammar.Headings.Contains( block.Local ) )
        {
            if ( empty )
                return RenameEmptyHeading( source, block );
            if ( atStart || caret == block.CloseStart )
                return InsertBlock( source, block, atStart ? block.Start : block.End, HtmlTags.Paragraph );
        }
        if ( block.Local == HtmlTags.DescriptionTerm && caret == block.CloseStart )
            return InsertBlock( source, block, block.End, HtmlTags.DescriptionDetail );
        if ( block.Local is HtmlTags.Caption or HtmlTags.FigureCaption )
            return LineBreakAt( source, block, caret );
        if ( empty && ( block.Local == HtmlTags.Paragraph && parent.Local == HtmlTags.Blockquote ||
            block.Local == HtmlTags.DescriptionDetail && parent.Local == HtmlTags.DescriptionList ) &&
            IsLast( elements, parent, block ) && XmlSpaces( source.AsSpan( block.End, parent.CloseStart - block.End ) ) )
            return ExitEmpty( source, parent, block, removeOwner: false, "" );

        var listItem = block.Local == HtmlTags.ListItem ? block : block.Local == HtmlTags.Paragraph && parent.Local == HtmlTags.ListItem ? parent : null;
        if ( listItem is not null )
            return BreakListItem( source, elements, block, inline, caret, listItem, ct );

        if ( HtmlGrammar.Paragraphs.Contains( block.Local ) || block.Local is HtmlTags.DescriptionTerm or HtmlTags.DescriptionDetail )
        {
            return SplitUnit( source, inline.Prepend( block ), caret );
        }
        if ( HtmlGrammar.ContextParagraphContainers.Contains( block.Local ) )
        {
            if ( elements.Any( item => block.Depth < item.Depth && block.OpenEnd <= item.Start && item.End <= block.CloseStart &&
                ( HtmlGrammar.DesignBlocks.Contains( item.Local ) || HtmlGrammar.ContextParagraphContainers.Contains( item.Local ) ) ) )
            {
                throw Refused();
            }
            return WrapContainerText( source, block, inline, caret );
        }
        throw Refused();
    }

    private static SourceStructureResult BreakListItem( string source, SourceElement[] elements, SourceElement block, SourceElement[] inline, int caret,
        SourceElement item, CancellationToken ct )
    {
        var list = ParentOf( elements, item );
        if ( list?.Local is not ( HtmlTags.OrderedList or HtmlTags.UnorderedList ) || list.Namespace != XmlNamespaces.Xhtml )
        {
            throw Refused();
        }
        var siblings = elements.Where( child => child.Depth == item.Depth && list.OpenEnd <= child.Start && child.End <= list.CloseStart ).ToArray();
        var empty = IsEmptyText( source, elements, item, allowParagraph: true );
        var reversed = list.Local == HtmlTags.OrderedList && list.Attribute( MarkupAttributes.Reversed, "" ) is not null;
        var stabilize = reversed && list.Attribute( MarkupAttributes.Start, "" ) is null
            ? " " + MarkupAttributes.Start + "=\"" + siblings.Length.ToString( CultureInfo.InvariantCulture ) + "\"" : "";
        if ( empty && siblings.LastOrDefault() == item && XmlSpaces( source.AsSpan( item.End, list.CloseStart - item.End ) ) )
        {
            if ( ParentOf( elements, list )?.Local == HtmlTags.ListItem )
                return SourceLists.Apply( source, caret, caret, ListEdit.Outdent, ct );
            return ExitEmpty( source, list, item, siblings.Length == 1 && list.AttributeCount == 0, stabilize );
        }
        var lineage = inline.Prepend( block );
        if ( item != block )
        {
            lineage = lineage.Prepend( item );
        }
        var split = SplitUnit( source, lineage, caret );
        if ( stabilize.Length == 0 )
            return split;
        return InsertAt( split.Text, list.OpenEnd - 1, stabilize, split.Active + stabilize.Length );
    }

    private static bool IsLast( SourceElement[] elements, SourceElement parent, SourceElement block ) =>
        !elements.Any( item => item.Depth == block.Depth && block.End <= item.Start && item.End <= parent.CloseStart );

    private static bool IsEmptyText( string source, SourceElement[] elements, SourceElement block, bool allowParagraph = false )
    {
        var content = block.OpenEnd;
        foreach ( var item in elements.Where( child => block.Depth < child.Depth && block.OpenEnd <= child.Start && child.End <= block.CloseStart ) )
        {
            if ( item.Attributes.Length != 0 || item.Namespace != XmlNamespaces.Xhtml ||
                !HtmlGrammar.EditableInline.Contains( item.Local ) && !( allowParagraph && item.Local == HtmlTags.Paragraph ) ||
                item.Start < content || !XmlSpaces( source.AsSpan( content, item.Start - content ) ) )
                return false;
            if ( !XmlSpaces( source.AsSpan( item.OpenEnd, item.CloseStart - item.OpenEnd ) ) )
                return false;
            content = item.End;
        }
        return XmlSpaces( source.AsSpan( content, block.CloseStart - content ) );
    }

    private static int AdvanceThroughClosings( SourceElement[] inline, int offset )
    {
        foreach ( var item in inline.Reverse() )
        {
            if ( item.CloseStart == offset )
            {
                offset = item.End;
            }
        }
        return offset;
    }

    private static bool OpensAt( SourceElement[] inline, int start, int end )
    {
        foreach ( var item in inline )
        {
            if ( item.Start != start )
                return false;
            start = item.OpenEnd;
        }
        return start == end;
    }

    private static SourceStructureResult LineBreakAt( string source, SourceElement block, int caret )
    {
        var markup = "<" + NameIn( block, HtmlTags.LineBreak ) + "/>";
        return InsertAt( source, caret, markup, caret + markup.Length );
    }

    private static SourceStructureResult InsertBlock( string source, SourceElement basis, int offset, string tag )
    {
        var name = NameIn( basis, tag );
        var opening = "<" + name + ">";
        return InsertAt( source, offset, opening + Closed( name ), offset + opening.Length );
    }

    private static SourceStructureResult RenameEmptyHeading( string source, SourceElement heading )
    {
        var opening = StartTag( source, heading, HtmlTags.Paragraph, _ => true );
        var output = source[ .. heading.Start ] + opening + source[ heading.OpenEnd .. heading.CloseStart ] +
            Closed( NameIn( heading, HtmlTags.Paragraph ) ) + source[ heading.End .. ];
        SourceBuffer.ValidateXhtml( output );
        var caret = heading.Start + opening.Length;
        return new( output, caret, caret );
    }

    private static SourceStructureResult ExitEmpty( string source, SourceElement owner, SourceElement item, bool removeOwner, string stabilize )
    {
        if ( item.Attributes.Any( attribute => !CanTransfer( item, attribute ) && attribute.Local != MarkupAttributes.Value && !IsIdentity( attribute ) ) )
        {
            throw Refused();
        }
        var prefix = removeOwner ? source[ .. owner.Start ] :
                    source[ .. ( owner.OpenEnd - 1 ) ] + stabilize + source[ ( owner.OpenEnd - 1 ) .. item.Start ] + source[ item.End .. owner.End ];
        var opening = StartTag( source, item, HtmlTags.Paragraph, attribute => attribute.Local != MarkupAttributes.Value );
        var output = prefix + opening + Closed( NameIn( item, HtmlTags.Paragraph ) ) + source[ owner.End .. ];
        SourceBuffer.ValidateXhtml( output );
        var caret = prefix.Length + opening.Length;
        return new( output, caret, caret );
    }

    private static SourceStructureResult WrapContainerText( string source, SourceElement owner, SourceElement[] inline, int caret )
    {
        var name = NameIn( owner, HtmlTags.Paragraph );
        var opening = "<" + name + ">";
        var closing = Closed( name );
        var splitMarkup = string.Concat( inline.Reverse().Select( item => Closed( item.Name ) ) ) + closing + opening +
            string.Concat( inline.Select( item => Reopen( source, item ) ) );
        var result = source[ .. owner.OpenEnd ] + opening + source[ owner.OpenEnd .. caret ] + splitMarkup + source[ caret .. owner.CloseStart ] + closing + source[ owner.CloseStart .. ];
        SourceBuffer.ValidateXhtml( result );
        var position = caret + opening.Length + splitMarkup.Length;
        return new( result, position, position );
    }

    private static SourceStructureResult SplitUnit( string source, IEnumerable<SourceElement> lineage, int caret )
    {
        var parts = lineage.ToArray();
        var split = string.Concat( parts.Reverse().Select( item => Closed( item.Name ) ) ) + string.Concat( parts.Select( item => Reopen( source, item ) ) );
        return InsertAt( source, caret, split, caret + split.Length );
    }

    private static string Reopen( string source, SourceElement element ) => StartTag( source, element, element.Local, attribute => CanTransfer( element, attribute ) );

    private static bool CanTransfer( SourceElement element, SourceAttribute attribute ) => attribute.Namespace == XmlNamespaces.Xmlns ||
        attribute.Namespace == XmlNamespaces.Xml && attribute.Local is MarkupAttributes.Lang or MarkupAttributes.Space ||
        attribute.Namespace.Length == 0 && ( attribute.Local is MarkupAttributes.Class or MarkupAttributes.Lang or MarkupAttributes.Style or MarkupAttributes.Direction or MarkupAttributes.Title ||
            element.Local == HtmlTags.Anchor && attribute.Local is MarkupAttributes.Href or MarkupAttributes.Rel );

    private static string StartTag( string source, SourceElement element, string local, Func<SourceAttribute, bool> retain )
    {
        var opening = source[ element.Start .. element.OpenEnd ];
        foreach ( var attribute in element.Attributes.Where( item => !retain( item ) ).Reverse() )
        {
            opening = opening.Remove( attribute.Start - element.Start, attribute.End - attribute.Start );
        }
        var start = element.NameStart - element.Start;
        return opening.Remove( start, element.Name.Length ).Insert( start, NameIn( element, local ) );
    }
}

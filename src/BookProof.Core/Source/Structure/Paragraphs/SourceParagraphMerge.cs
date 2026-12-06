namespace Vipl.BookProof.Core;

public static partial class SourceParagraphKeys
{
    public static SourceStructureResult? Merge( string source, int blockStart, bool backward, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, blockStart, blockStart, ct );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var block = elements.FirstOrDefault( item => item.Start == blockStart && item is { InBody: true, Namespace: XmlNamespaces.Xhtml } );
        if ( block is null || block.Local is not ( HtmlTags.Paragraph or HtmlTags.ListItem ) || block.Empty )
        {
            throw new InvalidDataException( ErrorText.DesignParagraphMergeUnavailable );
        }
        var parent = ParentOf( elements, block );
        if ( parent is null )
            return null;

        var siblings = elements.Where( item => item.Depth == block.Depth && parent.OpenEnd <= item.Start && item.End <= parent.CloseStart ).ToArray();
        var index = Array.IndexOf( siblings, block );
        var neighbor = index + ( backward ? - 1 : 1 );
        if ( neighbor < 0 || neighbor >= siblings.Length )
            return null;
        var left = siblings[ Math.Min( index, neighbor ) ];
        var right = siblings[ Math.Max( index, neighbor ) ];
        if ( !CompatibleMerge( elements, parent, left, right ) || !XmlSpaces( source.AsSpan( left.End, right.Start - left.End ) ) )
        {
            throw new InvalidDataException( ErrorText.DesignParagraphMergeUnavailable );
        }

        var identity = IdentityAnchor( source, right );
        var merged = source[ .. left.CloseStart ] + identity + source[ right.OpenEnd .. right.CloseStart ] + source[ left.CloseStart .. left.End ] + source[ right.End .. ];
        SourceBuffer.ValidateXhtml( merged );
        var caret = left.CloseStart;
        return new( merged, caret, caret );
    }

    private static SourceElement? ParentOf( SourceElement[] elements, SourceElement child ) =>
        elements.LastOrDefault( candidate => candidate.Depth == child.Depth - 1 && candidate.OpenEnd <= child.Start && child.End <= candidate.CloseStart );

    /// <summary>
    /// Whether two adjacent sibling blocks can become one: the same XHTML paragraph or list item, neither a note nor a note
    /// reference, and every attribute of the second apart from its IDs stated alike on the first.
    /// </summary>
    internal static bool CompatibleMerge( IReadOnlyList<SourceElement> elements, SourceElement parent, SourceElement left, SourceElement right ) =>
        left.Namespace == XmlNamespaces.Xhtml && left.Namespace == right.Namespace && left.Local == right.Local && !left.Empty && !right.Empty &&
        !left.IsSemanticReference && !right.IsSemanticReference && !left.IsNote && !right.IsNote &&
        ( left.Local != HtmlTags.ListItem || parent is { Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.OrderedList or HtmlTags.UnorderedList } ) &&
        right.Attributes.Where( attribute => !IsIdentity( attribute ) ).All( attribute => left.Attribute( attribute.Local, attribute.Namespace ) == attribute.Value ) &&
        ( left.Local != HtmlTags.ListItem || !elements.Any( item => left.Start < item.Start && item.Start < right.End &&
                                                                    item is { Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.OrderedList or HtmlTags.UnorderedList } ) );

    private static bool XmlSpaces( ReadOnlySpan<char> text )
    {
        foreach ( var character in text )
        {
            if ( character is not ( ' ' or '\t' or '\r' or '\n' ) )
                return false;
        }
        return true;
    }

    private static bool IsIdentity( SourceAttribute attribute ) =>
        attribute is { Local: MarkupAttributes.Id, Namespace: "" or XmlNamespaces.Xml };

    /// <summary>An empty span carrying a block's IDs, so links to the block keep working after it joins another; empty without IDs.</summary>
    internal static string IdentityAnchor( string source, SourceElement block )
    {
        var attributes = block.Attributes.Where( IsIdentity ).ToArray();
        if ( attributes.Length == 0 )
            return "";
        var prefix = block.Name[ .. ( block.Name.IndexOf( ':' ) + 1 ) ];
        var name = prefix + HtmlTags.Span;
        return "<" + name + string.Concat( attributes.Select( item => " " + source[ item.Start .. item.End ] ) ) + "></" + name + ">";
    }
}

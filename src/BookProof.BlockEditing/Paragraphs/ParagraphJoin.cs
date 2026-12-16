namespace Vipl.BookProof.BlockEditing;

/// <summary>Compatibility and preserved identity for adjacent XHTML blocks in Design edits and OCR preparation.</summary>
public static class ParagraphJoin
{
    /// <summary>
    /// Whether two adjacent sibling blocks can become one: the same XHTML paragraph or list item, neither a note nor a note
    /// reference, and every attribute of the second apart from its IDs stated alike on the first.
    /// </summary>
    public static bool CompatibleMerge( IReadOnlyList<SourceElement> elements, SourceElement parent, SourceElement left, SourceElement right ) =>
        left.Namespace == XmlNamespaces.Xhtml && left.Namespace == right.Namespace && left.Local == right.Local && !left.Empty && !right.Empty &&
        !left.IsSemanticReference && !right.IsSemanticReference && !left.IsNote && !right.IsNote &&
        ( left.Local != HtmlTags.ListItem || parent is { Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.OrderedList or HtmlTags.UnorderedList } ) &&
        right.Attributes.Where( attribute => !IsIdentity( attribute ) ).All( attribute => left.Attribute( attribute.Local, attribute.Namespace ) == attribute.Value ) &&
        ( left.Local != HtmlTags.ListItem || !elements.Any( item => left.Start < item.Start && item.Start < right.End &&
                                                                    item is { Namespace: XmlNamespaces.Xhtml, Local: HtmlTags.OrderedList or HtmlTags.UnorderedList } ) );

    public static bool IsIdentity( SourceAttribute attribute ) =>
        attribute is { Local: MarkupAttributes.Id, Namespace: "" or XmlNamespaces.Xml };

    /// <summary>An empty span carrying a block's IDs, so links to the block keep working after it joins another; empty without IDs.</summary>
    public static string IdentityAnchor( string source, SourceElement block )
    {
        var attributes = block.Attributes.Where( IsIdentity ).ToArray();
        if ( attributes.Length == 0 )
            return "";
        var prefix = block.Name[ .. ( block.Name.IndexOf( ':' ) + 1 ) ];
        var name = prefix + HtmlTags.Span;
        return "<" + name + string.Concat( attributes.Select( item => " " + source[ item.Start .. item.End ] ) ) + "></" + name + ">";
    }
}

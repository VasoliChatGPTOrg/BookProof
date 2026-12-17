using System.Globalization;
using System.Xml.Linq;
using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

/// <summary>
/// Owns list grouping and nesting; all mutations stay on the caller's private XML tree. Runs of nodes are read-only lists,
/// which LINQ to XML enumerates as one content argument instead of receiving a node array as its object array.
/// </summary>
internal static class ListStructure
{
    private sealed record ListRange( XElement[] Items, ImmutableArray<long> Ordinals, int First, int Last );

    private static readonly XNamespace Xhtml = XmlNamespaces.Xhtml;

    internal static bool IsList( XElement element ) => element.Name.Namespace == Xhtml && element.Name.LocalName is HtmlTags.OrderedList or HtmlTags.UnorderedList;

    internal static XElement[] ItemsOf( XElement list )
    {
        var items = list.Elements().ToArray();
        return items.Any( element => element.Name != Xhtml + HtmlTags.ListItem )
            ? throw new InvalidDataException( BlockEditingErrors.ListContainsUnsupportedChildren )
            : items;
    }

    internal static XElement Create( XElement[] paragraphs, string tag )
    {
        var nodes = Between( paragraphs[ 0 ], paragraphs[ ^ 1 ] );
        if ( nodes.OfType<XText>().Any( text => !string.IsNullOrWhiteSpace( text.Value ) ) )
        {
            throw new InvalidDataException( BlockEditingErrors.SelectAdjacentParagraphsOrListItems );
        }
        var list = new XElement( Xhtml + tag );
        paragraphs[ 0 ].AddBeforeSelf( list );
        foreach ( var node in nodes )
        {
            node.Remove();
            list.Add( node is XElement element ? new XElement( Xhtml + HtmlTags.ListItem, element ) : node );
        }
        return list;
    }

    internal static void Apply( XElement list, XElement[] selected, ListEdit edit, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        switch ( edit )
        {
            case ListEdit.Indent:
                Indent( list, selected );
                break;
            case ListEdit.Outdent:
                Outdent( list, selected );
                break;
            case ListEdit.Ordered:
                ChangeType( list, selected, HtmlTags.OrderedList );
                break;
            case ListEdit.Unordered:
                ChangeType( list, selected, HtmlTags.UnorderedList );
                break;
            default:
                // SourceLists.Apply refuses a value outside the enum before the tree is opened.
                throw new ArgumentOutOfRangeException( nameof( edit ) );
        }
    }

    private static void ChangeType( XElement list, XElement[] selected, string tag )
    {
        if ( list.Name.LocalName == tag )
        {
            Split( list, selected, null );
            return;
        }
        if ( selected.Length != ItemsOf( list ).Length )
        {
            Split( list, selected, tag );
            return;
        }
        list.Name = Xhtml + tag;
        if ( tag == HtmlTags.UnorderedList )
        {
            ClearOrderedAttributes( list );
            foreach ( var item in selected )
            {
                item.SetAttributeValue( MarkupAttributes.Value, null );
            }
        }
        else
        {
            list.SetAttributeValue( MarkupAttributes.Type, null );
        }
    }

    /// <summary>Retains the list identity on one neutral container while selected and untouched groups get their own levels.</summary>
    private static void Split( XElement list, XElement[] selected, string? selectedTag )
    {
        var ( items, ordinals, first, last ) = CaptureRange( list, selected );
        var name = list.Name;
        var reversed = list.Attribute( MarkupAttributes.Reversed ) is not null;
        var type = ( string? ) list.Attribute( MarkupAttributes.Type );
        var nodes = list.Nodes().ToArray();
        var begin = Array.IndexOf( nodes, selected[ 0 ] );
        var finish = Array.IndexOf( nodes, selected[ ^ 1 ] ) + 1;
        list.RemoveNodes();
        list.Name = Xhtml + HtmlTags.Div;
        ClearOrderedAttributes( list );
        AppendGroup( list, nodes[ .. begin ], name, first > 0 ? ordinals[ 0 ] : null, reversed, type );
        IReadOnlyList<XNode> selectedNodes = nodes[ begin .. finish ];
        if ( selectedTag is null )
        {
            list.Add( selectedNodes.SelectMany( UnlistNode ) );
        }
        else
        {
            var selectedList = NewList( Xhtml + selectedTag, selectedTag == HtmlTags.OrderedList ? 1 : null, false );
            if ( selectedTag == HtmlTags.UnorderedList )
            {
                foreach ( var item in selected )
                {
                    item.SetAttributeValue( MarkupAttributes.Value, null );
                }
            }
            selectedList.Add( selectedNodes );
            list.Add( selectedList );
        }
        AppendGroup( list, nodes[ finish .. ], name, last + 1 < items.Length ? ordinals[ last + 1 ] : null, reversed, type );
    }

    private static void AppendGroup( XElement container, IReadOnlyList<XNode> nodes, XName name, long? start, bool reversed, string? type )
    {
        if ( !nodes.OfType<XElement>().Any() )
        {
            container.Add( nodes );
            return;
        }
        var list = NewList( name, start, reversed, type );
        list.Add( nodes );
        container.Add( list );
    }

    private static XElement NewList( XName name, long? start, bool reversed, string? type = null )
    {
        var list = new XElement( name );
        if ( name.LocalName != HtmlTags.OrderedList )
            return list;
        if ( start is not null )
        {
            list.SetAttributeValue( MarkupAttributes.Start, start.Value.ToString( CultureInfo.InvariantCulture ) );
        }
        if ( reversed )
        {
            list.SetAttributeValue( MarkupAttributes.Reversed, "" );
        }
        list.SetAttributeValue( MarkupAttributes.Type, type );
        return list;
    }

    internal static XElement? UnwrappedParagraph( XElement item )
    {
        if ( item.Attributes().Any( attribute => attribute.Name != MarkupAttributes.Value ) )
            return null;
        var nodes = item.Nodes().Where( node => node is not XText text || !string.IsNullOrWhiteSpace( text.Value ) ).ToArray();
        return nodes is [ XElement paragraph ] && paragraph.Name == Xhtml + HtmlTags.Paragraph ? paragraph : null;
    }

    private static IEnumerable<XNode> UnlistNode( XNode node )
    {
        if ( node is not XElement item )
            return [ node ];
        if ( UnwrappedParagraph( item ) is not null )
        {
            var content = item.Nodes().ToArray();
            item.RemoveNodes();
            return content;
        }
        item.SetAttributeValue( MarkupAttributes.Value, null );
        var hasBlocks = item.Elements().Any( element => element.Name.Namespace != Xhtml || !HtmlGrammar.Phrasing.Contains( element.Name.LocalName ) );
        item.Name = Xhtml + ( hasBlocks ? HtmlTags.Div : HtmlTags.Paragraph );
        if ( hasBlocks )
        {
            WrapInlineRuns( item );
        }
        return [ item ];
    }

    /// <summary>Keeps a list item's own text editable when another list becomes its block child.</summary>
    private static void WrapInlineRuns( XElement item )
    {
        var nodes = item.Nodes().ToArray();
        item.RemoveNodes();
        var inline = new List<XNode>();
        foreach ( var node in nodes )
        {
            if ( node is XElement element && ( element.Name.Namespace != Xhtml || !HtmlGrammar.Phrasing.Contains( element.Name.LocalName ) ) )
            {
                Flush();
                item.Add( node );
            }
            else
            {
                inline.Add( node );
            }
        }
        Flush();
        return;

        void Flush()
        {
            if ( inline.Count == 0 )
                return;
            if ( inline.All( node => node is XText text && string.IsNullOrWhiteSpace( text.Value ) || node is XComment ) )
            {
                item.Add( inline );
            }
            else
            {
                item.Add( new XElement( Xhtml + HtmlTags.Paragraph, inline ) );
            }
            inline.Clear();
        }
    }

    private static void Indent( XElement list, XElement[] selected )
    {
        var previous = selected[ 0 ].ElementsBeforeSelf().LastOrDefault();
        if ( previous is null )
        {
            throw new InvalidDataException( BlockEditingErrors.FirstListItemCannotBeIndented );
        }
        var nested = previous.Elements().LastOrDefault();
        if ( nested is null || nested.Name != list.Name || !HasOnlyWhitespaceAfter( nested ) )
        {
            nested = new XElement( list.Name );
            previous.Add( nested );
        }
        ItemsOf( nested );
        var nodes = Between( selected[ 0 ], selected[ ^ 1 ] );
        Move( nodes, nested );
        WrapInlineRuns( previous );
    }

    private static void Outdent( XElement list, XElement[] selected )
    {
        if ( list.Parent is not { } parentItem || parentItem.Name != Xhtml + HtmlTags.ListItem )
        {
            Split( list, selected, null );
            return;
        }
        if ( parentItem.Parent is not { } outer || !IsList( outer ) || !HasOnlyWhitespaceAfter( list ) )
        {
            throw new InvalidDataException( BlockEditingErrors.ListOutdentRequiresTrailingNestedList );
        }
        var ( items, ordinals, first, last ) = CaptureRange( list, selected );
        IReadOnlyList<XNode> suffix = selected[ ^ 1 ].NodesAfterSelf().ToArray();
        foreach ( var node in suffix )
        {
            node.Remove();
        }
        var nodes = Between( selected[ 0 ], selected[ ^ 1 ] );
        foreach ( var node in nodes )
        {
            node.Remove();
        }
        parentItem.AddAfterSelf( nodes );
        if ( suffix.OfType<XElement>().Any() )
        {
            var nested = NewList( list.Name,
                last + 1 < items.Length ? ordinals[ last + 1 ] : null,
                list.Attribute( MarkupAttributes.Reversed ) is not null,
                ( string? ) list.Attribute( MarkupAttributes.Type ) );
            nested.Add( suffix );
            selected[ ^ 1 ].Add( nested );
        }
        else
        {
            selected[ ^ 1 ].Add( suffix );
        }
        if ( first == 0 )
        {
            list.Name = Xhtml + HtmlTags.Div;
            ClearOrderedAttributes( list );
        }
        else if ( list.Name.LocalName == HtmlTags.OrderedList )
        {
            list.SetAttributeValue( MarkupAttributes.Start, ordinals[ 0 ].ToString( CultureInfo.InvariantCulture ) );
        }
        WrapInlineRuns( parentItem );
        if ( suffix.OfType<XElement>().Any() )
        {
            WrapInlineRuns( selected[ ^ 1 ] );
        }
    }

    private static bool HasOnlyWhitespaceAfter( XElement element ) => element.NodesAfterSelf().All( node => node is XText text && string.IsNullOrWhiteSpace( text.Value ) );

    private static IReadOnlyList<XNode> Between( XElement first, XElement last ) => first.NodesAfterSelf().Prepend( first ).TakeWhile( node => node != last ).Append( last ).ToArray();

    private static void Move( IReadOnlyList<XNode> nodes, XElement target )
    {
        foreach ( var node in nodes )
        {
            node.Remove();
            target.Add( node );
        }
    }

    private static ImmutableArray<long> OrdinalsOf( XElement list, XElement[] items ) => ListNumbering.Ordinals(
        ( string? ) list.Attribute( MarkupAttributes.Start ),
        list.Attribute( MarkupAttributes.Reversed ) is not null,
        items.Select( item => ( string? ) item.Attribute( MarkupAttributes.Value ) ) );

    private static ListRange CaptureRange( XElement list, XElement[] selected )
    {
        var items = ItemsOf( list );
        return new( items, OrdinalsOf( list, items ), Array.IndexOf( items, selected[ 0 ] ), Array.IndexOf( items, selected[ ^ 1 ] ) );
    }

    private static void ClearOrderedAttributes( XElement element )
    {
        foreach ( var attribute in new[] { MarkupAttributes.Start, MarkupAttributes.Reversed, MarkupAttributes.Type } )
        {
            element.SetAttributeValue( attribute, null );
        }
    }
}

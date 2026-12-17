using System.Xml.Linq;
using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

public enum ListEdit
{
    Unordered, Ordered, Indent, Outdent
}

/// <summary>Semantic list edits in a private tree; surrounding source and archive resources stay independent.</summary>
public static class SourceLists
{
    private sealed record ListSelection( XElement? List, XElement[] Items );

    public static SourceStructureResult Apply( string source, int anchor, int active, ListEdit edit, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( !Enum.IsDefined( edit ) )
        {
            throw new ArgumentOutOfRangeException( nameof( edit ) );
        }
        SourceStructure.CheckRange( source, anchor, active, ct );
        using var tree = new XhtmlSourceEdit( source, ct );
        var selected = Resolve( tree, Math.Min( anchor, active ), Math.Max( anchor, active ) );
        var unlisting = selected.List?.Name.LocalName switch
        {
            HtmlTags.OrderedList => edit == ListEdit.Ordered,
            HtmlTags.UnorderedList => edit == ListEdit.Unordered,
            _ => false
        };
        var selection = tree.Capture( unlisting ? [ .. selected.Items.Select( item => ListStructure.UnwrappedParagraph( item ) ?? item ) ] : selected.Items,
            anchor, active );
        if ( selected.List is null )
        {
            if ( edit is ListEdit.Indent or ListEdit.Outdent )
            {
                throw new InvalidDataException( BlockEditingErrors.SelectListItemsToChangeNesting );
            }
            var first = XhtmlSourceEdit.Span( selected.Items[ 0 ] ).Start;
            var last = XhtmlSourceEdit.Span( selected.Items[ ^ 1 ] ).End;
            var list = ListStructure.Create( selected.Items, edit == ListEdit.Ordered ? HtmlTags.OrderedList : HtmlTags.UnorderedList );
            return tree.Complete( list, first, last, selection, ct );
        }
        var root = selected.List.AncestorsAndSelf().Last( ListStructure.IsList );
        var span = XhtmlSourceEdit.Span( root );
        ListStructure.Apply( selected.List, selected.Items, edit, ct );
        return tree.Complete( root, span.Start, span.End, selection, ct );
    }

    private static ListSelection Resolve( XhtmlSourceEdit tree, int start, int end )
    {
        var first = BlockAt( tree, start );
        var last = BlockAt( tree, end > start ? end - 1 : end );
        if ( first != last && tree.TextOffset( last, end ) == 0 )
        {
            last = last.ElementsBeforeSelf().LastOrDefault( IsEditableBlock ) ?? first;
        }
        if ( first.Name.LocalName == HtmlTags.ListItem && last.Name.LocalName == HtmlTags.ListItem )
        {
            var list = first.Ancestors().FirstOrDefault( element => ListStructure.IsList( element ) && last.Ancestors().Contains( element ) )
                ?? throw new InvalidDataException( BlockEditingErrors.SelectAdjacentParagraphsOrListItems );
            var firstItem = first.AncestorsAndSelf().Single( element => element.Parent == list );
            var lastItem = last.AncestorsAndSelf().Single( element => element.Parent == list );
            var items = ListStructure.ItemsOf( list );
            var begin = Array.IndexOf( items, firstItem );
            var finish = Array.IndexOf( items, lastItem );
            return new( list, items[ begin .. ( finish + 1 ) ] );
        }
        if ( first.Name.LocalName == HtmlTags.ListItem || last.Name.LocalName == HtmlTags.ListItem || first.Parent != last.Parent || first.Parent is not { } parent ||
            parent.Name.NamespaceName != XmlNamespaces.Xhtml || !AllowsList( parent.Name.LocalName ) )
        {
            throw new InvalidDataException( BlockEditingErrors.SelectAdjacentParagraphsOrListItems );
        }
        var siblings = parent.Elements().SkipWhile( element => element != first ).TakeWhile( element => element != last ).Append( last ).ToArray();
        return siblings.Any( element => !IsEditableBlock( element ) || element.Name.LocalName == HtmlTags.ListItem )
            ? throw new InvalidDataException( BlockEditingErrors.SelectAdjacentParagraphsOrListItems )
            : new( null, siblings );
    }

    private static XElement BlockAt( XhtmlSourceEdit tree, int offset )
    {
        var containing = tree.Document.Descendants()
            .Where( element => XhtmlSourceEdit.Span( element ) is { InBody: true } span && span.Start <= offset && span.End > offset )
            .OrderBy( element => XhtmlSourceEdit.Span( element ).End - XhtmlSourceEdit.Span( element ).Start )
            .ToArray();
        return containing.FirstOrDefault( element => element.Name is { NamespaceName: XmlNamespaces.Xhtml, LocalName: HtmlTags.ListItem } )
            ?? containing.FirstOrDefault( IsEditableBlock )
            ?? throw new InvalidDataException( BlockEditingErrors.SelectAdjacentParagraphsOrListItems );
    }

    private static bool IsEditableBlock( XElement element ) => element.Name.NamespaceName == XmlNamespaces.Xhtml &&
        ( element.Name.LocalName == HtmlTags.ListItem || HtmlGrammar.StyleBlocks.Contains( element.Name.LocalName ) );

    private static bool AllowsList( string tag ) => HtmlGrammar.FlowContainers.Contains( tag ) || tag is HtmlTags.Body or HtmlTags.Main;
}

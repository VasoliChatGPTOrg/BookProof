using AngleSharp.Dom;

namespace Vipl.BookProof.BookModel;

/// <summary>Shared DOM traversal for saved reading positions and document views.</summary>
public static class DocumentBlocks
{
    private static readonly string ContextBlockSelector = string.Join( ",",
        HtmlGrammar.ContextTextBlocks.Concat( HtmlGrammar.ContextParagraphContainers ).Distinct( StringComparer.Ordinal ) );

    public static IReadOnlyList<IElement> GetBlocks( IDocument document ) => document.Body?.QuerySelectorAll( ContextBlockSelector )
        .Where( RenderedBlock )
        .Where( element => !element.QuerySelectorAll( ContextBlockSelector ).Any( RenderedBlock ) )
        .Where( element => !element.Ancestors<IElement>().Any( parent => HtmlGrammar.DesignExcludedContainers.Contains( parent.LocalName ) ||
            parent.HasAttribute( MarkupAttributes.Hidden ) ) )
        .ToList() ?? [];

    private static bool RenderedBlock( IElement element ) => element.NamespaceUri == XmlNamespaces.Xhtml &&
        ( HtmlGrammar.ContextTextBlocks.Contains( element.LocalName ) || !string.IsNullOrWhiteSpace( element.TextContent ) );

    public static int? BlockContaining( IReadOnlyList<IElement> blocks, IElement? target )
    {
        if ( target is null )
            return null;
        for ( var i = 0; i < blocks.Count; i ++ )
        {
            if ( blocks[ i ] == target || target.Ancestors<IElement>().Contains( blocks[ i ] ) || blocks[ i ].Ancestors<IElement>().Contains( target ) )
                return i;
        }

        return null;
    }

    public static IEnumerable<IText> TextNodes( INode node )
    {
        foreach ( var child in node.ChildNodes )
        {
            if ( child is IText text )
            {
                yield return text;
            }
            else
            {
                foreach ( var descendant in TextNodes( child ) )
                {
                    yield return descendant;
                }
            }
        }
    }
}

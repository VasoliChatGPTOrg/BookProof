using AngleSharp.Dom;

namespace Vipl.BookProof.Formatting;

/// <summary>One element that uses a style: its document, Design paragraph, tag, text excerpt and source position.</summary>
public sealed record StyleUse( string Path, int BlockIndex, string Tag, string Excerpt, int? SourceOffset )
{
    /// <summary>Where the editor opens the use.</summary>
    public DocumentLocation Location => new( BookSide.Revision, Path )
    {
        SourceOffset = SourceOffset,
        BlockIndex = BlockIndex
    };

    /// <summary>The use as a line of a list.</summary>
    internal string Caption => ControlsText.Format( FormattingText.StyleUseRow, Path, BlockIndex + 1, Tag, Excerpt );
}

/// <summary>A catalog style and every element of the book that uses it.</summary>
public sealed record StyleUsageEntry( NamedStyle Style, ImmutableArray<StyleUse> Uses );

/// <summary>
/// Counts and locates the uses of the book's styles. An element uses each catalog style whose class it carries, so an
/// element with several classes uses several styles and an inline element uses its linked character style. A paragraph
/// that carries no catalog class uses the default style of its tag.
/// </summary>
public static class StyleUsage
{
    private const int ExcerptLength = 60;

    /// <summary>How many elements of the book use each catalog style.</summary>
    public static IReadOnlyDictionary<string, int> Counts( Book book, IReadOnlyList<NamedStyle> catalog )
    {
        var counts = catalog.ToDictionary( style => style.Id, _ => 0, StringComparer.Ordinal );
        var classes = Classes( catalog );
        foreach ( var document in book.AllDocuments )
        {
            foreach ( var ( id, _, _ ) in Uses( DocumentBlocks.GetBlocks( document.Dom ), classes, counts.ContainsKey ) )
            {
                counts[ id ] ++;
            }
        }

        return counts;
    }

    /// <summary>
    /// Every use of each catalog style, in reading order, with the source position the editor navigates to. A document's
    /// source comes from <paramref name="sourceOf"/> when given, so positions can follow a valid draft.
    /// </summary>
    public static ImmutableArray<StyleUsageEntry> Locate( Book book, IReadOnlyList<NamedStyle> catalog, Func<string, string>? sourceOf = null )
    {
        var uses = catalog.ToDictionary( style => style.Id, _ => ImmutableArray.CreateBuilder<StyleUse>(), StringComparer.Ordinal );
        var classes = Classes( catalog );
        foreach ( var document in book.AllDocuments )
        {
            using var model = new DesignDocument( sourceOf?.Invoke( document.Path ) ?? book.GetDocumentSource( document.Path ), book, document.Path );
            foreach ( var ( id, block, element ) in Uses( model.Blocks, classes, uses.ContainsKey ) )
            {
                uses[ id ].Add( new( document.Path, block, element.LocalName, Excerpt( element ), model.CurrentSourceOffset( element ) ) );
            }
        }

        return [ .. catalog.Select( style => new StyleUsageEntry( style, uses[ style.Id ].ToImmutable() ) ) ];
    }

    private static ILookup<string, string> Classes( IReadOnlyList<NamedStyle> catalog ) => catalog.ToLookup( style => style.ClassName, style => style.Id, StringComparer.Ordinal );

    private static IEnumerable<( string StyleId, int Block, IElement Element )> Uses( IReadOnlyList<IElement> blocks, ILookup<string, string> classes, Func<string, bool> hasStyle )
    {
        for ( var index = 0; index < blocks.Count; index ++ )
        {
            var block = blocks[ index ];
            var named = false;
            foreach ( var element in block.Descendants<IElement>().Prepend( block ) )
            {
                foreach ( var id in element.ClassList.SelectMany( name => classes[ name ] ) )
                {
                    named |= element == block;
                    yield return ( id, index, element );
                }
            }

            if ( !named )
            {
                var fallback = BookStyles.DefaultIdFor( block.LocalName );
                if ( hasStyle( fallback ) )
                {
                    yield return ( fallback, index, block );
                }
            }
        }
    }

    /// <summary>The element's text with collapsed whitespace, shortened to a list row.</summary>
    internal static string Excerpt( IElement element )
    {
        var text = string.Join( ' ', element.TextContent.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return text.Length <= ExcerptLength ? text : text[ .. ExcerptLength ] + "…";
    }
}

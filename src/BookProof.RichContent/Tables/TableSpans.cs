using System.Xml.Linq;

namespace Vipl.BookProof.RichContent;

/// <summary>Merges a rectangle of cells into one spanning cell and splits a spanning cell back into single cells on the same grid.</summary>
internal static class TableSpans
{
    /// <summary>
    /// Merges the rectangle the cells cover into its top-left cell, moving the other cells' children after its own. A selection that does
    /// not fill its rectangle, crosses a row group, or mixes header kinds, scopes or header references is refused before any change.
    /// </summary>
    internal static XElement Merge( TableGrid grid, IReadOnlyCollection<TableCell> selected, ValidationProfile profile, CancellationToken ct )
    {
        if ( selected.Count < 2 )
        {
            throw new InvalidDataException( RichContentText.SelectTableCellsToMerge );
        }

        var top = selected.Min( cell => cell.Row );
        var left = selected.Min( cell => cell.Column );
        var bottom = selected.Max( cell => cell.Row + cell.Height );
        var right = selected.Max( cell => cell.Column + cell.Width );
        var covered = new HashSet<TableCell>();
        for ( var row = top; row < bottom; row ++ )
        {
            ct.ThrowIfCancellationRequested();
            for ( var column = left; column < right; column ++ )
            {
                covered.Add( grid.At( row, column ) );
            }
        }

        if ( covered.Any( cell => cell.Row < top || cell.Column < left || cell.Row + cell.Height > bottom || cell.Column + cell.Width > right ) ||
            covered.Select( cell => cell.Element.Parent?.Parent ).Distinct().Count() != 1 || covered.Any( cell => cell.ToGroupEnd ) )
        {
            throw new InvalidDataException( RichContentText.TableMergeNotRectangular );
        }

        if ( covered.Select( cell => ( cell.Element.Name, Attribute( cell, MarkupAttributes.Scope ), Attribute( cell, MarkupAttributes.Headers ) ) ).Distinct().Count() != 1 )
        {
            throw new InvalidDataException( RichContentText.TableMergeHeadersConflict );
        }

        var ordered = covered.OrderBy( cell => cell.Row ).ThenBy( cell => cell.Column ).ToArray();
        var target = ordered[ 0 ].Element;
        foreach ( var cell in ordered.Skip( 1 ) )
        {
            var children = cell.Element.Nodes().ToArray();
            if ( children.Length > 0 && target.Nodes().Any() )
            {
                target.Add( " " );
            }

            foreach ( var child in children )
            {
                child.Remove();
                target.Add( child );
            }

            cell.Element.Remove();
        }

        SetSpans( target, bottom - top, right - left, profile );
        return target;
    }

    /// <summary>Splits a spanning cell into single cells of the same kind and scope; the original keeps its children and identity.</summary>
    internal static XElement Split( TableGrid grid, TableCell selected, ValidationProfile profile, CancellationToken ct )
    {
        if ( selected is { Width: 1, Height: 1 } )
        {
            throw new InvalidDataException( RichContentText.SelectSpanningTableCell );
        }

        if ( selected.ToGroupEnd )
        {
            TableStructure.RequireAttribute( profile, MarkupAttributes.Rowspan );
        }

        var header = TableGrid.Is( selected.Element, HtmlTags.TableHeader );
        var scope = Attribute( selected, MarkupAttributes.Scope ) ?? HtmlGrammar.TableColumnScope;
        for ( var row = selected.Row; row < selected.Row + selected.Height; row ++ )
        {
            ct.ThrowIfCancellationRequested();
            // A read-only list is one content argument that LINQ to XML enumerates, not a cell array converted to object[].
            IReadOnlyList<XElement> added = Enumerable.Range( 0, selected.Width - ( row == selected.Row ? 1 : 0 ) )
                .Select( _ => TableStructure.NewCell( header, scope, profile ) )
                .ToArray();
            if ( row == selected.Row )
            {
                selected.Element.AddAfterSelf( added );
                continue;
            }

            // Later cells of the row start to the right of the split cell; the new cells go before the first of them.
            var next = grid.Cells
                .Where( cell => cell.Row == row && cell.Column > selected.Column )
                .MinBy( cell => cell.Column );
            if ( next is null )
            {
                grid.Rows[ row ].Add( added );
            }
            else
            {
                next.Element.AddBeforeSelf( added );
            }
        }

        SetSpans( selected.Element, 1, 1, profile );
        return selected.Element;
    }

    private static void SetSpans( XElement cell, int height, int width, ValidationProfile profile )
    {
        if ( height > 1 )
        {
            TableStructure.RequireAttribute( profile, MarkupAttributes.Rowspan );
        }

        if ( width > 1 )
        {
            TableStructure.RequireAttribute( profile, MarkupAttributes.Colspan );
        }

        TableGrid.SetSpan( cell, MarkupAttributes.Rowspan, height );
        TableGrid.SetSpan( cell, MarkupAttributes.Colspan, width );
    }

    private static string? Attribute( TableCell cell, string name ) => ( string? ) cell.Element.Attribute( name );
}

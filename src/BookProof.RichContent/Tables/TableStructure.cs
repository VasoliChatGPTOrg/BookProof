using System.Xml.Linq;

namespace Vipl.BookProof.RichContent;

/// <summary>Changes row and column owners while retaining merged-cell content and explicit header associations.</summary>
internal static class TableStructure
{
    internal static XElement? Apply( TableGrid grid, TableCell selected, TableOperation operation, ValidationProfile profile, CancellationToken ct )
    {
        Require( profile, HtmlTags.Table );
        return operation switch
        {
            TableOperation.RowAbove => AddRow( grid, selected, false, profile, ct ),
            TableOperation.RowBelow => AddRow( grid, selected, true, profile, ct ),
            TableOperation.DeleteRow => DeleteRow( grid, selected, ct ),
            TableOperation.ColumnBefore => AddColumn( grid, selected.Column, selected.Row, profile, ct ),
            TableOperation.ColumnAfter => AddColumn( grid, selected.Column + selected.Width, selected.Row, profile, ct ),
            TableOperation.DeleteColumn => DeleteColumn( grid, selected, ct ),
            TableOperation.HeaderRow => Headers( grid.Cells.Where( cell => cell.Row == selected.Row ).Select( cell => cell.Element ), HtmlGrammar.TableColumnScope, profile ),
            TableOperation.HeaderColumn => Headers( grid.Cells.Where( cell => cell.Column <= selected.Column && cell.Column + cell.Width > selected.Column ).Select( cell => cell.Element ),
                HtmlGrammar.TableRowScope,
                profile ),
            TableOperation.SplitCell => TableSpans.Split( grid, selected, profile, ct ),
            // SourceTables inserts tables, edits captions and merges a selection of cells before one cell is chosen.
            TableOperation.Insert or TableOperation.Caption or TableOperation.MergeCells => throw new ArgumentOutOfRangeException( nameof( operation ) ),
            _ => throw new ArgumentOutOfRangeException( nameof( operation ) )
        };
    }

    internal static void Require( ValidationProfile profile, params string[] tags )
    {
        if ( tags.Any( tag => !profile.AllowedElements.Contains( tag ) ) )
        {
            throw new InvalidDataException( RichContentText.ActiveProfileDisallowsTableEdit );
        }
    }

    internal static XElement NewCell( bool header, string scope, ValidationProfile profile )
    {
        var cell = new XElement( XName.Get( header ? HtmlTags.TableHeader : HtmlTags.TableCell, XmlNamespaces.Xhtml ), "" );
        SetHeader( cell, header, scope, profile );
        return cell;
    }

    private static XElement AddRow( TableGrid grid, TableCell selected, bool below, ValidationProfile profile, CancellationToken ct )
    {
        Require( profile, HtmlTags.TableRow );
        if ( grid.Rows.Length >= TableGeometry.MaximumRows || ( long ) ( grid.Rows.Length + 1 ) * grid.Columns > TableGeometry.MaximumGridSlots )
        {
            throw new InvalidDataException( RichContentText.TableCreationRangeInvalid );
        }
        var index = below ? selected.Row + selected.Height : selected.Row;
        var reference = grid.Rows[ below ? index - 1 : index ];
        var parent = reference.Parent!;
        // A direct tr belongs to the table; grouped rows belong to their own thead/tbody/tfoot.
        var crossing = grid.Cells.Where( cell => cell.Element.Parent?.Parent == parent && cell.Row < index &&
            ( cell.Row + cell.Height > index || cell.ToGroupEnd && cell.GroupEnd == index ) ).ToArray();
        var covered = crossing.SelectMany( cell => Enumerable.Range( cell.Column, cell.Width ) ).ToHashSet();
        foreach ( var cell in crossing.Where( cell => !cell.ToGroupEnd ) )
        {
            RequireAttribute( profile, MarkupAttributes.Rowspan );
            TableGrid.SetSpan( cell.Element, MarkupAttributes.Rowspan, cell.Height + 1 );
        }
        var row = new XElement( grid.Table.Name.Namespace + HtmlTags.TableRow );
        var header = TableGrid.Is( parent, HtmlTags.TableHead );
        for ( var column = 0; column < grid.Columns; column ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( !covered.Contains( column ) )
            {
                row.Add( NewCell( header, HtmlGrammar.TableColumnScope, profile ) );
            }
        }
        if ( below )
        {
            reference.AddAfterSelf( row );
        }
        else
        {
            reference.AddBeforeSelf( row );
        }
        return new TableGrid( grid.Table, ct ).At( index, selected.Column ).Element;
    }

    private static XElement DeleteRow( TableGrid grid, TableCell selected, CancellationToken ct )
    {
        if ( grid.Rows.Length == 1 )
        {
            throw new InvalidDataException( RichContentText.TableMustRetainRowAndColumn );
        }
        var row = grid.Rows[ selected.Row ];
        var removedIds = Ids( row );
        foreach ( var cell in grid.Cells.Where( cell => cell.Row <= selected.Row && cell.Row + cell.Height > selected.Row ) )
        {
            if ( cell.Row < selected.Row )
            {
                if ( !cell.ToGroupEnd )
                {
                    TableGrid.SetSpan( cell.Element, MarkupAttributes.Rowspan, cell.Height - 1 );
                }
                continue;
            }
            if ( cell.Height == 1 )
                continue;
            var next = grid.Rows[ selected.Row + 1 ];
            var before = grid.Cells.FirstOrDefault( candidate => candidate.Row == selected.Row + 1 && candidate.Column > cell.Column );
            cell.Element.Remove();
            if ( before is null )
            {
                next.Add( cell.Element );
            }
            else
            {
                before.Element.AddBeforeSelf( cell.Element );
            }
            if ( !cell.ToGroupEnd )
            {
                TableGrid.SetSpan( cell.Element, MarkupAttributes.Rowspan, cell.Height - 1 );
            }
        }
        row.Remove();
        RemoveHeaderReferences( grid.Table, removedIds );
        return new TableGrid( grid.Table, ct ).At( Math.Min( selected.Row, grid.Rows.Length - 2 ), selected.Column ).Element;
    }

    private static XElement AddColumn( TableGrid grid, int index, int selectedRow, ValidationProfile profile, CancellationToken ct )
    {
        if ( grid.Columns >= TableGeometry.MaximumColumnSpan || ( long ) ( grid.Columns + 1 ) * grid.Rows.Length > TableGeometry.MaximumGridSlots )
        {
            throw new InvalidDataException( RichContentText.TableCreationRangeInvalid );
        }
        var crossing = grid.Cells.Where( cell => cell.Column < index && cell.Column + cell.Width > index ).ToArray();
        foreach ( var cell in crossing )
        {
            RequireAttribute( profile, MarkupAttributes.Colspan );
            TableGrid.SetSpan( cell.Element, MarkupAttributes.Colspan, cell.Width + 1 );
        }
        for ( var row = 0; row < grid.Rows.Length; row ++ )
        {
            ct.ThrowIfCancellationRequested();
            if ( crossing.Any( cell => cell.Row <= row && cell.Row + cell.Height > row ) )
                continue;
            var before = grid.Cells.FirstOrDefault( cell => cell.Row == row && cell.Column >= index );
            var ownCells = grid.Cells.Where( cell => cell.Row == row ).ToArray();
            var header = TableGrid.Is( grid.Rows[ row ].Parent!, HtmlTags.TableHead ) || ownCells.Length > 0 && ownCells.All( cell =>
                TableGrid.Is( cell.Element, HtmlTags.TableHeader ) && ( string? ) cell.Element.Attribute( MarkupAttributes.Scope ) == HtmlGrammar.TableColumnScope );
            var added = NewCell( header, HtmlGrammar.TableColumnScope, profile );
            if ( before is null )
            {
                grid.Rows[ row ].Add( added );
            }
            else
            {
                before.Element.AddBeforeSelf( added );
            }
        }
        TableColumns.Insert( grid.Table, index, profile );
        return new TableGrid( grid.Table, ct ).At( selectedRow, index ).Element;
    }

    private static XElement DeleteColumn( TableGrid grid, TableCell selected, CancellationToken ct )
    {
        if ( grid.Columns == 1 )
        {
            throw new InvalidDataException( RichContentText.TableMustRetainRowAndColumn );
        }
        var removedIds = Ids( grid.Table );
        foreach ( var cell in grid.Cells.Where( cell => cell.Column <= selected.Column && cell.Column + cell.Width > selected.Column ) )
        {
            if ( cell.Width > 1 )
            {
                TableGrid.SetSpan( cell.Element, MarkupAttributes.Colspan, cell.Width - 1 );
            }
            else
            {
                cell.Element.Remove();
            }
        }
        TableColumns.Delete( grid.Table, selected.Column );
        RemoveHeaderReferences( grid.Table, removedIds );
        return new TableGrid( grid.Table, ct ).At( selected.Row, Math.Min( selected.Column, grid.Columns - 2 ) ).Element;
    }

    private static XElement? Headers( IEnumerable<XElement> cells, string scope, ValidationProfile profile )
    {
        var selected = cells.ToArray();
        var header = !selected.All( cell => TableGrid.Is( cell, HtmlTags.TableHeader ) && ( string? ) cell.Attribute( MarkupAttributes.Scope ) == scope );
        foreach ( var cell in selected )
        {
            SetHeader( cell, header, scope, profile );
        }
        return null;
    }

    private static void SetHeader( XElement cell, bool header, string scope, ValidationProfile profile )
    {
        var tag = header ? HtmlTags.TableHeader : HtmlTags.TableCell;
        Require( profile, tag );
        if ( header )
        {
            RequireAttribute( profile, MarkupAttributes.Scope );
        }
        cell.Name = cell.Name.Namespace + tag;
        cell.SetAttributeValue( MarkupAttributes.Scope, header ? scope : null );
    }

    internal static void RequireAttribute( ValidationProfile profile, string attribute )
    {
        if ( !profile.AllowedAttributes.Contains( attribute ) )
        {
            throw new InvalidDataException( RichContentText.ActiveProfileDisallowsTableEdit );
        }
    }

    private static HashSet<string> Ids( XElement owner ) => owner.DescendantsAndSelf().Attributes( MarkupAttributes.Id ).Select( attribute => attribute.Value ).ToHashSet( StringComparer.Ordinal );

    private static void RemoveHeaderReferences( XElement table, HashSet<string> removed )
    {
        removed.ExceptWith( Ids( table ) );
        var attributes = table.Descendants().Where( element => ( TableGrid.Is( element, HtmlTags.TableCell ) || TableGrid.Is( element, HtmlTags.TableHeader ) ) &&
            element.Ancestors().FirstOrDefault( ancestor => TableGrid.Is( ancestor, HtmlTags.Table ) ) == table ).Attributes( MarkupAttributes.Headers ).ToArray();
        foreach ( var attribute in attributes )
        {
            var headers = attribute.Value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );
            if ( !headers.Any( removed.Contains ) )
                continue;
            var retained = string.Join( " ", headers.Where( id => !removed.Contains( id ) ) );
            if ( retained.Length == 0 )
            {
                attribute.Remove();
            }
            else
            {
                attribute.Value = retained;
            }
        }
    }
}

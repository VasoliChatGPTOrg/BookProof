using System.Xml.Linq;

namespace BookProof.Core;

public enum TableOperation
{
    Insert, RowAbove, RowBelow, DeleteRow, ColumnBefore, ColumnAfter, DeleteColumn, HeaderRow, HeaderColumn, Caption, MergeCells, SplitCell
}

public sealed record TableEdit( TableOperation Operation, int Rows = 2, int Columns = 2, string Caption = "", bool HeaderRow = true );

public sealed record SourceTableTarget( bool Existing, int Rows, int Columns, int Row, int Column, string Caption );

/// <summary>Semantic table commands operate on a private XML fragment and preserve cells and their author identities.</summary>
public static class SourceTables
{
    private sealed record TableContext( TableGrid Grid, TableCell Cell );

    public static SourceTableTarget Describe( string source, int anchor, int active, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        using var tree = new XhtmlSourceEdit( source, ct );
        var context = Find( tree, anchor, active, ct );
        return context is null ? new( false, 0, 0, 0, 0, "" ) : new( true,
            context.Grid.Rows.Length,
            context.Grid.Columns,
            context.Cell.Row,
            context.Cell.Column,
            context.Grid.Table.Elements().FirstOrDefault( element => TableGrid.Is( element, HtmlTags.Caption ) )?.Value ?? "" );
    }

    public static SourceStructureResult Apply( string source, int anchor, int active, TableEdit edit, ValidationProfile profile, CancellationToken ct = default )
    {
        using var tree = OpenTree( source, anchor, active, profile, ct );
        // A merge selection spans several cells, so it is resolved before the single-cell context.
        if ( edit.Operation == TableOperation.MergeCells )
            return Merge( tree, anchor, active, profile, ct );
        var context = Find( tree, anchor, active, ct );
        if ( edit.Operation == TableOperation.Insert )
            return Insert( tree, anchor, active, edit, null, profile, ct );
        if ( context is null )
        {
            throw new InvalidDataException( ErrorText.SelectTableCellFirst );
        }
        var table = context.Grid.Table;
        var span = XhtmlSourceEdit.Span( table );
        var selection = tree.Capture( [ context.Cell.Element ], anchor, active );
        if ( edit.Operation == TableOperation.Caption )
        {
            var caption = table.Elements().SingleOrDefault( element => TableGrid.Is( element, HtmlTags.Caption ) );
            XhtmlSourceEdit.Selection? captionSelection = null;
            if ( caption is not null && XhtmlSourceEdit.Span( caption ) is { } bounds && Math.Min( anchor, active ) >= bounds.Start && Math.Max( anchor, active ) <= bounds.End )
            {
                captionSelection = new( new( caption, tree.TextOffset( caption, anchor ) ), new( caption, tree.TextOffset( caption, active ) ), anchor > active );
            }
            SetCaption( tree, table, edit.Caption, profile, ct );
            if ( captionSelection is not null && caption?.Parent == table )
            {
                selection = captionSelection;
            }
        }
        else
        {
            var target = TableStructure.Apply( context.Grid, context.Cell, edit.Operation, profile, ct );
            if ( target is not null )
            {
                var pointer = new XhtmlSourceEdit.Pointer( target, 0 );
                selection = new( pointer, pointer, false );
            }
        }
        _ = new TableGrid( table, ct );
        return tree.Complete( table, span.Start, span.End, selection, ct );
    }

    /// <summary>Merges the rectangle between the cells at the selection's ends inside its innermost table, with the caret placed in the merged cell.</summary>
    private static SourceStructureResult Merge( XhtmlSourceEdit tree, int anchor, int active, ValidationProfile profile, CancellationToken ct )
    {
        var ( start, end, found ) = Locate( tree, anchor, active );
        var table = found ?? throw new InvalidDataException( ErrorText.SelectTableCellsToMerge );
        var span = XhtmlSourceEdit.Span( table );
        var grid = new TableGrid( table, ct );
        // The cells holding the selection's two ends are opposite corners of the rectangle to merge.
        TableCell? Corner( int offset ) => grid.Cells.FirstOrDefault( cell => XhtmlSourceEdit.Span( cell.Element ) is { } bounds && bounds.Start <= offset && bounds.End > offset );
        var first = Corner( start ) ?? throw new InvalidDataException( ErrorText.SelectTableCellsToMerge );
        var last = Corner( Math.Max( start, end - 1 ) ) ?? throw new InvalidDataException( ErrorText.SelectTableCellsToMerge );
        var target = TableSpans.Merge( grid, first == last ? [ first ] : [ first, last ], profile, ct );
        _ = new TableGrid( table, ct );
        var pointer = new XhtmlSourceEdit.Pointer( target, 0 );
        return tree.Complete( table, span.Start, span.End, new( pointer, pointer, false ), ct );
    }

    /// <summary>The ordered selection bounds and the innermost body table that contains them.</summary>
    private static ( int Start, int End, XElement? Table ) Locate( XhtmlSourceEdit tree, int anchor, int active )
    {
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        return ( start, end, Table( tree, start, end ) );
    }

    private static XElement? Table( XhtmlSourceEdit tree, int start, int end ) => tree.Document.Descendants()
        .Where( element => TableGrid.Is( element, HtmlTags.Table ) && XhtmlSourceEdit.Span( element ) is { InBody: true } span &&
            span.Start <= start && span.End >= end && ( start != end || start < span.End ) )
        .MinBy( element => XhtmlSourceEdit.Span( element ).End - XhtmlSourceEdit.Span( element ).Start );

    private static TableContext? Find( XhtmlSourceEdit tree, int anchor, int active, CancellationToken ct )
    {
        var ( start, end, table ) = Locate( tree, anchor, active );
        if ( table is null )
            return null;
        var grid = new TableGrid( table, ct );
        var cell = grid.Cells.FirstOrDefault( candidate => XhtmlSourceEdit.Span( candidate.Element ) is { } span && span.Start <= start && span.End >= end && ( start != end || start < span.End ) );
        if ( cell is null && start != end && !table.Elements().Any( element => TableGrid.Is( element, HtmlTags.Caption ) &&
            XhtmlSourceEdit.Span( element ) is { } span && span.Start <= start && span.End >= end ) )
        {
            throw new InvalidDataException( ErrorText.SelectTableCellFirst );
        }
        return new( grid, cell ?? grid.At( 0, 0 ) );
    }

    /// <summary>The private source tree of a table command after checking the range and the profile.</summary>
    private static XhtmlSourceEdit OpenTree( string source, int anchor, int active, ValidationProfile profile, CancellationToken ct )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        profile.ValidateConfiguration();
        return new( source, ct );
    }

    /// <summary>Inserts a table holding <paramref name="table"/>'s cell text after the block at the caret; the first row may become headers.</summary>
    public static SourceStructureResult InsertRows( string source, int anchor, int active, ClipboardTable table, bool headerRow, ValidationProfile profile, CancellationToken ct = default )
    {
        using var tree = OpenTree( source, anchor, active, profile, ct );
        return Insert( tree, anchor, active, new( TableOperation.Insert, table.Rows.Length, table.Columns, "", headerRow ), table, profile, ct );
    }

    private static SourceStructureResult Insert( XhtmlSourceEdit tree, int anchor, int active, TableEdit edit, ClipboardTable? contents, ValidationProfile profile, CancellationToken ct )
    {
        if ( anchor != active || edit.Rows < 1 || edit.Columns < 1 || edit.Rows > TableGeometry.MaximumRows || edit.Columns > TableGeometry.MaximumColumnSpan ||
            ( long ) edit.Rows * edit.Columns > TableGeometry.MaximumGridSlots )
        {
            throw new InvalidDataException( ErrorText.TableCreationRangeInvalid );
        }
        var block = tree.Document.Descendants().Where( element => XhtmlSourceEdit.Span( element ) is { InBody: true } span && span.Start <= anchor && span.End > anchor &&
            ( HtmlGrammar.StyleBlocks.Contains( element.Name.LocalName ) || TableGrid.Is( element, HtmlTags.Table ) ) )
            .MinBy( element => XhtmlSourceEdit.Span( element ).End - XhtmlSourceEdit.Span( element ).Start );
        if ( block?.Parent is not { } parent || parent.Name.NamespaceName != XmlNamespaces.Xhtml ||
            !( HtmlGrammar.FlowContainers.Contains( parent.Name.LocalName ) || parent.Name.LocalName is HtmlTags.Body or HtmlTags.Main or HtmlTags.TableCell or HtmlTags.TableHeader ) )
        {
            throw new InvalidDataException( ErrorText.InsertTableAfterParagraph );
        }
        TableStructure.Require( profile, HtmlTags.Table, HtmlTags.TableBody, HtmlTags.TableRow );
        var table = new XElement( parent.Name.Namespace + HtmlTags.Table );
        if ( edit.Caption.Length > 0 )
        {
            TableStructure.Require( profile, HtmlTags.Caption );
            table.Add( new XElement( parent.Name.Namespace + HtmlTags.Caption, edit.Caption ) );
        }
        var body = new XElement( parent.Name.Namespace + HtmlTags.TableBody );
        table.Add( body );
        for ( var row = 0; row < edit.Rows; row ++ )
        {
            ct.ThrowIfCancellationRequested();
            var cells = Enumerable.Range( 0, edit.Columns ).Select( column =>
            {
                var cell = TableStructure.NewCell( row == 0 && edit.HeaderRow, HtmlGrammar.TableColumnScope, profile );
                cell.Value = contents?.Cell( row, column ) ?? "";
                return cell;
            } );
            body.Add( new XElement( parent.Name.Namespace + HtmlTags.TableRow, cells ) );
        }
        var offset = XhtmlSourceEdit.Span( block ).End;
        block.AddAfterSelf( table );
        var first = table.Descendants().First( element => TableGrid.Is( element, HtmlTags.TableCell ) || TableGrid.Is( element, HtmlTags.TableHeader ) );
        var pointer = new XhtmlSourceEdit.Pointer( first, 0 );
        return tree.Complete( table, offset, offset, new( pointer, pointer, false ), ct );
    }

    private static void SetCaption( XhtmlSourceEdit tree, XElement table, string text, ValidationProfile profile, CancellationToken ct )
    {
        TableStructure.Require( profile, HtmlTags.Caption );
        var caption = table.Elements().SingleOrDefault( element => TableGrid.Is( element, HtmlTags.Caption ) );
        if ( caption is null )
        {
            if ( text.Length > 0 )
            {
                table.AddFirst( new XElement( table.Name.Namespace + HtmlTags.Caption, text ) );
            }
            return;
        }
        if ( caption.Value == text )
            return;
        if ( text.Length == 0 && !caption.Attributes().Any() && !caption.Descendants().Attributes().Any() )
        {
            caption.Remove();
            return;
        }
        tree.ReplaceText( caption, text, ct );
    }
}

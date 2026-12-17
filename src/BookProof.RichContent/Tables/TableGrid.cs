using System.Globalization;
using System.Xml.Linq;

namespace Vipl.BookProof.RichContent;

internal sealed record TableCell( XElement Element, int Row, int Column, int Height, int Width, int GroupEnd )
{
    internal bool ToGroupEnd => TableGrid.Span( Element, MarkupAttributes.Rowspan, true ) == 0;
}

/// <summary>A validated rectangular grid that retains the original cell owners and row groups.</summary>
internal sealed class TableGrid
{
    private readonly Dictionary<( int Row, int Column ), TableCell> _slots = [];

    internal XElement Table { get; }
    internal XElement[] Rows { get; }
    internal List<TableCell> Cells { get; } = [];
    internal int Columns { get; private set; }

    internal TableGrid( XElement table, CancellationToken ct )
    {
        Table = table;
        var allowed = TableGeometry.RowGroups.Concat( [ HtmlTags.TableRow, HtmlTags.TableColumns, HtmlTags.Caption ] ).ToHashSet( StringComparer.Ordinal );
        if ( table.Elements().Any( element => element.Name.Namespace != table.Name.Namespace || !allowed.Contains( element.Name.LocalName ) ) ||
            table.Nodes().OfType<XText>().Any( text => !string.IsNullOrWhiteSpace( text.Value ) ) ||
            table.Elements().Where( element => TableGeometry.RowGroups.Contains( element.Name.LocalName ) ).Any( group =>
                group.Elements().Any( row => !Is( row, HtmlTags.TableRow ) ) || group.Nodes().OfType<XText>().Any( text => !string.IsNullOrWhiteSpace( text.Value ) ) ) ||
            new[] { HtmlTags.Caption, HtmlTags.TableHead, HtmlTags.TableFoot }.Any( tag => table.Elements().Count( element => Is( element, tag ) ) > 1 ) )
        {
            throw new InvalidDataException( RichContentText.TableStructureNotEditable );
        }
        Rows = [ .. table.Descendants().Where( element => Is( element, HtmlTags.TableRow ) && element.Ancestors().FirstOrDefault( ancestor => Is( ancestor, HtmlTags.Table ) ) == table ) ];
        if ( Rows.Length == 0 || Rows.Length > TableGeometry.MaximumRows || Rows.Any( row => row.Parent is not { } parent || parent != table &&
            ( parent.Parent != table || !TableGeometry.RowGroups.Contains( parent.Name.LocalName ) || parent.Name.Namespace != table.Name.Namespace ) ) )
        {
            throw new InvalidDataException( RichContentText.TableStructureNotEditable );
        }
        List<int> takenUntil = [];
        var groupEnds = Rows
            .Select( ( row, index ) => ( row.Parent, End: index + 1 ) )
            .GroupBy( row => row.Parent! )
            .ToDictionary( group => group.Key, group => group.Last().End );
        for ( var row = 0; row < Rows.Length; row ++ )
        {
            ct.ThrowIfCancellationRequested();
            AddRow( row, groupEnds[ Rows[ row ].Parent! ], takenUntil );
        }
        if ( Columns == 0 || ( long ) Columns * Rows.Length > TableGeometry.MaximumGridSlots || _slots.Count != Columns * Rows.Length )
        {
            throw new InvalidDataException( RichContentText.TableStructureNotEditable );
        }
        TableColumns.Validate( table, Columns );
    }

    internal TableCell At( int row, int column ) => _slots[ ( row, column ) ];

    internal static bool Is( XElement element, string tag ) => element.Name.NamespaceName == XmlNamespaces.Xhtml && element.Name.LocalName == tag;

    internal static int Span( XElement element, string attribute, bool allowZero = false )
    {
        if ( element.Attribute( attribute ) is not { } value )
            return 1;
        if ( int.TryParse( value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number ) && number >= ( allowZero ? 0 : 1 ) &&
            number <= ( allowZero ? TableGeometry.MaximumRowSpan : TableGeometry.MaximumColumnSpan ) )
            return number;
        throw new InvalidDataException( RichContentText.TableStructureNotEditable );
    }

    internal static void SetSpan( XElement element, string attribute, int value ) => element.SetAttributeValue( attribute, value == 1 ? null : value.ToString( CultureInfo.InvariantCulture ) );

    private void AddRow( int row, int groupEnd, List<int> takenUntil )
    {
        var children = Rows[ row ].Elements().ToArray();
        if ( children.Any( cell => !Is( cell, HtmlTags.TableCell ) && !Is( cell, HtmlTags.TableHeader ) ) || Rows[ row ].Nodes().OfType<XText>().Any( text => !string.IsNullOrWhiteSpace( text.Value ) ) )
        {
            throw new InvalidDataException( RichContentText.TableStructureNotEditable );
        }
        var column = 0;
        foreach ( var element in children )
        {
            var width = Span( element, MarkupAttributes.Colspan );
            var height = Span( element, MarkupAttributes.Rowspan, true );
            height = height == 0 ? groupEnd - row : height;
            column = TableGeometry.FreeColumn( takenUntil, column, width, row );
            if ( row + height > groupEnd || column + width > TableGeometry.MaximumColumnSpan || ( long ) ( column + width ) * Rows.Length > TableGeometry.MaximumGridSlots )
            {
                throw new InvalidDataException( RichContentText.TableStructureNotEditable );
            }
            var cell = new TableCell( element, row, column, height, width, groupEnd );
            Cells.Add( cell );
            while ( takenUntil.Count < column + width )
            {
                takenUntil.Add( 0 );
            }
            for ( var slot = column; slot < column + width; slot ++ )
            {
                takenUntil[ slot ] = row + height;
                for ( var coveredRow = row; coveredRow < row + height; coveredRow ++ )
                {
                    _slots.Add( ( coveredRow, slot ), cell );
                }
            }
            column += width;
            Columns = Math.Max( Columns, column );
        }
    }
}

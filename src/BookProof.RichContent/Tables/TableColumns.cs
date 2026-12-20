using System.Xml.Linq;

namespace Vipl.BookProof.RichContent;

/// <summary>Keeps optional col/colgroup metadata aligned with semantic column insertion and deletion.</summary>
internal static class TableColumns
{
    private sealed record ColumnRange( XElement Owner, int Start, int Width );

    internal static void Validate( XElement table, int columns )
    {
        if ( Read( table ).Sum( range => range.Width ) > columns )
        {
            throw new InvalidDataException( RichContentText.TableStructureNotEditable );
        }
    }

    internal static void Insert( XElement table, int index, ValidationProfile profile )
    {
        var ranges = Read( table );
        var range = ranges.FirstOrDefault( candidate => candidate.Start <= index && candidate.Start + candidate.Width > index );
        if ( range is not null && index > range.Start )
        {
            TableStructure.RequireAttribute( profile, MarkupAttributes.Span );
            TableGrid.SetSpan( range.Owner, MarkupAttributes.Span, range.Width + 1 );
            return;
        }
        if ( range is null && ( ranges.Length == 0 || index != ranges.Sum( item => item.Width ) ) )
            return;
        TableStructure.Require( profile, HtmlTags.TableColumns, HtmlTags.TableColumn );
        var owner = range?.Owner ?? ranges[ ^ 1 ].Owner;
        var column = new XElement( table.Name.Namespace + HtmlTags.TableColumn );
        if ( TableGrid.Is( owner, HtmlTags.TableColumns ) )
        {
            var group = new XElement( owner.Name, column );
            if ( range is null )
            {
                owner.AddAfterSelf( group );
            }
            else
            {
                owner.AddBeforeSelf( group );
            }
        }
        else if ( range is null )
        {
            owner.Parent!.Add( column );
        }
        else
        {
            owner.AddBeforeSelf( column );
        }
    }

    internal static void Delete( XElement table, int index )
    {
        var range = Read( table ).FirstOrDefault( candidate => candidate.Start <= index && candidate.Start + candidate.Width > index );
        if ( range is null )
            return;
        if ( range.Width > 1 )
        {
            TableGrid.SetSpan( range.Owner, MarkupAttributes.Span, range.Width - 1 );
            return;
        }
        var parent = range.Owner.Parent!;
        range.Owner.Remove();
        if ( parent != table && !parent.Elements().Any() )
        {
            parent.Remove();
        }
    }

    private static ColumnRange[] Read( XElement table )
    {
        var result = new List<ColumnRange>();
        var start = 0;
        foreach ( var group in table.Elements().Where( element => TableGrid.Is( element, HtmlTags.TableColumns ) ) )
        {
            var columns = group.Elements().ToArray();
            if ( columns.Any( column => !TableGrid.Is( column, HtmlTags.TableColumn ) ) || columns.Length > 0 && group.Attribute( MarkupAttributes.Span ) is not null )
            {
                throw new InvalidDataException( RichContentText.TableStructureNotEditable );
            }
            foreach ( var column in columns.DefaultIfEmpty( group ) )
            {
                var width = TableGrid.Span( column, MarkupAttributes.Span );
                result.Add( new( column, start, width ) );
                start += width;
                if ( start > TableGeometry.MaximumColumnSpan )
                {
                    throw new InvalidDataException( RichContentText.TableStructureNotEditable );
                }
            }
        }
        return [ .. result ];
    }
}

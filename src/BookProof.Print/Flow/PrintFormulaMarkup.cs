using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>
/// Writes the elements of a formula that browsers and the engine take for a plain row as the ones they stand for, so that the print keeps
/// what they say: the parentheses and commas of a fenced expression and the number of an equation.
/// </summary>
internal static class PrintFormulaMarkup
{
    internal static void Expand( IDocument document )
    {
        // The inner ones first, so an outer one takes over what they have become.
        foreach ( var fenced in Named( document, MathMlNames.Fenced ).Reverse().ToList() )
        {
            ExpandFences( fenced );
        }

        foreach ( var table in Named( document, MathMlNames.Table ).Where( table => table.Children.Any( IsLabeled ) ).ToList() )
        {
            PlaceLabels( table );
        }
    }

    private static IEnumerable<IElement> Named( IDocument document, string name ) => document.All
        .Where( element => element.NamespaceUri == XmlNamespaces.MathMl && element.LocalName == name );

    /// <summary>MathML 3, section 3.3.8: a row with an operator before, after and between the parts. The last separator goes on, none is written when the attribute is empty.</summary>
    private static void ExpandFences( IElement fenced )
    {
        var separators = ( fenced.GetAttribute( MathMlNames.Separators ) ?? "," ).EnumerateRunes().Where( rune => !Rune.IsWhiteSpace( rune ) ).ToList();
        var parts = fenced.Children.ToList();
        var inner = New( fenced, MathMlNames.Row );
        for ( var index = 0; index < parts.Count; index ++ )
        {
            if ( index > 0 && separators.Count > 0 )
            {
                inner.AppendChild( OperatorOf( fenced, separators[ Math.Min( index, separators.Count ) - 1 ].ToString(), MathMlNames.Separator, MathMlNames.Infix ) );
            }

            inner.AppendChild( parts[ index ] );
        }

        var row = Renamed( fenced, MathMlNames.Row );
        AddFence( MathMlNames.Open, "(", MathMlNames.Prefix );
        row.AppendChild( inner );
        AddFence( MathMlNames.Close, ")", MathMlNames.Postfix );
        fenced.Replace( row );
        return;

        void AddFence( string attribute, string usual, string form )
        {
            if ( ( fenced.GetAttribute( attribute ) ?? usual ).Trim() is { Length: > 0 } sign )
            {
                row.AppendChild( OperatorOf( fenced, sign, MathMlNames.Fence, form ) );
            }
        }
    }

    /// <summary>MathML 3, section 3.5.3: the first cell of a labeled row is its label, set at the side of the table. It becomes a column of its own there.</summary>
    private static void PlaceLabels( IElement table )
    {
        var before = ( table.GetAttribute( MathMlNames.Side ) ?? "" ).StartsWith( MathMlNames.Left, StringComparison.Ordinal );
        var rows = table.Children.Where( child => child.LocalName == MathMlNames.TableRow || IsLabeled( child ) ).ToList();
        var columns = rows.Max( row => Columns( IsLabeled( row ) ? row.Children.Skip( 1 ) : row.Children ) );
        foreach ( var row in rows )
        {
            var label = IsLabeled( row ) ? row.FirstElementChild : null;
            label?.Remove();
            var placed = label is null ? row : Renamed( row, MathMlNames.TableRow );
            if ( label is not null )
            {
                placed.Append( [ .. row.Children ] );
                row.Replace( placed );
            }

            if ( before )
            {
                placed.Prepend( AsCell( table, label ) );
            }
            else if ( label is not null )
            {
                placed.Append( [ .. Enumerable.Range( Columns( placed.Children ), columns - Columns( placed.Children ) ).Select( _ => New( table, MathMlNames.Cell ) ),
                    AsCell( table, label ) ] );
            }
        }
    }

    private static bool IsLabeled( IElement row ) => row.LocalName == MathMlNames.LabeledRow;

    private static int Columns( IEnumerable<IElement> cells ) => cells.Sum( cell => int.TryParse( cell.GetAttribute( MathMlNames.ColumnSpan ), out var span ) && span > 0 ? span : 1 );

    private static IElement AsCell( IElement table, IElement? label )
    {
        if ( label is { LocalName: MathMlNames.Cell } )
            return label;

        var cell = New( table, MathMlNames.Cell );
        if ( label is not null )
        {
            cell.AppendChild( label );
        }

        return cell;
    }

    private static IElement OperatorOf( IElement fenced, string sign, string role, string form )
    {
        var element = New( fenced, MathMlNames.Operator );
        element.SetAttribute( role, "true" );
        element.SetAttribute( MathMlNames.Form, form );
        element.TextContent = sign;
        return element;
    }

    private static IElement Renamed( IElement element, string name )
    {
        var renamed = New( element, name );
        foreach ( var attribute in element.Attributes )
        {
            renamed.SetAttribute( attribute.NamespaceUri, attribute.Name, attribute.Value );
        }

        return renamed;
    }

    private static IElement New( IElement near, string name ) => near.Owner!.CreateElement( XmlNamespaces.MathMl, name );
}

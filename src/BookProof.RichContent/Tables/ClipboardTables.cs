using Vipl.BookProof.BlockEditing.Localization;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.RichContent;

/// <summary>Plain cell text read from the clipboard, row by row; short rows are padded to <see cref="Columns"/>.</summary>
public sealed record ClipboardTable( ImmutableArray<ImmutableArray<string>> Rows, int Columns )
{
    public string Cell( int row, int column ) => column < Rows[ row ].Length ? Rows[ row ][ column ] : "";
}

/// <summary>
/// Reads a table from the clipboard: the first HTML table, parsed without a browsing context and reduced to cell text, or else
/// tab-separated text. Spanning cells, empty tables and tables beyond the editable grid limits are refused.
/// </summary>
public static class ClipboardTables
{
    private const char CellSeparator = '\t';

    public static ClipboardTable Read( ClipboardContent content, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        if ( content.Text?.Length > ClipboardSanitizer.MaximumCharacters || content.Html?.Length > ClipboardSanitizer.MaximumCharacters )
        {
            throw new InvalidDataException( BlockEditingErrors.ClipboardContentTooLarge );
        }

        var rows = ( content.Html is { Length: > 0 } html ? FromHtml( html, ct ) : null ) ?? FromText( content.Text ?? "" );
        var columns = rows.Length == 0 ? 0 : rows.Max( row => row.Length );
        if ( rows.Length == 0 || columns == 0 || rows.All( row => row.All( string.IsNullOrWhiteSpace ) ) )
        {
            throw new InvalidDataException( RichContentText.ClipboardHasNoTable );
        }

        if ( rows.Length > TableGeometry.MaximumRows || columns > TableGeometry.MaximumColumnSpan || ( long ) rows.Length * columns > TableGeometry.MaximumGridSlots )
        {
            throw new InvalidDataException( RichContentText.TableCreationRangeInvalid );
        }

        return new( rows, columns );
    }

    private static ImmutableArray<ImmutableArray<string>>? FromHtml( string html, CancellationToken ct )
    {
        using var document = new HtmlParser().ParseDocument( html );
        if ( document.QuerySelector( HtmlTags.Table ) is not { } table )
            return null;
        var rows = table.QuerySelectorAll( HtmlTags.TableRow ).Where( row => row.Closest( HtmlTags.Table ) == table ).ToArray();
        var cells = rows.Select( row => row.Children.Where( cell => cell.LocalName is HtmlTags.TableCell or HtmlTags.TableHeader ).ToArray() ).ToArray();
        ct.ThrowIfCancellationRequested();
        return cells.SelectMany( row => row ).Any( cell => Span( cell.GetAttribute( MarkupAttributes.Colspan ) ) || Span( cell.GetAttribute( MarkupAttributes.Rowspan ) ) )
            ? throw new InvalidDataException( RichContentText.ClipboardTableHasSpans )
            : [ .. cells.Select( row => row.Select( cell => Clean( cell.TextContent ) ).ToImmutableArray() ) ];
    }

    private static ImmutableArray<ImmutableArray<string>> FromText( string text ) => [ .. text.Replace( "\r\n", "\n" ).TrimEnd( '\n' ).Split( '\n' )
        .Where( line => line.Length > 0 )
        .Select( line => line.Split( CellSeparator ).Select( Clean ).ToImmutableArray() ) ];

    private static bool Span( string? value ) => value is not null && value.Trim() != "1";

    private static string Clean( string text ) => string.Join( ' ', text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
}

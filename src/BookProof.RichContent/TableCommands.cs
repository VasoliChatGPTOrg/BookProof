using System.Globalization;
using System.Resources;

namespace Vipl.BookProof.RichContent;

public sealed record TableCommand( string Id, TableOperation Operation, string TitleKey )
{
    /// <summary>The caption of the action in the current interface language.</summary>
    public string Title => RichContentText.Resources.GetString( TitleKey, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( TitleKey );

    public bool OpensDialog => Operation is TableOperation.Insert or TableOperation.Caption;

    // Merging needs a rectangle selected in the editor. The dialog describes a single table cell.
    public bool OfferedInDialog( bool existing ) => existing ? Operation is not ( TableOperation.Insert or TableOperation.MergeCells )
        : Operation == TableOperation.Insert;
}

/// <summary>The commands of the tables, captions and the list of figures in the content.</summary>
public static class TableCommands
{
    public const string Properties = "table-properties";
    public const string Delete = "table-delete";
    public const string InsertCaption = "insert-caption";
    public const string FigureList = "list-of-figures";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Captions { get; } = [ ( InsertCaption, "RibbonInsertCaption", "comment" ) ];

    /// <summary>The dialog with every operation on the table that the selection is in.</summary>
    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Selected { get; } = [ ( Properties, "RibbonTableProperties", "settings" ) ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Figures { get; } = [ ( FigureList, "RibbonListOfFigures", "list" ) ];

    public static ImmutableArray<TableCommand> Actions { get; } = [
        new( "insert-table", TableOperation.Insert, nameof( RichContentText.InsertOrEditTable ) ),
        new( "table-row-above", TableOperation.RowAbove, nameof( RichContentText.AddTableRowAbove ) ),
        new( "table-row-below", TableOperation.RowBelow, nameof( RichContentText.AddTableRowBelow ) ),
        new( "table-delete-row", TableOperation.DeleteRow, nameof( RichContentText.DeleteTableRow ) ),
        new( "table-column-before", TableOperation.ColumnBefore, nameof( RichContentText.AddTableColumnBefore ) ),
        new( "table-column-after", TableOperation.ColumnAfter, nameof( RichContentText.AddTableColumnAfter ) ),
        new( "table-delete-column", TableOperation.DeleteColumn, nameof( RichContentText.DeleteTableColumn ) ),
        new( "table-header-row", TableOperation.HeaderRow, nameof( RichContentText.ToggleTableHeaderRow ) ),
        new( "table-header-column", TableOperation.HeaderColumn, nameof( RichContentText.ToggleTableHeaderColumn ) ),
        new( "table-caption", TableOperation.Caption, nameof( RichContentText.EditTableCaption ) ),
        new( "table-merge-cells", TableOperation.MergeCells, nameof( RichContentText.RibbonMergeCells ) ),
        new( "table-split-cell", TableOperation.SplitCell, nameof( RichContentText.RibbonSplitCell ) )
    ];

    /// <summary>The command that opens the table dialog: a new table, or the operations on the one at the selection.</summary>
    public static TableCommand Dialog { get; } = Actions.Single( action => action.Operation == TableOperation.Insert );

    public static TableOperation InitialOperation( bool existing, TableOperation requested ) =>
        existing && requested == TableOperation.Insert ? TableOperation.RowBelow : requested;
}

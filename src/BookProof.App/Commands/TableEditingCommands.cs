namespace Vipl.BookProof.App.Commands;

internal sealed record TableAction( string Id, TableOperation Operation, Func<string> Caption )
{
    internal string Title => Caption();

    public override string ToString() => Title;
}

internal static class TableEditingCommands
{
    internal static ImmutableArray<TableAction> Actions { get; } = [
        new( "insert-table", TableOperation.Insert, static () => UiText.InsertOrEditTable ),
        new( "table-row-above", TableOperation.RowAbove, static () => UiText.AddTableRowAbove ),
        new( "table-row-below", TableOperation.RowBelow, static () => UiText.AddTableRowBelow ),
        new( "table-delete-row", TableOperation.DeleteRow, static () => UiText.DeleteTableRow ),
        new( "table-column-before", TableOperation.ColumnBefore, static () => UiText.AddTableColumnBefore ),
        new( "table-column-after", TableOperation.ColumnAfter, static () => UiText.AddTableColumnAfter ),
        new( "table-delete-column", TableOperation.DeleteColumn, static () => UiText.DeleteTableColumn ),
        new( "table-header-row", TableOperation.HeaderRow, static () => UiText.ToggleTableHeaderRow ),
        new( "table-header-column", TableOperation.HeaderColumn, static () => UiText.ToggleTableHeaderColumn ),
        new( "table-caption", TableOperation.Caption, static () => UiText.EditTableCaption ),
        new( "table-merge-cells", TableOperation.MergeCells, static () => UiText.RibbonMergeCells ),
        new( "table-split-cell", TableOperation.SplitCell, static () => UiText.RibbonSplitCell )
    ];

    internal static IEnumerable<CommandDefinition> Definitions => Actions.Select( action =>
        new CommandDefinition( action.Id, action.Title, UiText.Table, Icon: "table" ) );

    internal static IEnumerable<string> Ids => Actions.Select( action => action.Id );
}

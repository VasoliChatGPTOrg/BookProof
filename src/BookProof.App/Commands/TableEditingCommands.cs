namespace Vipl.BookProof.App.Commands;

internal sealed record TableAction( string Id, TableOperation Operation, string Title )
{
    public override string ToString() => Title;
}

internal static class TableEditingCommands
{
    internal static ImmutableArray<TableAction> Actions { get; } = [
        new( "insert-table", TableOperation.Insert, UiText.InsertOrEditTable ),
        new( "table-row-above", TableOperation.RowAbove, UiText.AddTableRowAbove ),
        new( "table-row-below", TableOperation.RowBelow, UiText.AddTableRowBelow ),
        new( "table-delete-row", TableOperation.DeleteRow, UiText.DeleteTableRow ),
        new( "table-column-before", TableOperation.ColumnBefore, UiText.AddTableColumnBefore ),
        new( "table-column-after", TableOperation.ColumnAfter, UiText.AddTableColumnAfter ),
        new( "table-delete-column", TableOperation.DeleteColumn, UiText.DeleteTableColumn ),
        new( "table-header-row", TableOperation.HeaderRow, UiText.ToggleTableHeaderRow ),
        new( "table-header-column", TableOperation.HeaderColumn, UiText.ToggleTableHeaderColumn ),
        new( "table-caption", TableOperation.Caption, UiText.EditTableCaption ),
        new( "table-merge-cells", TableOperation.MergeCells, UiText.RibbonMergeCells ),
        new( "table-split-cell", TableOperation.SplitCell, UiText.RibbonSplitCell )
    ];

    internal static ImmutableArray<CommandDefinition> Definitions { get; } = Actions.Select( action => new CommandDefinition( action.Id, action.Title, UiText.Table, Icon: "table" ) ).ToImmutableArray();

    internal static IEnumerable<string> Ids => Actions.Select( action => action.Id );
}

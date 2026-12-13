using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.RichContent;

public sealed record TableCommand( string Id, TableOperation Operation, string TitleKey )
{
    public bool OpensDialog => Operation is TableOperation.Insert or TableOperation.Caption;

    // Merging needs a rectangle selected in the editor. The dialog describes a single table cell.
    public bool OfferedInDialog( bool existing ) => existing ? Operation is not ( TableOperation.Insert or TableOperation.MergeCells )
        : Operation == TableOperation.Insert;
}

public sealed class TableCommands( Func<RichContentSession?> current, Func<string?> editingUnavailable, Func<bool> inTable, Func<string, string> text )
{
    public static ImmutableArray<TableCommand> Actions { get; } = [
        new( "insert-table", TableOperation.Insert, "InsertOrEditTable" ),
        new( "table-row-above", TableOperation.RowAbove, "AddTableRowAbove" ),
        new( "table-row-below", TableOperation.RowBelow, "AddTableRowBelow" ),
        new( "table-delete-row", TableOperation.DeleteRow, "DeleteTableRow" ),
        new( "table-column-before", TableOperation.ColumnBefore, "AddTableColumnBefore" ),
        new( "table-column-after", TableOperation.ColumnAfter, "AddTableColumnAfter" ),
        new( "table-delete-column", TableOperation.DeleteColumn, "DeleteTableColumn" ),
        new( "table-header-row", TableOperation.HeaderRow, "ToggleTableHeaderRow" ),
        new( "table-header-column", TableOperation.HeaderColumn, "ToggleTableHeaderColumn" ),
        new( "table-caption", TableOperation.Caption, "EditTableCaption" ),
        new( "table-merge-cells", TableOperation.MergeCells, "RibbonMergeCells" ),
        new( "table-split-cell", TableOperation.SplitCell, "RibbonSplitCell" )
    ];

    public static TableOperation InitialOperation( bool existing, TableOperation requested ) =>
        existing && requested == TableOperation.Insert ? TableOperation.RowBelow : requested;

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Func<TableCommand, Task> dialog, Func<TableTransform, Task> transform )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        foreach ( var action in Actions )
        {
            router.Register( action.Id, () => Execute( action ), () => Unavailable( action ) );
        }
        return;

        Task Execute( TableCommand action )
        {
            if ( action.OpensDialog )
                return dialog( action );
            return current()?.Prepare( action ) is { } edit ? transform( edit ) : Task.CompletedTask;
        }
    } );

    private string? Unavailable( TableCommand action ) => current() is null ? text( "WorkspaceNotIncluded" )
        : editingUnavailable() ?? ( action.Operation == TableOperation.Insert || inTable() ? null : text( "SelectMatchingDocumentObject" ) );
}

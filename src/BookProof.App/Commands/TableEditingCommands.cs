using Vipl.BookProof.RichContent;

namespace Vipl.BookProof.App.Commands;

internal sealed record TableAction( TableCommand Command )
{
    internal string Id => Command.Id;

    internal TableOperation Operation => Command.Operation;

    internal string Title => UiText.Lookup( Command.TitleKey );

    public override string ToString() => Title;
}

internal static class TableEditingCommands
{
    internal static ImmutableArray<TableAction> Actions { get; } = [ .. TableCommands.Actions.Select( command => new TableAction( command ) ) ];

    internal static IEnumerable<CommandDefinition> Definitions => Actions.Select( action =>
        new CommandDefinition( action.Id, action.Title, UiText.Table, Icon: "table" ) );

    internal static IEnumerable<string> Ids => Actions.Select( action => action.Id );
}

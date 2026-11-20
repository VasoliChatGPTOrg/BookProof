using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> InlineCommandIds = [ "bold", "italic", "underline", "strikethrough" ];

    private Control InlineFormattingControls() => Row( InlineCommandIds
        .Concat( CharacterFormattingCommandIds )
        .Select( id =>
    {
        var definition = StudioCommandCatalog.Definitions.Single( definition => definition.Id == id );
        return IconCommand( id, definition.Title, definition.Icon! );
    } )
        .ToArray() );

    private string? InlineFormattingUnavailable()
    {
        if ( ContentEditingUnavailable() is { } reason )
            return reason;
        var buffer = ActiveBuffer!;
        if ( ContentUsesCode )
            return Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && editor.SelectionLength > 0 ? null : UiText.SelectTextForInlineFormatting;
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        return selection is not null && selection.Anchor != selection.Active ? null : UiText.SelectTextForInlineFormatting;
    }

    private async Task ToggleInlineFormattingAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var format = command switch
        {
            "bold" => InlineFormat.Bold,
            "italic" => InlineFormat.Italic,
            "underline" => InlineFormat.Underline,
            _ => InlineFormat.Strikethrough
        };
        await TransformContentAsync( ( source, anchor, active, ct ) => SourceInlineFormatting.Toggle( source, anchor, active, format, ct ), UiText.InlineFormattingUpdatedDraft );
    }

    private void RegisterInlineFormattingCommands() => _commandRouter.Register( InlineCommandIds.ToArray(), ToggleInlineFormattingAsync, _ => InlineFormattingUnavailable() );

    private void AttachInlineFormattingShortcuts()
    {
        AddHandler( KeyDownEvent,
            async ( _, args ) =>
        {
            var id = CommandRouter.Shortcut( args );
            if ( id is null || !InlineCommandIds.Contains( id ) || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( id );
        },
            RoutingStrategies.Tunnel );
    }
}

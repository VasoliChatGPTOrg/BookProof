using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Control InlineFormattingControls() => ContentCommandControls( InlineFormattingCommands.ToggleIds.Concat( InlineFormattingCommands.CharacterIds ) );

    private CharacterFormatting Characters => field ??= new( FormattingAdapter );

    private string? InlineFormattingUnavailable() => Characters.Commands.RangeUnavailable();

    private void RegisterInlineFormattingCommands()
    {
        ContentControlsChanged += Characters.ShowScripts;
        var formatting = Characters.Commands;
        formatting.Register( _commandRouter, Characters.Actions );
    }

    private void AttachInlineFormattingShortcuts()
    {
        AddHandler( KeyDownEvent,
            ( _, args ) => Events.Start( async () =>
        {
            var id = _commandRouter.Shortcut( args );
            if ( id is null || !InlineFormattingCommands.ToggleIds.Contains( id ) || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( id );
        } ),
            RoutingStrategies.Tunnel );
    }
}

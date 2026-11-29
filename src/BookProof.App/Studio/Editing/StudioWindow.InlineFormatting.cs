using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> InlineCommandIds = [ "bold", "italic", "underline", "strikethrough", "script-super" ];

    private Control InlineFormattingControls() => ContentCommandControls( InlineCommandIds.Concat( CharacterFormattingCommandIds ) );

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
            "script-super" => InlineFormat.Superscript,
            _ => InlineFormat.Strikethrough
        };
        if ( format == InlineFormat.Superscript && !Session.Project.Profile.AllowedElements.Contains( HtmlTags.Superscript ) )
        {
            throw new InvalidDataException( BookProof.Core.Localization.ErrorText.ProfileDisallowsInlineFormatting );
        }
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

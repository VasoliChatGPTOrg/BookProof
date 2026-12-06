using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> InlineCommandIds = [ "bold", "italic", "underline", "strikethrough", "script-super", "script-sub" ];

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
            "script-sub" => InlineFormat.Subscript,
            _ => InlineFormat.Strikethrough
        };
        if ( ( format is InlineFormat.Superscript or InlineFormat.Subscript ) && !Session.Project.Profile.AllowedElements.Contains( command == "script-super" ? HtmlTags.Superscript : HtmlTags.Subscript ) )
        {
            throw new InvalidDataException( Vipl.BookProof.Core.Localization.ErrorText.ProfileDisallowsInlineFormatting );
        }
        await TransformContentAsync( ( source, anchor, active, ct ) => SourceInlineFormatting.Toggle( source, anchor, active, format, ct ), UiText.InlineFormattingUpdatedDraft ).ConfigureAwait(false);
    }

    private void UpdateScriptFormattingState()
    {
        ( InlineFormat Common, InlineFormat Present ) state = default;
        if ( InlineFormattingUnavailable() is null )
        {
            var input = PeekContentSelection();
            try
            {
                state = SourceInlineFormatting.Inspect( input.Source.Text, input.Range.Anchor, input.Range.Active );
            }
            catch ( InvalidDataException )
            {
                // The selection can cross markup that does not have a representable text format.
            }
        }
        foreach ( var ( id, format, label ) in new[]
        {
            ( "script-super", InlineFormat.Superscript, UiText.RibbonSuperscript ), ( "script-sub", InlineFormat.Subscript, UiText.RibbonSubscript )
        } )
        {
            var selected = state.Common.HasFlag( format );
            var mixed = !selected && state.Present.HasFlag( format );
            foreach ( var button in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<Button>() )
            {
                button.Classes.Set( "studio-editor-active", selected );
                Describe( button, label, mixed ? UiText.MixedFormattingValues : null );
            }
        }
    }

    private void RegisterInlineFormattingCommands() => _commandRouter.Register( InlineCommandIds.ToArray(), ToggleInlineFormattingAsync, _ => InlineFormattingUnavailable() );

    private void AttachInlineFormattingShortcuts()
    {
        AddHandler( KeyDownEvent,
            ( _, args ) => Events.Start( async () =>
        {
            var id = CommandRouter.Shortcut( args );
            if ( id is null || !InlineCommandIds.Contains( id ) || Views[ State.ActiveSide ].Host?.IsKeyboardFocusWithin != true )
                return;
            args.Handled = true;
            await ExecuteAsync( id ).ConfigureAwait(false);
        } ),
            RoutingStrategies.Tunnel );
    }
}

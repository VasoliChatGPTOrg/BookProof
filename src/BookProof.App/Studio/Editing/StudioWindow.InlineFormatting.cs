using Vipl.BookProof.Validation.Localization;
using Avalonia.Interactivity;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Control InlineFormattingControls() => ContentCommandControls( InlineFormattingCommands.ToggleIds.Concat( InlineFormattingCommands.CharacterIds ) );

    private string? InlineFormattingUnavailable() => ContentEditingUnavailable() ?? ( HasInlineSelection() ? null : FormattingText.SelectTextForInlineFormatting );

    private bool HasInlineSelection()
    {
        var buffer = ActiveBuffer!;
        if ( Selections.UsesCode )
            return Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var editor ) && editor.SelectionLength > 0;
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        return selection is not null && selection.Anchor != selection.Active;
    }

    private async Task ToggleInlineFormattingAsync( string command, InlineFormat format )
    {
        if ( CommandRefused( command ) )
            return;
        if ( format is InlineFormat.Superscript or InlineFormat.Subscript && !Session.Project.Profile.AllowedElements.Contains( format == InlineFormat.Superscript ? HtmlTags.Superscript : HtmlTags.Subscript ) )
        {
            throw new InvalidDataException( ValidationErrors.ProfileDisallowsInlineFormatting );
        }
        await ContentEdits.TransformAsync( ( source, anchor, active, ct ) => SourceInlineFormatting.Toggle( source, anchor, active, format, ct ), FormattingText.InlineFormattingUpdatedDraft );
    }

    private void UpdateScriptFormattingState()
    {
        ( InlineFormat Common, InlineFormat Present ) state = default;
        if ( InlineFormattingUnavailable() is null )
        {
            var input = Selections.Peek();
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
            ( InlineFormattingCommands.Superscript, InlineFormat.Superscript, FormattingText.RibbonSuperscript ), ( InlineFormattingCommands.Subscript, InlineFormat.Subscript, FormattingText.RibbonSubscript )
        } )
        {
            var selected = state.Common.HasFlag( format );
            var mixed = !selected && state.Present.HasFlag( format );
            foreach ( var button in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<Button>() )
            {
                button.Classes.Set( StudioClasses.EditorActive, selected );
                Describe( button, label, mixed ? FormattingText.MixedFormattingValues : null );
            }
        }
    }

    private void RegisterInlineFormattingCommands()
    {
        ContentControlsChanged += UpdateScriptFormattingState;
        InlineFormattingCommands formatting = new( ContentEditingUnavailable, ContentSelectionUnavailable, HasInlineSelection, () => _copiedInlineFormatting is not null );
        formatting.Register( _commandRouter, new( ToggleInlineFormattingAsync, ClearInlineFormattingAsync, CopyInlineFormattingAsync, ApplyCopiedFormattingAsync ) );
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

using Vipl.BookProof.Core.Markup;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
{
    private async Task InlineFormattingAsync()
    {
        // #646, #471 and #632. Formatting owns the nine inline handlers and their availability. Their behavior comes
        // from the original inline commands (#240, #241) and the format painter, which the GUI suite still exercises.
        await Test( "Inline formatting maps each toggle to its format and orders the range, position and painter refusals",
            async () =>
        {
            var selected = false;
            var copied = false;
            string? editing = null;
            string? position = null;
            Speak( "en" );
            ( string Id, InlineFormat Format )? toggled = null;
            string? action = null;
            InlineFormattingCommands commands = new( () => editing, () => position, () => selected, () => copied );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            ( string Id, InlineFormat Format )[] toggles =
            [
                ( "bold", InlineFormat.Bold ),
                ( "italic", InlineFormat.Italic ),
                ( "underline", InlineFormat.Underline ),
                ( "strikethrough", InlineFormat.Strikethrough ),
                ( "script-super", InlineFormat.Superscript ),
                ( "script-sub", InlineFormat.Subscript )
            ];
            InlineFormattingActions actions = new( ( id, format ) =>
                {
                    toggled = ( id, format );
                    return Task.CompletedTask;
                },
                () => Record( "clear" ),
                () => Record( "copy" ),
                () => Record( "apply" ) );
            router.RegisterContentGroup( () => commands.Register( router, actions ) );
            Check( router.ContentChangeCommands.SequenceEqual( [ .. toggles.Select( toggle => toggle.Id ), "clear-formatting", "copy-formatting", "apply-formatting" ] ) );
            Check( InlineFormattingCommands.ToggleIds.SequenceEqual( toggles.Select( toggle => toggle.Id ) ) );
            Check( InlineFormattingCommands.CharacterIds.SequenceEqual( [ "clear-formatting", "copy-formatting", "apply-formatting" ] ) );
            Check( InlineFormattingCommands.Shortcut( "bold" ) == ConsoleKey.B && InlineFormattingCommands.Shortcut( "italic" ) == ConsoleKey.I );
            Check( InlineFormattingCommands.Shortcut( "underline" ) == ConsoleKey.U && InlineFormattingCommands.Shortcut( "strikethrough" ) is null );

            // A caret refuses the toggles and clearing. Copying follows only the content position.
            Check( await router.ExecuteAsync( "bold" ) == English( nameof( FormattingText.SelectTextForInlineFormatting ) ) && toggled is null );
            Check( router.Unavailable( "clear-formatting" ) == English( nameof( FormattingText.SelectTextForInlineFormatting ) ) );
            Check( await router.ExecuteAsync( "copy-formatting" ) is null && action == "copy" );
            position = "no position";
            Check( router.Unavailable( "copy-formatting" ) == position );

            // The painter asks for a captured format before it reports the missing range.
            Speak( "sr-Latn" );
            Check( router.Unavailable( "apply-formatting" ) == Serbian( nameof( FormattingText.CopyInlineFormattingFirst ) ) );
            copied = true;
            Check( router.Unavailable( "apply-formatting" ) == Serbian( nameof( FormattingText.SelectTextForInlineFormatting ) ) );
            editing = "read-only";
            Check( toggles.All( toggle => router.Unavailable( toggle.Id ) == editing ) && router.Unavailable( "apply-formatting" ) == editing );
            editing = null;
            selected = true;
            foreach ( var toggle in toggles )
            {
                Check( await router.ExecuteAsync( toggle.Id ) is null && toggled == toggle );
            }
            Check( await router.ExecuteAsync( "clear-formatting" ) is null && action == "clear" );
            Check( await router.ExecuteAsync( "apply-formatting" ) is null && action == "apply" );
            return;

            Task Record( string id )
            {
                action = id;
                return Task.CompletedTask;
            }
        } );
    }
}

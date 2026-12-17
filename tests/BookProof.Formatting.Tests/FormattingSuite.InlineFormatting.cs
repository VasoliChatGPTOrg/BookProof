using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #646, #471 and #632. Formatting owns the nine inline handlers and their availability. Their behavior comes
    // from the original inline commands (#240, #241) and the format painter, which the GUI suite still exercises.
    [ Fact( DisplayName = "Inline formatting maps each toggle to its format and orders the range, position and painter refusals" ) ]
    public async Task InlineMapping()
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
        ( string Id, InlineFormat Format )[] toggles = [ ( "bold", InlineFormat.Bold ),
            ( "italic", InlineFormat.Italic ),
            ( "underline", InlineFormat.Underline ),
            ( "strikethrough", InlineFormat.Strikethrough ),
            ( "script-super", InlineFormat.Superscript ),
            ( "script-sub", InlineFormat.Subscript ) ];
        InlineFormattingActions actions = new( ( id, format ) =>
        {
            toggled = ( id, format );
            return Task.CompletedTask;
        },
            () => Record( "clear" ),
            () => Record( "copy" ),
            () => Record( "apply" ) );
        router.RegisterContentGroup( () => commands.Register( router, actions ) );
        Assert.True( router.ContentChangeCommands.SequenceEqual( [ .. toggles.Select( toggle => toggle.Id ), "clear-formatting", "copy-formatting", "apply-formatting" ] ) );
        Assert.True( InlineFormattingCommands.ToggleIds.SequenceEqual( toggles.Select( toggle => toggle.Id ) ) );
        Assert.True( InlineFormattingCommands.CharacterIds.SequenceEqual( [ "clear-formatting", "copy-formatting", "apply-formatting" ] ) );
        Assert.True( InlineFormattingCommands.Shortcut( "bold" ) == ConsoleKey.B && InlineFormattingCommands.Shortcut( "italic" ) == ConsoleKey.I );
        Assert.True( InlineFormattingCommands.Shortcut( "underline" ) == ConsoleKey.U && InlineFormattingCommands.Shortcut( "strikethrough" ) is null );
        // A caret refuses the toggles and clearing. Copying follows only the content position.
        Assert.True( await router.ExecuteAsync( "bold" ) == English( nameof( FormattingText.SelectTextForInlineFormatting ) ) && toggled is null );
        Assert.True( router.Unavailable( "clear-formatting" ) == English( nameof( FormattingText.SelectTextForInlineFormatting ) ) );
        Assert.True( await router.ExecuteAsync( "copy-formatting" ) is null && action == "copy" );
        position = "no position";
        Assert.True( router.Unavailable( "copy-formatting" ) == position );
        // The painter asks for a captured format before it reports the missing range.
        Speak( "sr-Latn" );
        Assert.True( router.Unavailable( "apply-formatting" ) == Serbian( nameof( FormattingText.CopyInlineFormattingFirst ) ) );
        copied = true;
        Assert.True( router.Unavailable( "apply-formatting" ) == Serbian( nameof( FormattingText.SelectTextForInlineFormatting ) ) );
        editing = "read-only";
        Assert.True( toggles.All( toggle => router.Unavailable( toggle.Id ) == editing ) && router.Unavailable( "apply-formatting" ) == editing );
        editing = null;
        selected = true;
        foreach ( var toggle in toggles )
        {
            Assert.True( await router.ExecuteAsync( toggle.Id ) is null && toggled == toggle );
        }

        Assert.True( await router.ExecuteAsync( "clear-formatting" ) is null && action == "clear" );
        Assert.True( await router.ExecuteAsync( "apply-formatting" ) is null && action == "apply" );
        return;
        Task Record( string id )
        {
            action = id;
            return Task.CompletedTask;
        }
    }
}

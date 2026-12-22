using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #646, #471 and #632. Formatting owns the nine inline handlers, the colors (#218) and their availability. Their behavior comes
    // from the original inline commands (#240, #241) and the format painter, which the GUI suite still exercises.
    [ Fact( DisplayName = "Inline formatting maps each toggle to its format and orders the range, position and painter refusals" ) ]
    public async Task InlineMapping()
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha beta</p>" );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        router.RegisterContentGroup( () => new CharacterFormatting( host ).Register( router ) );
        ( string Id, InlineFormat Format )[] toggles = [ ( "bold", InlineFormat.Bold ),
            ( "italic", InlineFormat.Italic ),
            ( "underline", InlineFormat.Underline ),
            ( "strikethrough", InlineFormat.Strikethrough ),
            ( "script-super", InlineFormat.Superscript ),
            ( "script-sub", InlineFormat.Subscript ) ];
        string[] ids = [ .. toggles.Select( toggle => toggle.Id ) ];
        string[] characters = [ "clear-formatting", "copy-formatting", "apply-formatting" ];
        string[] colors = [ "color-default", "custom-text-color", "custom-highlight" ];
        Assert.Equal( [ .. ids, .. characters, .. colors ], router.ContentChangeCommands );
        Assert.Equal( ids, InlineFormattingCommands.ToggleIds );
        Assert.Equal( characters, InlineFormattingCommands.CharacterIds );
        Assert.True( InlineFormattingCommands.Shortcut( "bold" ) == ConsoleKey.B && InlineFormattingCommands.Shortcut( "italic" ) == ConsoleKey.I );
        Assert.True( InlineFormattingCommands.Shortcut( "underline" ) == ConsoleKey.U && InlineFormattingCommands.Shortcut( "strikethrough" ) is null );

        // A caret refuses the formats, the colors and clearing. Copying follows only the content position.
        string[] formats = [ .. ids, "clear-formatting", "text-color:#112233", "highlight:#445566", .. colors ];
        host.PlaceCaret( "Alpha" );
        Speak( "en" );
        Assert.Equal( English( nameof( FormattingText.SelectTextForInlineFormatting ) ), await router.ExecuteAsync( "bold" ) );
        Assert.False( host.Buffer.Modified );
        Assert.All( formats, id => Assert.Equal( English( nameof( FormattingText.SelectTextForInlineFormatting ) ), router.Unavailable( id ) ) );
        host.PositionRefusal = "no position";
        Assert.Equal( "no position", router.Unavailable( "copy-formatting" ) );
        host.PositionRefusal = null;

        // The painter asks for a captured format before it reports the missing range.
        Speak( "sr-Latn" );
        Assert.Equal( Serbian( nameof( FormattingText.CopyInlineFormattingFirst ) ), router.Unavailable( "apply-formatting" ) );
        Assert.Null( await router.ExecuteAsync( "copy-formatting" ) );
        Assert.Equal( Serbian( nameof( FormattingText.SelectTextForInlineFormatting ) ), router.Unavailable( "apply-formatting" ) );
        host.EditRefusal = "read-only";
        Assert.All( [ .. formats, "apply-formatting" ], id => Assert.Equal( "read-only", router.Unavailable( id ) ) );
        host.EditRefusal = null;
        foreach ( var ( id, format ) in toggles )
        {
            host.Select( "beta" );
            var draft = host.Buffer.Draft;
            var start = OffsetOf( draft, "beta" );
            var expected = SourceInlineFormatting.Toggle( draft, start, start + "beta".Length, format, ct: TestContext.Current.CancellationToken ).Text;
            Assert.Null( await router.ExecuteAsync( id ) );
            Assert.NotEqual( draft, expected );
            Assert.Equal( expected, host.Buffer.Draft );
        }
    }
}

using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>Keep the picked CSS value and the originating command together until the editor applies the selection.</summary>
public sealed class FontCommands( Func<bool, string> step, Func<bool> smallCapsShown, Func<string, string, string, Task> apply, Action inspect )
{
    private const string Increase = "font-size-increase";
    private const string Decrease = "font-size-decrease";
    private const string SmallCaps = "small-caps";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Increase, nameof( FormattingText.RibbonIncreaseFontSize ), "font-size-increase" ),
        ( Decrease, nameof( FormattingText.RibbonDecreaseFontSize ), "font-size-decrease" ),
        ( SmallCaps, nameof( FormattingText.RibbonSmallCaps ), "change-case" )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.RegisterPrefix( CharacterChoices.FontFamilyCommandPrefix,
            command => apply( command, CssProperties.FontFamily, CharacterStyles.FamilyValue( command[ CharacterChoices.FontFamilyCommandPrefix.Length .. ] ) ),
            unavailable );
        router.RegisterPrefix( CharacterChoices.FontSizeCommandPrefix,
            command => apply( command, CssProperties.FontSize, command[ CharacterChoices.FontSizeCommandPrefix.Length .. ] ),
            unavailable );
        router.Register( Increase, () => ApplyAsync( Increase, CssProperties.FontSize, step( true ) ), unavailable );
        router.Register( Decrease, () => ApplyAsync( Decrease, CssProperties.FontSize, step( false ) ), unavailable );
        router.Register( SmallCaps, () => ApplyAsync( SmallCaps, CssProperties.FontVariantCaps, smallCapsShown() ? "normal" : CharacterChoices.SmallCapsValue ), unavailable );
    }

    private async Task ApplyAsync( string id, string property, string value )
    {
        await apply( id, property, value );
        inspect();
    }
}

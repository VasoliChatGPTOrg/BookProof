using Vipl.BookProof.Modules;
using Vipl.BookProof.Typography.Localization;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #646, #471 and #632. The three case menu choices are exact handlers alongside the eight searchable commands.
    [ Fact( DisplayName = "Typography keeps live selection rules and resolves each case choice in the current language" ) ]
    public async Task LiveTypography()
    {
        var selected = false;
        string? reason = null;
        Speak( "en" );
        string? action = null;
        var pending = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        TypographyCommands commands = new( () => reason, () => selected );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        string[] ids = [ "change-case", "case-sentence", "case-lower", "case-upper", "insert-symbol", "insert-dash", "dash-variants", "quote-pairs", "typography", "insert-nbsp", "insert-soft-hyphen" ];
        TypographyActions actions = new( Preview,
            () => Record( "symbol" ),
            () => Record( "dash" ),
            () => Record( "variants" ),
            () => Record( "quotes" ),
            () => Record( "review" ),
            Insert );
        router.RegisterContentGroup( () => commands.Register( router, actions ) );
        Assert.True( router.ContentChangeCommands.SequenceEqual( ids ) && !router.HasHandler( "case-title" ) );
        Assert.True( await router.ExecuteAsync( "change-case" ) == English( nameof( FormattingText.SelectTextForInlineFormatting ) ) && action is null );
        reason = "invalid";
        Assert.True( ids.All( id => router.Unavailable( id ) == reason ) );
        reason = null;
        Speak( "sr-Latn" );
        selected = true;
        Assert.True( await router.ExecuteAsync( "insert-nbsp" ) == TypographyErrors.PlaceCaretForAuthorCharacter );
        Assert.True( await router.ExecuteAsync( "insert-soft-hyphen" ) == TypographyErrors.PlaceCaretForAuthorCharacter && action is null );
        foreach ( var id in ids.Take( 4 ) )
        {
            Assert.True( await router.ExecuteAsync( id ) is null && action == id );
        }

        foreach ( var ( id, target ) in new[]
        {
            ( "insert-symbol", "symbol" ),
            ( "insert-dash", "dash" ),
            ( "dash-variants", "variants" ),
            ( "quote-pairs", "quotes" ),
            ( "typography", "review" )
        }

        )
        {
            Assert.True( await router.ExecuteAsync( id ) is null && action == target );
        }

        selected = false;
        Assert.True( await router.ExecuteAsync( "insert-nbsp" ) is null && action == "insert-nbsp" );
        var insert = router.ExecuteAsync( "insert-soft-hyphen" );
        Assert.True( !insert.IsCompleted && action == "insert-soft-hyphen" );
        pending.SetResult();
        Assert.True( await insert is null );
        return;
        Task Preview( string id, ImmutableArray<CaseChoice> choices )
        {
            CaseChoice[] expected = [ new( TextTransform.SentenceCase, Serbian( nameof( FormattingText.RibbonSentenceCase ) ) ),
                new( TextTransform.Lowercase, Serbian( nameof( FormattingText.RibbonLowercase ) ) ),
                new( TextTransform.Uppercase, Serbian( nameof( FormattingText.RibbonUppercase ) ) ) ];
            var index = Array.IndexOf( ids, id );
            Assert.True( index == 0 ? choices.SequenceEqual( expected ) : choices.Length == 1 && choices[ 0 ] == expected[ index - 1 ] );
            return Record( id );
        }

        Task Insert( string id, AuthorCharacter character, string status )
        {
            action = id;
            if ( id == "insert-nbsp" )
            {
                Assert.True( character == AuthorCharacter.NonbreakingSpace && status == Serbian( nameof( FormattingText.NonbreakingSpaceInserted ) ) );
                return Task.CompletedTask;
            }

            Assert.True( character == AuthorCharacter.SoftHyphen && status == Serbian( nameof( FormattingText.SoftHyphenInserted ) ) );
            return pending.Task;
        }

        Task Record( string id )
        {
            action = id;
            return Task.CompletedTask;
        }
    }
}

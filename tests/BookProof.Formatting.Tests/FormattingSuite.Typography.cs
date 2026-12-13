using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting.Tests;

internal sealed partial class FormattingSuite
{
    private async Task TypographyAsync()
    {
        // #646, #471 and #632. The three case menu choices are exact handlers alongside the eight searchable commands.
        await Test( "Typography keeps live selection rules and resolves each case choice in the current language",
            async () =>
        {
            var selected = false;
            string? reason = null;
            var locale = "en";
            string? action = null;
            var pending = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            TypographyCommands commands = new( () => reason, () => selected, key => locale + key );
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
            Check( router.ContentChangeCommands.SequenceEqual( ids ) && !router.HasHandler( "case-title" ) );
            Check( await router.ExecuteAsync( "change-case" ) == "enSelectTextForInlineFormatting" && action is null );
            reason = "invalid";
            Check( ids.All( id => router.Unavailable( id ) == reason ) );
            reason = null;
            locale = "sr";
            selected = true;
            Check( await router.ExecuteAsync( "insert-nbsp" ) == ErrorText.PlaceCaretForAuthorCharacter );
            Check( await router.ExecuteAsync( "insert-soft-hyphen" ) == ErrorText.PlaceCaretForAuthorCharacter && action is null );
            foreach ( var id in ids.Take( 4 ) )
            {
                Check( await router.ExecuteAsync( id ) is null && action == id );
            }
            foreach ( var ( id, target ) in new[]
            {
                ( "insert-symbol", "symbol" ), ( "insert-dash", "dash" ), ( "dash-variants", "variants" ), ( "quote-pairs", "quotes" ), ( "typography", "review" )
            } )
            {
                Check( await router.ExecuteAsync( id ) is null && action == target );
            }
            selected = false;
            Check( await router.ExecuteAsync( "insert-nbsp" ) is null && action == "insert-nbsp" );
            var insert = router.ExecuteAsync( "insert-soft-hyphen" );
            Check( !insert.IsCompleted && action == "insert-soft-hyphen" );
            pending.SetResult();
            Check( await insert is null );
            return;

            Task Preview( string id, ImmutableArray<CaseChoice> choices )
            {
                CaseChoice[] expected = [ new( TextTransform.SentenceCase, "srRibbonSentenceCase" ),
                    new( TextTransform.Lowercase, "srRibbonLowercase" ), new( TextTransform.Uppercase, "srRibbonUppercase" ) ];
                var index = Array.IndexOf( ids, id );
                Check( index == 0 ? choices.SequenceEqual( expected ) : choices.Length == 1 && choices[ 0 ] == expected[ index - 1 ] );
                return Record( id );
            }

            Task Insert( string id, AuthorCharacter character, string status )
            {
                action = id;
                if ( id == "insert-nbsp" )
                {
                    Check( character == AuthorCharacter.NonbreakingSpace && status == "srNonbreakingSpaceInserted" );
                    return Task.CompletedTask;
                }
                Check( character == AuthorCharacter.SoftHyphen && status == "srSoftHyphenInserted" );
                return pending.Task;
            }

            Task Record( string id )
            {
                action = id;
                return Task.CompletedTask;
            }
        } );
    }
}

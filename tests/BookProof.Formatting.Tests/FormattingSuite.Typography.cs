using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Typography.Localization;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    private static readonly string[] _caseCommands = [ "change-case", "case-sentence", "case-lower", "case-upper" ];

    // #646, #471 and #632. The three case menu choices are exact handlers alongside the searchable commands. The module registers
    // all of them itself (#581), so each one is checked by the dialog that it opens.
    [ AvaloniaFact( DisplayName = "Typography keeps live selection rules and resolves each case choice in the current language" ) ]
    public async Task LiveTypography()
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha beta</p>" );
        var router = TypographyRouter( host );
        string[] ranges = [ .. _caseCommands, "expand-ligatures" ];
        string[] carets = [ "insert-nbsp", "insert-soft-hyphen" ];
        string[] both = [ "insert-symbol", "insert-dash", "dash-variants", "quote-pairs", "typography", "dehyphenate", "transliterate",
            "transliterate-to-cyrillic", "transliterate-to-latin", "cleanup-confusables", "cleanup-whitespace", "cleanup-unicode" ];
        string[] ids = [ .. ranges, .. carets, .. both ];
        Assert.Equal( ids, router.ContentChangeCommands );
        Assert.False( router.HasHandler( "case-title" ) );

        Speak( "en" );
        host.PlaceCaret( "Alpha" );
        Assert.All( ranges, id => Assert.Equal( English( nameof( FormattingText.SelectTextForInlineFormatting ) ), router.Unavailable( id ) ) );
        Assert.All( [ .. carets, .. both ], id => Assert.Null( router.Unavailable( id ) ) );
        host.Refusal = "invalid";
        Assert.All( ids, id => Assert.Equal( "invalid", router.Unavailable( id ) ) );
        host.Refusal = null;
        Speak( "sr-Latn" );
        host.Select( "Alpha" );
        Assert.All( carets, id => Assert.Equal( TypographyErrors.PlaceCaretForAuthorCharacter, router.Unavailable( id ) ) );
        Assert.All( [ .. ranges, .. both ], id => Assert.Null( router.Unavailable( id ) ) );

        string[] cases = [ Serbian( nameof( FormattingText.RibbonSentenceCase ) ), Serbian( nameof( FormattingText.RibbonLowercase ) ),
            Serbian( nameof( FormattingText.RibbonUppercase ) ) ];
        for ( var index = 0; index < _caseCommands.Length; index ++ )
        {
            await Offers( _caseCommands[ index ], FormattingText.RibbonChangeCase, index == 0 ? cases : [ cases[ index - 1 ] ] );
        }

        await Offers( "expand-ligatures", FormattingText.RibbonLigatures, ControlsText.OptimizationSelection );
        await Offers( "cleanup-confusables", FormattingText.RibbonConfusableCharacters, ControlsText.OptimizationSelection );
        await OffersWays( "dehyphenate", FormattingText.RibbonDehyphenate, FormattingText.JoinOcrLineWraps, FormattingText.RemoveDiscretionaryHyphens );
        await OffersWays( "transliterate", FormattingText.RibbonTransliterate, FormattingText.RibbonLatinCyrillic, FormattingText.RibbonCyrillicLatin );
        await OffersWays( "transliterate-to-cyrillic", FormattingText.RibbonTransliterate, FormattingText.RibbonLatinCyrillic );
        await OffersWays( "transliterate-to-latin", FormattingText.RibbonTransliterate, FormattingText.RibbonCyrillicLatin );
        await OffersWays( "cleanup-whitespace", FormattingText.RibbonWhitespaceCleanup, FormattingText.NormalizeWhitespaceKeepNonbreaking, FormattingText.NormalizeWhitespaceIncludeNonbreaking );
        await OffersWays( "cleanup-unicode", FormattingText.RibbonUnicodeNormalization, FormattingText.NormalizationCompose, FormattingText.NormalizationDecompose );
        Assert.False( host.Buffer.Modified );
        return;

        Task OffersWays( string id, string title, params string[] ways ) =>
            Offers( id, title, [ .. ways.Select( way => ControlsText.Format( ControlsText.TwoPartDetail, way, ControlsText.OptimizationSelection ) ) ] );

        async Task Offers( string id, string title, params string[] expected )
        {
            string[] offered = [];
            host.Answer = view =>
            {
                Assert.Equal( title, view.Title );
                offered = [ .. Choices( view ).Items.Select( choice => choice!.ToString()! ) ];
                return null;
            };
            Assert.Null( await router.ExecuteAsync( id ) );
            Assert.Equal( expected, offered );
        }
    }

    // #646 and #471, with the commands of #239 (8891740c6) and #354 (d61c4aa88). A command waits for its dialog. The answer changes only
    // the text that was selected when the dialog opened, and is refused when the user has gone on to another place.
    [ AvaloniaFact( DisplayName = "A typography command waits for its dialog and changes only the text it was opened for" ) ]
    public async Task AppliesTypographyAnswers()
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha <em>beta</em></p>" );
        var router = TypographyRouter( host );
        host.Select( "beta" );
        host.Answer = view =>
        {
            host.Select( "Alpha" );
            return Confirmed( view );
        };
        foreach ( var id in new[] { "insert-dash", "quote-pairs", "case-upper" } )
        {
            Assert.Null( await router.ExecuteAsync( id ) );
            Assert.Equal( [ ControlsText.TypographyContextChanged ], host.Shown() );
            host.Select( "beta" );
        }
        Assert.False( host.Buffer.Modified );

        TaskCompletionSource closing = new( TaskCreationOptions.RunContinuationsAsynchronously );
        host.Closing = closing.Task;
        host.Answer = Confirmed;
        var command = router.ExecuteAsync( "quote-pairs" );
        Assert.True( !command.IsCompleted && !host.Buffer.Modified );
        closing.SetResult();
        Assert.Null( await command );
        await Applies( "case-upper", "beta", "<p>Alpha <em>“BETA”</em></p>", ControlsText.Format( ControlsText.TypographyApplied, 4 ) );
        await Applies( "insert-dash", "BETA", "<p>Alpha <em>“–”</em></p>", FormattingText.CharacterInserted );
        await Applies( "dash-variants", "“", "<p>Alpha <em>-–”</em></p>", FormattingText.CharacterInserted );

        host.PlaceCaret( "pha" );
        host.DesignFocused = true;
        Assert.Null( await router.ExecuteAsync( "insert-soft-hyphen" ) );
        Assert.Contains( "<p>Al\u00ADpha ", host.Buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ FormattingText.SoftHyphenInserted, "status", "resumed" ], host.Shown() );
        host.PlaceCaret( "<em>" );
        Assert.Null( await router.ExecuteAsync( "insert-nbsp" ) );
        Assert.Contains( "<p>Al\u00ADpha \u00A0<em>", host.Buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ FormattingText.NonbreakingSpaceInserted, "status", "resumed" ], host.Shown() );
        return;

        async Task Applies( string id, string selected, string expected, string status )
        {
            host.Shown();
            host.Select( selected );
            Assert.Null( await router.ExecuteAsync( id ) );
            Assert.Contains( expected, host.Buffer.Draft, StringComparison.Ordinal );
            Assert.Equal( [ status, "status" ], host.Shown() );
        }

        static object? Confirmed( DialogView view )
        {
            var closed = Results( view );
            Click( view.GetLogicalDescendants().OfType<Button>().Single( button => button.IsDefault ) );
            return Assert.Single( closed );
        }
    }

    // #355 (d61c4aa88) keeps whole child elements inside the marks. A selection of exactly one such element was refused (found with #646).
    [ Theory( DisplayName = "Quotation marks go around one whole inline element and stand directly before it" ) ]
    [ InlineData( "<p>Alpha |<em>beta</em>|</p>", "<p>Alpha “<em>beta</em>”</p>" ) ]
    [ InlineData( "<p>Alpha |<em>beta</em></p>", "<p>Alpha “”<em>beta</em></p>" ) ]
    public void QuotesInlineElement( string marked, string expected )
    {
        var parts = XhtmlSource( marked ).Split( '|' );
        var start = parts[ 0 ].Length;
        var end = parts.Length == 3 ? start + parts[ 1 ].Length : start;
        var pair = SourceQuotes.Pairs.First( pair => pair is { Open: "“", Close: "”" } );
        var result = SourceQuotes.Wrap( string.Concat( parts ), end, start, pair, TestContext.Current.CancellationToken );
        Assert.Contains( expected, result.Text, StringComparison.Ordinal );
        Assert.Equal( ( start + 1, end + 1 ), ( result.Anchor, result.Active ) );
    }

    private static CommandRegistry<ICommandDeclaration> TypographyRouter( ITypographyHost host )
    {
        // The preview takes the height of its list from the shared layout.
        Application.Current!.Styles.Add( new StudioMetrics() );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        router.RegisterContentGroup( () => new TypographyCommands( host ).Register( router ) );
        return router;
    }

    private static ComboBox Choices( DialogView view ) => view.GetLogicalDescendants().OfType<ComboBox>().Single();
}

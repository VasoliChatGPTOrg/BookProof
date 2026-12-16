using System.Globalization;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditTypographyAsync() => ContentEdits.RunDialogAsync( TypographyCommands.Review,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var resumeEditing = !Selections.UsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var language = await SourceContentEdits.DescribeAsync( input, work, TypographyText.LanguageAt );
        if ( !Current() )
            return;
        var preview = await Dialogs.TypographyAsync( this, new( input.Source.Text, input.Range.Anchor, input.Range.Active, language, State.TypographyCorrections ) );
        if ( preview is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        if ( preview.Before != input.Source.Text )
        {
            throw new InvalidDataException( FormattingText.TypographyPreviewDoesNotMatchDraft );
        }
        var applied = await ContentEdits.TransformAsync( input, ( _, anchor, active, _ ) => preview.Result( anchor, active ),
            UiText.Format( FormattingText.TypographyApplied, preview.Changes.Length ), Current );
        if ( !applied || !Selections.OwnsSource( input.Source ) )
            return;
        State.TypographyCorrections = preview.Options;
        if ( resumeEditing )
        {
            ResumeContentParagraph( input.Source.Buffer );
        }

        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private async Task InsertAuthorCharacterAsync( string command, AuthorCharacter character, string message )
    {
        if ( CommandRefused( command ) )
            return;
        var input = Selections.Capture();
        var resumeEditing = !Selections.UsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var applied = await ContentEdits.TransformAsync( input,
            ( source, _, _, ct ) =>
            {
                var range = SourceSelectionState.TextRange( input );
                return SourceCharacters.Insert( source, range.Anchor, range.Active, character, ct );
            },
            message );
        if ( applied && resumeEditing && Selections.OwnsSource( input.Source ) )
        {
            ResumeContentParagraph( input.Source.Buffer );
        }
    }

    private Task InsertDashAsync() => InsertCharacterAsync( TypographyCommands.Dash,
        () => DialogViewWindow.ShowAsync<string?>( this, new TextChoiceDialog( FormattingText.RibbonDash,
            [ new( "–", FormattingText.EnDashChoice ), new( "—", FormattingText.EmDashChoice ) ], ControlsText.Insert ) ) );

    private static ViewChoice<string> DashChoice( string character, string name ) =>
        new( character, UiText.Format( FormattingText.CharacterChoice, character == SourceDashes.SoftHyphen ? FormattingText.InvisibleCharacter : character, name, SourceDashes.CodePoint( character ) ) );

    private Task InsertDashVariantAsync() => InsertCharacterAsync( TypographyCommands.Variants,
        () => DialogViewWindow.ShowAsync<string?>( this, new TextChoiceDialog( FormattingText.RibbonDash,
            [
                DashChoice( SourceDashes.HyphenMinus, FormattingText.DashHyphenMinus ),
                DashChoice( SourceDashes.Hyphen, FormattingText.DashHyphen ),
                DashChoice( SourceDashes.NonbreakingHyphen, FormattingText.DashNonbreakingHyphen ),
                DashChoice( SourceDashes.FigureDash, FormattingText.DashFigure ),
                DashChoice( SourceDashes.EnDash, FormattingText.DashEn ),
                DashChoice( SourceDashes.EmDash, FormattingText.DashEm ),
                DashChoice( SourceDashes.HorizontalBar, FormattingText.DashHorizontalBar ),
                DashChoice( SourceDashes.Minus, FormattingText.DashMinus ),
                DashChoice( SourceDashes.SoftHyphen, FormattingText.DashSoftHyphen )
        ],
            ControlsText.Insert ) ) );

    /// <summary>The author picks a pair by its exact characters; the locale in a label describes common use, not a rule.</summary>
    private static ViewChoice<string>[] QuotationChoices()
    {
        string[] names = [ FormattingText.QuoteEnglishDouble, FormattingText.QuoteEnglishSingle, FormattingText.QuoteLowHighSerbian, FormattingText.QuoteLowHighCentral, FormattingText.QuoteGuillemets,
            FormattingText.QuoteReversedGuillemets, FormattingText.QuoteSingleGuillemets, FormattingText.QuoteStraightDouble, FormattingText.QuoteStraightSingle ];
        return [ .. SourceQuotes.Pairs.Select( ( pair, index ) => new ViewChoice<string>( index.ToString( CultureInfo.InvariantCulture ),
            UiText.Format( FormattingText.QuotationChoice, pair.Open, pair.Close, names[ index ] ) ) ) ];
    }

    private Task WrapInQuotationMarksAsync() => ContentEdits.RunDialogAsync( TypographyCommands.Quotes,
        async ( context, work ) =>
    {
        if ( await DialogViewWindow.ShowAsync<string?>( this, new TextChoiceDialog( UiText.RibbonQuotes, QuotationChoices(), ControlsText.Insert ) ) is not { } chosen )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        var pair = SourceQuotes.Pairs[ int.Parse( chosen, CultureInfo.InvariantCulture ) ];
        var input = context.Selection;
        var range = SourceSelectionState.TextRange( input );
        await ContentEdits.TransformAsync( input,
            ( source, _, _, ct ) => SourceQuotes.Wrap( source, range.Anchor, range.Active, pair, ct ),
            FormattingText.QuotationMarksInserted,
            Current );
        return;
        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task<string?> ChooseSymbolAsync() => DialogViewWindow.ShowAsync<string?>( this, new UnicodeInsertionDialog() );

    private Task InsertCharacterAsync( string command, Func<Task<string?>> chooseCharacter ) => ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        if ( await chooseCharacter() is not { } character )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        var input = context.Selection;
        var range = SourceSelectionState.TextRange( input );
        await ContentEdits.TransformAsync( input,
            ( source, _, _, ct ) => SourcePaste.Apply( source, range.Anchor, range.Active, new( character, null ), PasteMode.MatchTargetStyle, context.Profile, ct ),
            FormattingText.CharacterInserted,
            Current );
        return;
        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task PreviewCaseAsync( string command, ImmutableArray<CaseChoice> choices ) => PreviewTextTransformAsync( command,
        FormattingText.RibbonChangeCase,
        ( input, ct ) =>
        [
            .. choices
                .Select( option => new ViewChoice<SourceCleanupPreview>(
                    SourceTextTransform.Preview( input.Source.Text,
                        input.Range.Anchor,
                        input.Range.Active,
                        option.Mode,
                        input.Source.Book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value,
                        ct ),
                    option.Label ) )
        ] );

    private Task PreviewTextTransformAsync( string command, string title, Func<ContentSelection, CancellationToken, ViewChoice<SourceCleanupPreview>[]> plan, bool selectOccurrences = false ) =>
        ContentEdits.RunDialogAsync( command,
            async ( context, work ) =>
        {
            var choices = await Task.Run( () => plan( context.Selection, work.Token ), work.Token );
            if ( !Current() )
                return;
            var result = await DialogViewWindow.ShowAsync<SourceCleanupPreview?>( this, new TextTransformDialog( title, choices, selectOccurrences ) );
            if ( result is null )
                return;
            if ( !Current() )
            {
                GlobalStatus.Text = UiText.TypographyContextChanged;
                return;
            }
            await ContentEdits.TransformAsync( context.Selection,
                ( _, anchor, active, _ ) => new( result.After, result.MapOffset( anchor ), result.MapOffset( active ) ),
                UiText.Format( FormattingText.TypographyApplied, result.Changes.Count ),
                Current );
            return;
            bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
        } );

    private static ( int Start, int End, string Scope ) ReviewTextScope( ContentSelection input ) =>
        input.Range.Anchor != input.Range.Active
            ? ( input.Range.Anchor, input.Range.Active, ControlsText.OptimizationSelection )
            : ( 0, input.Source.Text.Length, FormattingText.OptimizationCurrentHtml );

    private Task PreviewNormalizationAsync() => PreviewTextTransformAsync( "cleanup-unicode",
        UiText.RibbonUnicodeNormalization,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return
            [
                .. new[]
                {
                    ( TextTransform.Compose, FormattingText.NormalizationCompose ), ( TextTransform.Decompose, FormattingText.NormalizationDecompose )
                }
                    .Select( option => new ViewChoice<SourceCleanupPreview>(
                        SourceTextTransform.Preview( input.Source.Text, start, end, option.Item1, ct: ct ),
                        UiText.Format( ControlsText.TwoPartDetail, option.Item2, scope ) ) )
            ];
        } );

    private Task PreviewLigaturesAsync() => PreviewTextTransformAsync( "expand-ligatures",
        UiText.RibbonLigatures,
        ( input, ct ) => [ new( SourceTextTransform.Preview( input.Source.Text, input.Range.Anchor, input.Range.Active, TextTransform.ExpandLigatures, ct: ct ),
            ControlsText.OptimizationSelection ) ],
        selectOccurrences: true );

    private Task PreviewWhitespaceAsync() => PreviewTextTransformAsync( "cleanup-whitespace",
        UiText.RibbonWhitespaceCleanup,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return
            [
                Choice( false, FormattingText.NormalizeWhitespaceKeepNonbreaking ),
                Choice( true, FormattingText.NormalizeWhitespaceIncludeNonbreaking )
            ];

            ViewChoice<SourceCleanupPreview> Choice( bool includeNonbreaking, string caption ) => new(
                SourceTextTransform.PreviewWhitespace( input.Source.Text, start, end, input.Source.Book, input.Source.Buffer.Path, includeNonbreaking, ct ),
                UiText.Format( ControlsText.TwoPartDetail, caption, scope ) );
        } );

    private Task InspectTextAsync<T>( string command, Func<string, int, int, CancellationToken, ImmutableArray<T>> inspect,
        Func<ImmutableArray<T>, string, DialogView> createDialog ) => ContentEdits.RunDialogAsync( command,
            async ( context, work ) =>
    {
        var input = context.Selection;
        var ( start, end, scope ) = ReviewTextScope( input );
        var findings = await Task.Run( () => inspect( input.Source.Text, start, end, work.Token ), work.Token );
        if ( !Current() )
            return;
        if ( await DialogViewWindow.ShowAsync<SourceTextRange?>( this, createDialog( findings, scope ) ) is { } target && Current() )
        {
            await OpenExplorerLocationAsync( new DocumentLocation( input.Source.Buffer.Side, input.Source.Buffer.Path )
            {
                SourceOffset = target.Offset
            } );
        }

        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task PreviewConfusablesAsync() => PreviewTextTransformAsync( "cleanup-confusables",
        UiText.RibbonConfusableCharacters,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return [ new( ScriptDiagnostics.PreviewConfusables( input.Source.Text, start, end, ct ), scope ) ];
        },
        selectOccurrences: true );

    private Task PreviewTransliterationAsync( string command ) => PreviewTextTransformAsync( command,
        UiText.RibbonTransliterate,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            var includeUnspecified = input.Range.Anchor != input.Range.Active ||
                input.Source.Book.Metadata.Any( item => item.Name == "language" && ( item.Value == "sr" || item.Value.StartsWith( "sr-", StringComparison.OrdinalIgnoreCase ) ) );
            return
            [
                .. new[]
                {
                    ( Id: "transliterate-to-cyrillic", ToCyrillic: true, Caption: UiText.RibbonLatinCyrillic ),
                    ( Id: "transliterate-to-latin", ToCyrillic: false, Caption: UiText.RibbonCyrillicLatin )
                }
                    .Where( option => command == "transliterate" || option.Id == command )
                    .Select( option => new ViewChoice<SourceCleanupPreview>( SerbianTransliteration.Preview( input.Source.Text, start, end, option.ToCyrillic, includeUnspecified, ct ),
                        UiText.Format( ControlsText.TwoPartDetail, option.Caption, scope ) ) )
            ];
        },
        selectOccurrences: true );

    private Task PreviewDehyphenationAsync() => PreviewTextTransformAsync( "dehyphenate",
        UiText.RibbonDehyphenate,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return
            [
                Choice( false, FormattingText.JoinOcrLineWraps ),
                Choice( true, FormattingText.RemoveDiscretionaryHyphens )
            ];

            ViewChoice<SourceCleanupPreview> Choice( bool softHyphens, string caption ) => new(
                OcrHyphenation.Preview( input.Source.Text, start, end, softHyphens, ct ),
                UiText.Format( ControlsText.TwoPartDetail, caption, scope ) );
        },
        selectOccurrences: true );

    private void RegisterTypographyCommands()
    {
        _commandRouter.Register( "dehyphenate", PreviewDehyphenationAsync, ContentEditingUnavailable );
        _commandRouter.Register( [ "transliterate", "transliterate-to-cyrillic", "transliterate-to-latin" ], PreviewTransliterationAsync, _ => ContentEditingUnavailable() );
        _commandRouter.Register( "cleanup-confusables", PreviewConfusablesAsync, ContentEditingUnavailable );
        _commandRouter.Register( "cleanup-mixed", () => InspectTextAsync( "cleanup-mixed", ScriptDiagnostics.Inspect, ( findings, scope ) => new ScriptFindingsDialog( findings, scope ) ), ContentEditingUnavailable );
        _commandRouter.Register( "cleanup-repeated", () => InspectTextAsync( "cleanup-repeated", RepeatedText.Inspect, ( findings, scope ) => new RepeatedTextDialog( findings, scope ) ), ContentEditingUnavailable );
        _commandRouter.Register( "book-languages", ShowLanguageInventoryAsync, RevisionUnavailable );
        _commandRouter.Register( "cleanup-whitespace", PreviewWhitespaceAsync, ContentEditingUnavailable );
        RegisterProofingSettings();
        RegisterProofingNavigation();
        RegisterProofingCorrections();
        RegisterProofingScans();
        _commandRouter.Register( "expand-ligatures", PreviewLigaturesAsync, InlineFormattingUnavailable );
        _commandRouter.Register( "cleanup-unicode", PreviewNormalizationAsync, ContentEditingUnavailable );
        TypographyCommands typography = new( ContentEditingUnavailable, HasInlineSelection );
        typography.Register( _commandRouter,
            new( PreviewCaseAsync, () => InsertCharacterAsync( TypographyCommands.Symbol, ChooseSymbolAsync ),
                InsertDashAsync, InsertDashVariantAsync, WrapInQuotationMarksAsync, EditTypographyAsync, InsertAuthorCharacterAsync ) );
    }
}

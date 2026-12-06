namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static readonly ImmutableArray<string> TypographyCommandIds = [ "typography", "insert-nbsp", "insert-soft-hyphen", "insert-dash", "insert-symbol" ];

    private Task EditTypographyAsync() => RunContentDialogAsync( "typography",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var resumeEditing = !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var language = await DescribeContentAsync( input, work, SourceTypography.LanguageAt ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var preview = await Dialogs.TypographyAsync( this, new( input.Source.Text, input.Range.Anchor, input.Range.Active, language, State.TypographyCorrections ) ).ConfigureAwait(false);
        if ( preview is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        if ( preview.Before != input.Source.Text )
        {
            throw new InvalidDataException( UiText.TypographyPreviewDoesNotMatchDraft );
        }
        var applied = await TransformContentAsync( input, ( _, anchor, active, _ ) => preview.Result( anchor, active ),
            UiText.Format( UiText.TypographyApplied, preview.Changes.Length ), Current ).ConfigureAwait(false);
        if ( applied && OwnsSource( input.Source ) )
        {
            State.TypographyCorrections = preview.Options;
            if ( resumeEditing )
            {
                ResumeContentParagraph( input.Source.Buffer );
            }
        }

        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private async Task InsertAuthorCharacterAsync( string command )
    {
        if ( CommandRefused( command ) )
            return;
        var character = command == "insert-nbsp" ? AuthorCharacter.NonbreakingSpace : AuthorCharacter.SoftHyphen;
        var input = CaptureContentSelection();
        var resumeEditing = !ContentUsesCode && _activeText?.IsKeyboardFocusWithin == true;
        var applied = await TransformContentAsync( input,
            ( source, _, _, ct ) =>
            {
                var range = ContentTextRange( input );
                return SourceCharacters.Insert( source, range.Anchor, range.Active, character, ct );
            },
            command == "insert-nbsp" ? UiText.NonbreakingSpaceInserted : UiText.SoftHyphenInserted ).ConfigureAwait(false);
        if ( applied && resumeEditing && OwnsSource( input.Source ) )
        {
            ResumeContentParagraph( input.Source.Buffer );
        }
    }

    private Task InsertDashAsync() => InsertCharacterAsync( "insert-dash", () => new TextChoiceDialog( UiText.RibbonDash,
        [ new( "–", UiText.EnDashChoice ), new( "—", UiText.EmDashChoice ) ], UiText.Insert ) );

    private static ViewChoice<string> DashChoice( string character, string name ) =>
        new( character, UiText.Format( UiText.CharacterChoice, character == SourceDashes.SoftHyphen ? UiText.InvisibleCharacter : character, name, SourceDashes.CodePoint( character ) ) );

    private Task InsertDashVariantAsync() => InsertCharacterAsync( "dash-variants",
        () => new TextChoiceDialog( UiText.RibbonDash,
            [
                DashChoice( SourceDashes.HyphenMinus, UiText.DashHyphenMinus ),
                DashChoice( SourceDashes.Hyphen, UiText.DashHyphen ),
                DashChoice( SourceDashes.NonbreakingHyphen, UiText.DashNonbreakingHyphen ),
                DashChoice( SourceDashes.FigureDash, UiText.DashFigure ),
                DashChoice( SourceDashes.EnDash, UiText.DashEn ),
                DashChoice( SourceDashes.EmDash, UiText.DashEm ),
                DashChoice( SourceDashes.HorizontalBar, UiText.DashHorizontalBar ),
                DashChoice( SourceDashes.Minus, UiText.DashMinus ),
                DashChoice( SourceDashes.SoftHyphen, UiText.DashSoftHyphen )
        ],
            UiText.Insert ) );

    /// <summary>The author picks a pair by its exact characters; the locale in a label describes common use, not a rule.</summary>
    private static ViewChoice<string>[] QuotationChoices()
    {
        string[] names = [ UiText.QuoteEnglishDouble, UiText.QuoteEnglishSingle, UiText.QuoteLowHighSerbian, UiText.QuoteLowHighCentral, UiText.QuoteGuillemets,
            UiText.QuoteReversedGuillemets, UiText.QuoteSingleGuillemets, UiText.QuoteStraightDouble, UiText.QuoteStraightSingle ];
        return [ .. SourceQuotes.Pairs.Select( ( pair, index ) => new ViewChoice<string>( index.ToString( System.Globalization.CultureInfo.InvariantCulture ),
            UiText.Format( UiText.QuotationChoice, pair.Open, pair.Close, names[ index ] ) ) ) ];
    }

    private Task WrapInQuotationMarksAsync() => RunContentDialogAsync( "quote-pairs",
        async ( context, work ) =>
    {
        if ( await new TextChoiceDialog( UiText.RibbonQuotes, QuotationChoices(), UiText.Insert ).ShowDialog<string?>( this ).ConfigureAwait(false) is not { } chosen )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        var pair = SourceQuotes.Pairs[ int.Parse( chosen, System.Globalization.CultureInfo.InvariantCulture ) ];
        var input = context.Selection;
        var range = ContentTextRange( input );
        await TransformContentAsync( input,
            ( source, _, _, ct ) => SourceQuotes.Wrap( source, range.Anchor, range.Active, pair, ct ),
            UiText.QuotationMarksInserted,
            Current ).ConfigureAwait(false);
        return;
        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private Task InsertCharacterAsync( string command, Func<StudioDialog> createDialog ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        if ( await createDialog().ShowDialog<string?>( this ).ConfigureAwait(false) is not { } character )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.TypographyContextChanged;
            return;
        }
        var input = context.Selection;
        var range = ContentTextRange( input );
        await TransformContentAsync( input,
            ( source, _, _, ct ) => SourcePaste.Apply( source, range.Anchor, range.Active, new( character, null ), PasteMode.MatchTargetStyle, context.Profile, ct ),
            UiText.CharacterInserted,
            Current ).ConfigureAwait(false);
        return;
        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private static ( string Id, TextTransform Mode, string Label )[] CaseCommands =>
        [ ( "case-sentence", TextTransform.SentenceCase, UiText.RibbonSentenceCase ),
            ( "case-lower", TextTransform.Lowercase, UiText.RibbonLowercase ),
            ( "case-upper", TextTransform.Uppercase, UiText.RibbonUppercase ) ];

    private Task PreviewCaseAsync( string command ) => PreviewTextTransformAsync( command,
        UiText.RibbonChangeCase,
        ( input, ct ) => CaseCommands
            .Where( option => command == "change-case" || option.Id == command )
            .Select( option => new ViewChoice<SourceCleanupPreview>(
                SourceTextTransform.Preview( input.Source.Text,
                    input.Range.Anchor,
                    input.Range.Active,
                    option.Mode,
                    input.Source.Book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value,
                    ct ),
                option.Label ) )
            .ToArray() );

    private Task PreviewTextTransformAsync( string command, string title, Func<ContentSelection, CancellationToken, ViewChoice<SourceCleanupPreview>[]> plan, bool selectOccurrences = false ) =>
        RunContentDialogAsync( command,
            async ( context, work ) =>
        {
            var choices = await Task.Run( () => plan( context.Selection, work.Token ), work.Token ).ConfigureAwait(false);
            if ( !Current() )
                return;
            var result = await new TextTransformDialog( title, choices, selectOccurrences ).ShowDialog<SourceCleanupPreview?>( this ).ConfigureAwait(false);
            if ( result is null )
                return;
            if ( !Current() )
            {
                GlobalStatus.Text = UiText.TypographyContextChanged;
                return;
            }
            await TransformContentAsync( context.Selection,
                ( _, anchor, active, _ ) => new( result.After, result.MapOffset( anchor ), result.MapOffset( active ) ),
                UiText.Format( UiText.TypographyApplied, result.Changes.Count ),
                Current ).ConfigureAwait(false);
            return;
            bool Current() => work.IsCurrent && CurrentContentDialog( context );
        } );

    private static ( int Start, int End, string Scope ) ReviewTextScope( ContentSelection input ) =>
        input.Range.Anchor != input.Range.Active
            ? ( input.Range.Anchor, input.Range.Active, UiText.OptimizationSelection )
            : ( 0, input.Source.Text.Length, UiText.OptimizationCurrentHtml );

    private Task PreviewNormalizationAsync() => PreviewTextTransformAsync( "cleanup-unicode",
        UiText.RibbonUnicodeNormalization,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return new[]
            {
                ( TextTransform.Compose, UiText.NormalizationCompose ), ( TextTransform.Decompose, UiText.NormalizationDecompose )
            }
                .Select( option => new ViewChoice<SourceCleanupPreview>(
                    SourceTextTransform.Preview( input.Source.Text, start, end, option.Item1, ct: ct ),
                    UiText.Format( UiText.TwoPartDetail, option.Item2, scope ) ) ).ToArray();
        } );

    private Task PreviewLigaturesAsync() => PreviewTextTransformAsync( "expand-ligatures",
        UiText.RibbonLigatures,
        ( input, ct ) => [ new( SourceTextTransform.Preview( input.Source.Text, input.Range.Anchor, input.Range.Active, TextTransform.ExpandLigatures, ct: ct ),
            UiText.OptimizationSelection ) ],
        selectOccurrences: true );

    private Task PreviewWhitespaceAsync() => PreviewTextTransformAsync( "cleanup-whitespace",
        UiText.RibbonWhitespaceCleanup,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return
            [
                Choice( false, UiText.NormalizeWhitespaceKeepNonbreaking ),
                Choice( true, UiText.NormalizeWhitespaceIncludeNonbreaking )
            ];

            ViewChoice<SourceCleanupPreview> Choice( bool includeNonbreaking, string caption ) => new(
                SourceTextTransform.PreviewWhitespace( input.Source.Text, start, end, input.Source.Book, input.Source.Buffer.Path, includeNonbreaking, ct ),
                UiText.Format( UiText.TwoPartDetail, caption, scope ) );
        } );

    private Task InspectTextAsync<T>( string command, Func<string, int, int, CancellationToken, ImmutableArray<T>> inspect,
        Func<ImmutableArray<T>, string, StudioDialog> createDialog ) => RunContentDialogAsync( command,
            async ( context, work ) =>
    {
        var input = context.Selection;
        var ( start, end, scope ) = ReviewTextScope( input );
        var findings = await Task.Run( () => inspect( input.Source.Text, start, end, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( await createDialog( findings, scope ).ShowDialog<SourceTextRange?>( this ).ConfigureAwait(false) is { } target && Current() )
        {
            await OpenExplorerLocationAsync( new DocumentLocation( input.Source.Buffer.Side, input.Source.Buffer.Path )
            {
                SourceOffset = target.Offset
            } ).ConfigureAwait(false);
        }

        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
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
            return new[]
            {
                ( Id: "transliterate-to-cyrillic", ToCyrillic: true, Caption: UiText.RibbonLatinCyrillic ),
                ( Id: "transliterate-to-latin", ToCyrillic: false, Caption: UiText.RibbonCyrillicLatin )
            }
                .Where( option => command == "transliterate" || option.Id == command )
                .Select( option => new ViewChoice<SourceCleanupPreview>( SerbianTransliteration.Preview( input.Source.Text, start, end, option.ToCyrillic, includeUnspecified, ct ),
                    UiText.Format( UiText.TwoPartDetail, option.Caption, scope ) ) )
                .ToArray();
        },
        selectOccurrences: true );

    private Task PreviewDehyphenationAsync() => PreviewTextTransformAsync( "dehyphenate",
        UiText.RibbonDehyphenate,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return
            [
                Choice( false, UiText.JoinOcrLineWraps ),
                Choice( true, UiText.RemoveDiscretionaryHyphens )
            ];

            ViewChoice<SourceCleanupPreview> Choice( bool softHyphens, string caption ) => new(
                OcrHyphenation.Preview( input.Source.Text, start, end, softHyphens, ct ),
                UiText.Format( UiText.TwoPartDetail, caption, scope ) );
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
        _commandRouter.Register( "proof-options", EditProofingSettingsAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "proof-live", ToggleLiveProofing, ProofingOptionsUnavailable );
        _commandRouter.Register( "proof-rules", EditProofingRulesAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "autocorrect-list", EditAutocorrectListAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "autocorrect-options", EditAutocorrectOptionsAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "manage-languages", EditProofingLanguagesAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "manage-dictionaries", ManageProofingDictionariesAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "import-dictionary", ImportProofingDictionaryAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "export-dictionary", ExportProofingDictionaryAsync, ProofingDictionaryExportUnavailable );
        _commandRouter.Register( [ "add-project-word", "add-personal-word" ], AddProofingTermAsync, _ => AddProofingTermUnavailable() );
        RegisterProofingNavigation();
        _commandRouter.Register( "replace-proof-issue", ReplaceProofingIssueAsync, ProofingReplacementUnavailable );
        _commandRouter.Register( "replace-all-proof", ReplaceMatchingProofingIssuesAsync, ProofingReplacementUnavailable );
        _commandRouter.Register( "replace-listed-proof", ReplaceListedProofingIssuesAsync, ListedProofingReplacementUnavailable );
        _commandRouter.Register( "proof-no-language", EditProofingExclusionAsync, EditProofingExclusionsUnavailable );
        _commandRouter.Register( "ignore-once", IgnoreProofingOccurrence, IgnoreProofingUnavailable );
        _commandRouter.Register( "ignore-all", IgnoreMatchingProofingIssuesAsync, IgnoreProofingUnavailable );
        _commandRouter.Register( "manage-ignore", ManageProofingIgnoresAsync, ProofingOptionsUnavailable );
        _commandRouter.Register( "proof-check", RunProofingAsync, ProofingScopeUnavailable );
        _commandRouter.Register( "proof-spelling", RunSpellingProofingAsync, ProofingScopeUnavailable );
        _commandRouter.Register( "proof-grammar", RunGrammarProofingAsync, ProofingScopeUnavailable );
        _commandRouter.Register( "proof-typography", RunTypographyProofingAsync, ProofingScopeUnavailable );
        _commandRouter.Register( "proof-ocr", ShowOcrProofingAsync, OcrProofingUnavailable );
        _commandRouter.Register( "cleanup-ligatures", PreviewProofingLigaturesAsync, ProofingScopeUnavailable );
        _commandRouter.Register( "expand-ligatures", PreviewLigaturesAsync, InlineFormattingUnavailable );
        _commandRouter.Register( "cleanup-unicode", PreviewNormalizationAsync, ContentEditingUnavailable );
        _commandRouter.Register( [ "change-case", .. CaseCommands.Select( option => option.Id ) ], PreviewCaseAsync, _ => InlineFormattingUnavailable() );
        _commandRouter.Register( "insert-symbol", () => InsertCharacterAsync( "insert-symbol", () => new UnicodeInsertionDialog() ), ContentEditingUnavailable );
        _commandRouter.Register( "insert-dash", InsertDashAsync, ContentEditingUnavailable );
        _commandRouter.Register( "dash-variants", InsertDashVariantAsync, ContentEditingUnavailable );
        _commandRouter.Register( "quote-pairs", WrapInQuotationMarksAsync, ContentEditingUnavailable );
        _commandRouter.Register( "typography", EditTypographyAsync, ContentEditingUnavailable );
        _commandRouter.Register( [ "insert-nbsp", "insert-soft-hyphen" ], InsertAuthorCharacterAsync, _ => ContentEditingUnavailable() );
    }
}

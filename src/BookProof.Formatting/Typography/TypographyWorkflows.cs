using System.Globalization;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.SourceEditing;

namespace Vipl.BookProof.Formatting;

public interface ITypographyHost
{
    bool DesignFocused { get; }

    void ResumeParagraph( SourceBuffer buffer );

    void Report( string status );

    Task<T> ShowAsync<T>( DialogView view );

    Task<TypographyPreview?> ReviewAsync( TypographyDialogRequest request );

    Task NavigateAsync( DocumentLocation location );
}

/// <summary>Reviews typography changes and applies the approved preview to the same live selection.</summary>
public sealed class TypographyWorkflows( ITypographyHost host, SourceContentEdits edits )
{
    public TypographyActions Actions => new( PreviewCaseAsync, () => InsertCharacterAsync( TypographyCommands.Symbol, ChooseSymbolAsync ),
        InsertDashAsync, InsertDashVariantAsync, WrapInQuotationMarksAsync, EditTypographyAsync, InsertAuthorCharacterAsync );

    private Task EditTypographyAsync() => edits.RunDialogAsync( TypographyCommands.Review,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var resumeEditing = host.DesignFocused;
        var language = await SourceContentEdits.DescribeAsync( input, work, TypographyText.LanguageAt );
        if ( !Current() )
            return;
        var preview = await host.ReviewAsync( new( input.Source.Text, input.Range.Anchor, input.Range.Active, language, input.Source.Session.Workspace.TypographyCorrections ) );
        if ( preview is null )
            return;
        if ( !Current() )
        {
            host.Report( FormattingText.TypographyContextChanged );
            return;
        }
        if ( preview.Before != input.Source.Text )
        {
            throw new InvalidDataException( FormattingText.TypographyPreviewDoesNotMatchDraft );
        }
        var applied = await edits.TransformAsync( input, ( _, anchor, active, _ ) => preview.Result( anchor, active ),
            ControlsText.Format( FormattingText.TypographyApplied, preview.Changes.Length ), Current );
        if ( !applied || !edits.OwnsSource( input.Source ) )
            return;
        input.Source.Session.Workspace.TypographyCorrections = preview.Options;
        if ( resumeEditing )
        {
            host.ResumeParagraph( input.Source.Buffer );
        }

        return;

        bool Current() => work.IsCurrent && edits.IsCurrent( context );
    } );

    private async Task InsertAuthorCharacterAsync( string command, AuthorCharacter character, string message )
    {
        if ( edits.Capture( command ) is not { } input )
            return;
        var resumeEditing = host.DesignFocused;
        var applied = await edits.TransformAsync( input,
            ( source, _, _, ct ) =>
            {
                var range = SourceSelectionState.TextRange( input );
                return SourceCharacters.Insert( source, range.Anchor, range.Active, character, ct );
            },
            message );
        if ( applied && resumeEditing && edits.OwnsSource( input.Source ) )
        {
            host.ResumeParagraph( input.Source.Buffer );
        }
    }

    private Task InsertDashAsync() => InsertCharacterAsync( TypographyCommands.Dash,
        () => host.ShowAsync<string?>( new TextChoiceDialog( FormattingText.RibbonDash,
            [ new( "–", FormattingText.EnDashChoice ), new( "—", FormattingText.EmDashChoice ) ], ControlsText.Insert ) ) );

    private static ViewChoice<string> DashChoice( string character, string name ) =>
        new( character, ControlsText.Format( FormattingText.CharacterChoice, character == SourceDashes.SoftHyphen ? FormattingText.InvisibleCharacter : character, name, SourceDashes.CodePoint( character ) ) );

    private Task InsertDashVariantAsync() => InsertCharacterAsync( TypographyCommands.Variants,
        () => host.ShowAsync<string?>( new TextChoiceDialog( FormattingText.RibbonDash,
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
            ControlsText.Format( FormattingText.QuotationChoice, pair.Open, pair.Close, names[ index ] ) ) ) ];
    }

    private Task WrapInQuotationMarksAsync() => edits.RunDialogAsync( TypographyCommands.Quotes,
        async ( context, work ) =>
    {
        if ( await host.ShowAsync<string?>( new TextChoiceDialog( FormattingText.RibbonQuotes, QuotationChoices(), ControlsText.Insert ) ) is not { } chosen )
            return;
        if ( !Current() )
        {
            host.Report( FormattingText.TypographyContextChanged );
            return;
        }
        var pair = SourceQuotes.Pairs[ int.Parse( chosen, CultureInfo.InvariantCulture ) ];
        var input = context.Selection;
        var range = SourceSelectionState.TextRange( input );
        await edits.TransformAsync( input,
            ( source, _, _, ct ) => SourceQuotes.Wrap( source, range.Anchor, range.Active, pair, ct ),
            FormattingText.QuotationMarksInserted,
            Current );
        return;
        bool Current() => work.IsCurrent && edits.IsCurrent( context );
    } );

    private Task<string?> ChooseSymbolAsync() => host.ShowAsync<string?>( new UnicodeInsertionDialog() );

    private Task InsertCharacterAsync( string command, Func<Task<string?>> chooseCharacter ) => edits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        if ( await chooseCharacter() is not { } character )
            return;
        if ( !Current() )
        {
            host.Report( FormattingText.TypographyContextChanged );
            return;
        }
        var input = context.Selection;
        var range = SourceSelectionState.TextRange( input );
        await edits.TransformAsync( input,
            ( source, _, _, ct ) => SourcePaste.Apply( source, range.Anchor, range.Active, new( character, null ), PasteMode.MatchTargetStyle, context.Profile, ct ),
            FormattingText.CharacterInserted,
            Current );
        return;
        bool Current() => work.IsCurrent && edits.IsCurrent( context );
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
        edits.RunDialogAsync( command,
            async ( context, work ) =>
        {
            var choices = await Task.Run( () => plan( context.Selection, work.Token ), work.Token );
            if ( !Current() )
                return;
            var result = await host.ShowAsync<SourceCleanupPreview?>( new TextTransformDialog( title, choices, selectOccurrences ) );
            if ( result is null )
                return;
            if ( !Current() )
            {
                host.Report( FormattingText.TypographyContextChanged );
                return;
            }
            await edits.TransformAsync( context.Selection,
                ( _, anchor, active, _ ) => new( result.After, result.MapOffset( anchor ), result.MapOffset( active ) ),
                ControlsText.Format( FormattingText.TypographyApplied, result.Changes.Count ),
                Current );
            return;
            bool Current() => work.IsCurrent && edits.IsCurrent( context );
        } );

    private static ( int Start, int End, string Scope ) ReviewTextScope( ContentSelection input ) =>
        input.Range.Anchor != input.Range.Active
            ? ( input.Range.Anchor, input.Range.Active, ControlsText.OptimizationSelection )
            : ( 0, input.Source.Text.Length, FormattingText.OptimizationCurrentHtml );

    public Task PreviewNormalizationAsync() => PreviewTextTransformAsync( "cleanup-unicode",
        FormattingText.RibbonUnicodeNormalization,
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
                        ControlsText.Format( ControlsText.TwoPartDetail, option.Item2, scope ) ) )
            ];
        } );

    public Task PreviewLigaturesAsync() => PreviewTextTransformAsync( "expand-ligatures",
        FormattingText.RibbonLigatures,
        ( input, ct ) => [ new( SourceTextTransform.Preview( input.Source.Text, input.Range.Anchor, input.Range.Active, TextTransform.ExpandLigatures, ct: ct ),
            ControlsText.OptimizationSelection ) ],
        selectOccurrences: true );

    public Task PreviewWhitespaceAsync() => PreviewTextTransformAsync( "cleanup-whitespace",
        FormattingText.RibbonWhitespaceCleanup,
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
                ControlsText.Format( ControlsText.TwoPartDetail, caption, scope ) );
        } );

    public Task InspectTextAsync<T>( string command, Func<string, int, int, CancellationToken, ImmutableArray<T>> inspect,
        Func<ImmutableArray<T>, string, DialogView> createDialog ) => edits.RunDialogAsync( command,
            async ( context, work ) =>
    {
        var input = context.Selection;
        var ( start, end, scope ) = ReviewTextScope( input );
        var findings = await Task.Run( () => inspect( input.Source.Text, start, end, work.Token ), work.Token );
        if ( !Current() )
            return;
        if ( await host.ShowAsync<SourceTextRange?>( createDialog( findings, scope ) ) is { } target && Current() )
        {
            await host.NavigateAsync( new DocumentLocation( input.Source.Buffer.Side, input.Source.Buffer.Path )
            {
                SourceOffset = target.Offset
            } );
        }

        return;

        bool Current() => work.IsCurrent && edits.IsCurrent( context );
    } );

    public Task PreviewConfusablesAsync() => PreviewTextTransformAsync( "cleanup-confusables",
        FormattingText.RibbonConfusableCharacters,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            return [ new( ScriptDiagnostics.PreviewConfusables( input.Source.Text, start, end, ct ), scope ) ];
        },
        selectOccurrences: true );

    public Task PreviewTransliterationAsync( string command ) => PreviewTextTransformAsync( command,
        FormattingText.RibbonTransliterate,
        ( input, ct ) =>
        {
            var ( start, end, scope ) = ReviewTextScope( input );
            var includeUnspecified = input.Range.Anchor != input.Range.Active ||
                input.Source.Book.Metadata.Any( item => item.Name == "language" && ( item.Value == "sr" || item.Value.StartsWith( "sr-", StringComparison.OrdinalIgnoreCase ) ) );
            return
            [
                .. new[]
                {
                    ( Id: "transliterate-to-cyrillic", ToCyrillic: true, Caption: FormattingText.RibbonLatinCyrillic ),
                    ( Id: "transliterate-to-latin", ToCyrillic: false, Caption: FormattingText.RibbonCyrillicLatin )
                }
                    .Where( option => command == "transliterate" || option.Id == command )
                    .Select( option => new ViewChoice<SourceCleanupPreview>( SerbianTransliteration.Preview( input.Source.Text, start, end, option.ToCyrillic, includeUnspecified, ct ),
                        ControlsText.Format( ControlsText.TwoPartDetail, option.Caption, scope ) ) )
            ];
        },
        selectOccurrences: true );

    public Task PreviewDehyphenationAsync() => PreviewTextTransformAsync( "dehyphenate",
        FormattingText.RibbonDehyphenate,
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
                ControlsText.Format( ControlsText.TwoPartDetail, caption, scope ) );
        },
        selectOccurrences: true );
}

using System.Globalization;
using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.SourceEditing;

namespace Vipl.BookProof.Formatting;

/// <summary>What the typography commands need from the workspace: its selected content, its dialogs and the paragraph being typed in.</summary>
public interface ITypographyHost
{
    SourceContentEdits ContentEdits { get; }
    bool DesignFocused { get; }

    /// <summary>Why the selected content cannot be edited now, or null.</summary>
    string? EditingUnavailable();

    void ResumeParagraph( SourceBuffer buffer );

    Task<T> ShowAsync<T>( DialogView view );

    Task<TypographyPreview?> ReviewAsync( TypographyDialogRequest request );
}

/// <summary>Reviews typography changes and applies the approved preview to the same live selection.</summary>
internal sealed class TypographyWorkflows( ITypographyHost host )
{
    public Task CorrectAsync() => host.ContentEdits.RunAsync( TypographyCommands.Review,
        async edit =>
    {
        var resumeEditing = host.DesignFocused;
        var workspace = edit.Session.Workspace;
        var language = await edit.DescribeAsync( TypographyText.LanguageAt );
        if ( !edit.IsCurrent )
            return;
        var preview = await host.ReviewAsync( new( edit.Text, edit.Anchor, edit.Active, language, workspace.TypographyCorrections ) );
        if ( preview is null || !edit.CanApply( ControlsText.TypographyContextChanged ) )
            return;
        if ( preview.Before != edit.Text )
        {
            throw new InvalidDataException( FormattingText.TypographyPreviewDoesNotMatchDraft );
        }
        if ( !await edit.TransformAsync( ( _, anchor, active, _ ) => preview.Result( anchor, active ), Applied( preview.Changes.Length ) ) || !edit.OwnsDocument )
            return;
        workspace.TypographyCorrections = preview.Options;
        if ( resumeEditing )
        {
            host.ResumeParagraph( edit.Buffer );
        }
    } );

    public Task InsertAuthorCharacterAsync( string command, AuthorCharacter character, string message ) => host.ContentEdits.RunAsync( command,
        async edit =>
    {
        var resumeEditing = host.DesignFocused;
        var applied = await edit.TransformAsync( ( source, _, _, ct ) =>
        {
            var ( anchor, active ) = edit.ReadInsertion();
            return SourceCharacters.Insert( source, anchor, active, character, ct );
        },
            message );
        if ( applied && resumeEditing && edit.OwnsDocument )
        {
            host.ResumeParagraph( edit.Buffer );
        }
    } );

    public Task InsertDashAsync() => InsertChoiceAsync( TypographyCommands.Dash, new( "–", FormattingText.EnDashChoice ), new( "—", FormattingText.EmDashChoice ) );

    public Task InsertDashVariantAsync() => InsertChoiceAsync( TypographyCommands.Variants,
        DashChoice( SourceDashes.HyphenMinus, FormattingText.DashHyphenMinus ),
        DashChoice( SourceDashes.Hyphen, FormattingText.DashHyphen ),
        DashChoice( SourceDashes.NonbreakingHyphen, FormattingText.DashNonbreakingHyphen ),
        DashChoice( SourceDashes.FigureDash, FormattingText.DashFigure ),
        DashChoice( SourceDashes.EnDash, FormattingText.DashEn ),
        DashChoice( SourceDashes.EmDash, FormattingText.DashEm ),
        DashChoice( SourceDashes.HorizontalBar, FormattingText.DashHorizontalBar ),
        DashChoice( SourceDashes.Minus, FormattingText.DashMinus ),
        DashChoice( SourceDashes.SoftHyphen, FormattingText.DashSoftHyphen ) );

    /// <summary>The author picks a listed character or, at once, types the code point of any other one.</summary>
    public Task InsertSymbolAsync( bool byCodePoint ) =>
        InsertAsync( TypographyCommands.Symbol, () => host.ShowAsync<string?>( new UnicodeInsertionDialog( byCodePoint ) ) );

    private static ViewChoice<string> DashChoice( string character, string name ) =>
        new( character, ControlsText.Format( FormattingText.CharacterChoice, character == SourceDashes.SoftHyphen ? FormattingText.InvisibleCharacter : character, name, SourceDashes.CodePoint( character ) ) );

    private Task InsertChoiceAsync( string command, params ViewChoice<string>[] choices ) => InsertAsync( command, () => ChooseAsync( FormattingText.RibbonDash, choices ) );

    private Task<string?> ChooseAsync( string title, ViewChoice<string>[] choices ) => host.ShowAsync<string?>( new TextChoiceDialog( title, choices, ControlsText.Insert ) );

    private Task InsertAsync( string command, Func<Task<string?>> choose ) => host.ContentEdits.RunAsync( command,
        async edit =>
    {
        if ( await choose() is not { } character || !edit.CanApply( ControlsText.TypographyContextChanged ) )
            return;
        var ( anchor, active ) = edit.ReadInsertion();
        await edit.TransformAsync( ( source, _, _, ct ) => SourcePaste.Apply( source, anchor, active, new( character, null ), PasteMode.MatchTargetStyle, edit.Profile, ct ),
            FormattingText.CharacterInserted );
    } );

    /// <summary>The author picks a pair by its exact characters; the locale in a label describes common use, not a rule.</summary>
    public Task WrapInQuotationMarksAsync() => host.ContentEdits.RunAsync( TypographyCommands.Quotes,
        async edit =>
    {
        string[] names = [ FormattingText.QuoteEnglishDouble, FormattingText.QuoteEnglishSingle, FormattingText.QuoteLowHighSerbian, FormattingText.QuoteLowHighCentral, FormattingText.QuoteGuillemets,
            FormattingText.QuoteReversedGuillemets, FormattingText.QuoteSingleGuillemets, FormattingText.QuoteStraightDouble, FormattingText.QuoteStraightSingle ];
        var chosen = await ChooseAsync( FormattingText.RibbonQuotes,
            [ .. SourceQuotes.Pairs.Select( ( pair, index ) => new ViewChoice<string>( index.ToString( CultureInfo.InvariantCulture ),
                ControlsText.Format( FormattingText.QuotationChoice, pair.Open, pair.Close, names[ index ] ) ) ) ] );
        if ( chosen is null || !edit.CanApply( ControlsText.TypographyContextChanged ) )
            return;
        var marks = SourceQuotes.Pairs[ int.Parse( chosen, CultureInfo.InvariantCulture ) ];
        var ( anchor, active ) = edit.ReadInsertion();
        await edit.TransformAsync( ( source, _, _, ct ) => SourceQuotes.Wrap( source, anchor, active, marks, ct ), FormattingText.QuotationMarksInserted );
    } );

    public Task ChangeCaseAsync( string command, ImmutableArray<TextTransform> cases ) => PreviewAsync( command,
        FormattingText.RibbonChangeCase,
        edit => cases.Select( transform => new ViewChoice<SourceCleanupPreview>(
            SourceTextTransform.Preview( edit.Text, edit.Anchor, edit.Active, transform, Languages( edit.Book ).FirstOrDefault(), edit.Cancellation ),
            transform switch
            {
                TextTransform.SentenceCase => FormattingText.RibbonSentenceCase,
                TextTransform.Lowercase => FormattingText.RibbonLowercase,
                _ => FormattingText.RibbonUppercase
            } ) ) );

    public Task ExpandLigaturesAsync() => PreviewAsync( TypographyCommands.Ligatures,
        FormattingText.RibbonLigatures,
        edit => [ new( SourceTextTransform.Preview( edit.Text, edit.Anchor, edit.Active, TextTransform.ExpandLigatures, ct: edit.Cancellation ), ControlsText.OptimizationSelection ) ],
        selectOccurrences: true );

    public Task NormalizeUnicodeAsync() => CleanUpAsync( TypographyCommands.Normalization,
        FormattingText.RibbonUnicodeNormalization,
        [ ( TextTransform.Compose, FormattingText.NormalizationCompose ), ( TextTransform.Decompose, FormattingText.NormalizationDecompose ) ],
        ( edit, start, end, transform ) => SourceTextTransform.Preview( edit.Text, start, end, transform, ct: edit.Cancellation ) );

    public Task NormalizeWhitespaceAsync() => CleanUpAsync( TypographyCommands.Whitespace,
        FormattingText.RibbonWhitespaceCleanup,
        [ ( false, FormattingText.NormalizeWhitespaceKeepNonbreaking ), ( true, FormattingText.NormalizeWhitespaceIncludeNonbreaking ) ],
        ( edit, start, end, nonbreaking ) => SourceTextTransform.PreviewWhitespace( edit.Text, start, end, edit.Book, edit.Buffer.Path, nonbreaking, edit.Cancellation ) );

    public Task DehyphenateAsync() => CleanUpAsync( TypographyCommands.Dehyphenate,
        FormattingText.RibbonDehyphenate,
        [ ( false, FormattingText.JoinOcrLineWraps ), ( true, FormattingText.RemoveDiscretionaryHyphens ) ],
        ( edit, start, end, softHyphens ) => OcrHyphenation.Preview( edit.Text, start, end, softHyphens, edit.Cancellation ),
        selectOccurrences: true );

    /// <summary>Offers the script that the command names, or both. Text without a language counts as Serbian in a Serbian book and in a selection.</summary>
    public Task TransliterateAsync( string command )
    {
        var cyrillic = ( true, FormattingText.RibbonLatinCyrillic );
        var latin = ( false, FormattingText.RibbonCyrillicLatin );
        return CleanUpAsync<bool>( command,
            FormattingText.RibbonTransliterate,
            command switch
            {
                TypographyCommands.ToCyrillic => [ cyrillic ],
                TypographyCommands.ToLatin => [ latin ],
                _ => [ cyrillic, latin ]
            },
            ( edit, start, end, toCyrillic ) => SerbianTransliteration.Preview( edit.Text,
                start,
                end,
                toCyrillic,
                edit.Anchor != edit.Active
                || Languages( edit.Book ).Any( language => language == "sr" || language.StartsWith( "sr-", StringComparison.OrdinalIgnoreCase ) ),
                edit.Cancellation ),
            selectOccurrences: true );
    }

    public Task ReplaceConfusablesAsync() => PreviewAsync( TypographyCommands.Confusables,
        FormattingText.RibbonConfusableCharacters,
        edit =>
        {
            var ( start, end, scope ) = CleanupScope( edit );
            return [ new( ScriptDiagnostics.PreviewConfusables( edit.Text, start, end, edit.Cancellation ), scope ) ];
        },
        selectOccurrences: true );

    private static string Applied( int changes ) => ControlsText.Format( ControlsText.TypographyApplied, changes );

    private static IEnumerable<string> Languages( Book book ) => book.Metadata.Where( entry => entry.Name == "language" ).Select( entry => entry.Value );

    private static ( int Start, int End, string Scope ) CleanupScope( IContentEdit edit ) => edit.Anchor != edit.Active
        ? ( edit.Anchor, edit.Active, ControlsText.OptimizationSelection )
        : ( 0, edit.Text.Length, ControlsText.OptimizationCurrentHtml );

    /// <summary>Previews each way to clean up the selected text or the whole chapter, and names it together with what it covers.</summary>
    private Task CleanUpAsync<TWay>( string command, string title, ( TWay Way, string Name )[] ways, Func<IContentEdit, int, int, TWay, SourceCleanupPreview> preview,
        bool selectOccurrences = false ) => PreviewAsync( command,
            title,
            edit =>
            {
                var ( start, end, scope ) = CleanupScope( edit );
                return ways.Select( choice => new ViewChoice<SourceCleanupPreview>( preview( edit, start, end, choice.Way ), ControlsText.Format( ControlsText.TwoPartDetail, choice.Name, scope ) ) );
            },
            selectOccurrences );

    private Task PreviewAsync( string command, string title, Func<IContentEdit, IEnumerable<ViewChoice<SourceCleanupPreview>>> plan, bool selectOccurrences = false ) =>
        host.ContentEdits.RunAsync( command,
            async edit =>
    {
        var choices = await Task.Run( () => plan( edit ).ToArray(), edit.Cancellation );
        if ( edit.IsCurrent && await host.ShowAsync<SourceCleanupPreview?>( new TextTransformDialog( title, choices, selectOccurrences ) ) is { } result
            && edit.CanApply( ControlsText.TypographyContextChanged ) )
        {
            await edit.TransformAsync( ( _, anchor, active, _ ) => new( result.After, result.MapOffset( anchor ), result.MapOffset( active ) ), Applied( result.Changes.Count ) );
        }
    } );
}

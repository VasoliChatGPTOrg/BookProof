using Vipl.BookProof.Modules;
using Vipl.BookProof.Typography.Localization;
using TypographyEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The commands that change letters, characters and spacing in the content. A letter case and a ligature need a range, and an author
/// character needs a single caret. A cleanup takes the selected text, or the whole chapter without a selection.
/// </summary>
public sealed class TypographyCommands( ITypographyHost host )
{
    public const string Review = "typography";
    private const string ChangeCase = "change-case";
    public const string Symbol = "insert-symbol";
    private const string CodePoint = "insert-code-point";
    public const string Dash = "insert-dash";
    public const string Variants = "dash-variants";
    public const string Quotes = "quote-pairs";
    private const string Space = "insert-nbsp";
    private const string Hyphen = "insert-soft-hyphen";
    public const string Dehyphenate = "dehyphenate";
    private const string Transliterate = "transliterate";
    public const string ToCyrillic = "transliterate-to-cyrillic";
    public const string ToLatin = "transliterate-to-latin";
    public const string Confusables = "cleanup-confusables";
    public const string Whitespace = "cleanup-whitespace";
    public const string Normalization = "cleanup-unicode";
    public const string Ligatures = "expand-ligatures";

    public static ImmutableArray<TypographyEntry> Corrections { get; } = [
        ( Review, nameof( FormattingText.TypographyCorrections ), "quote" )
    ];

    public static ImmutableArray<TypographyEntry> Tools { get; } = [
        ( ChangeCase, nameof( FormattingText.RibbonChangeCase ), "change-case" ),
        ( Symbol, nameof( FormattingText.RibbonSpecialCharacter ), "symbol" ),
        ( CodePoint, nameof( FormattingText.UnicodeCodePoint ), "unicode" ),
        ( Dash, nameof( FormattingText.RibbonDash ), "dash" ),
        ( Variants, nameof( FormattingText.RibbonDashVariants ), "dash" ),
        ( Quotes, nameof( FormattingText.RibbonQuotePairs ), "quote" )
    ];

    public static ImmutableArray<TypographyEntry> Characters { get; } = [
        ( Space, nameof( FormattingText.InsertNonbreakingSpace ), "typography" ),
        ( Hyphen, nameof( FormattingText.InsertSoftHyphen ), "typography" )
    ];

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        TypographyWorkflows workflow = new( host );
        RegisterCase( ChangeCase, TextTransform.SentenceCase, TextTransform.Lowercase, TextTransform.Uppercase );
        RegisterCase( "case-sentence", TextTransform.SentenceCase );
        RegisterCase( "case-lower", TextTransform.Lowercase );
        RegisterCase( "case-upper", TextTransform.Uppercase );
        router.Register( Ligatures, workflow.ExpandLigaturesAsync, RangeUnavailable );
        router.Register( Space, () => workflow.InsertAuthorCharacterAsync( Space, AuthorCharacter.NonbreakingSpace, FormattingText.NonbreakingSpaceInserted ), CaretUnavailable );
        router.Register( Hyphen, () => workflow.InsertAuthorCharacterAsync( Hyphen, AuthorCharacter.SoftHyphen, FormattingText.SoftHyphenInserted ), CaretUnavailable );
        router.Register( Symbol, () => workflow.InsertSymbolAsync( false ), host.EditingUnavailable );
        router.Register( CodePoint, () => workflow.InsertSymbolAsync( true ), host.EditingUnavailable );
        router.Register( Dash, workflow.InsertDashAsync, host.EditingUnavailable );
        router.Register( Variants, workflow.InsertDashVariantAsync, host.EditingUnavailable );
        router.Register( Quotes, workflow.WrapInQuotationMarksAsync, host.EditingUnavailable );
        router.Register( Review, workflow.CorrectAsync, host.EditingUnavailable );
        router.Register( Dehyphenate, workflow.DehyphenateAsync, host.EditingUnavailable );
        router.Register( [ Transliterate, ToCyrillic, ToLatin ], workflow.TransliterateAsync, _ => host.EditingUnavailable() );
        router.Register( Confusables, workflow.ReplaceConfusablesAsync, host.EditingUnavailable );
        router.Register( Whitespace, workflow.NormalizeWhitespaceAsync, host.EditingUnavailable );
        router.Register( Normalization, workflow.NormalizeUnicodeAsync, host.EditingUnavailable );
        return;

        void RegisterCase( string id, params ImmutableArray<TextTransform> cases ) => router.Register( id, () => workflow.ChangeCaseAsync( id, cases ), RangeUnavailable );
    }

    private string? RangeUnavailable() => host.EditingUnavailable() ?? ( host.ContentEdits.HasSelectedText ? null : FormattingText.SelectTextForInlineFormatting );

    private string? CaretUnavailable() => host.EditingUnavailable() ?? ( host.ContentEdits.HasSelectedText ? TypographyErrors.PlaceCaretForAuthorCharacter : null );
}

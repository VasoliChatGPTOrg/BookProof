using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;
using TypographyEntry = ( string Id, string TitleKey, string Icon );

namespace Vipl.BookProof.Formatting;

public readonly record struct CaseChoice( TextTransform Mode, string Label );

public sealed record TypographyActions( Func<string, ImmutableArray<CaseChoice>, Task> PreviewCase,
    Func<Task> Symbol,
    Func<Task> Dash,
    Func<Task> Variants,
    Func<Task> Quotes,
    Func<Task> Review,
    Func<string, AuthorCharacter, string, Task> Insert );

/// <summary>Text transforms need a range. Explicit author characters need a single caret. The editor supplies the live selection.</summary>
public sealed class TypographyCommands( Func<string?> editingUnavailable, Func<bool> hasSelection, Func<string, string> text )
{
    public const string Review = "typography";
    private const string ChangeCase = "change-case";
    public const string Symbol = "insert-symbol";
    public const string Dash = "insert-dash";
    public const string Variants = "dash-variants";
    public const string Quotes = "quote-pairs";
    private const string Space = "insert-nbsp";
    private const string Hyphen = "insert-soft-hyphen";

    public static ImmutableArray<TypographyEntry> Corrections { get; } = [
        ( Review, "TypographyCorrections", "quote" )
    ];

    public static ImmutableArray<TypographyEntry> Tools { get; } = [
        ( ChangeCase, "RibbonChangeCase", "change-case" ),
        ( Symbol, "RibbonSpecialCharacter", "symbol" ),
        ( Dash, "RibbonDash", "dash" ),
        ( Variants, "RibbonDashVariants", "dash" ),
        ( Quotes, "RibbonQuotePairs", "quote" )
    ];

    public static ImmutableArray<TypographyEntry> Characters { get; } = [
        ( Space, "InsertNonbreakingSpace", "typography" ),
        ( Hyphen, "InsertSoftHyphen", "typography" )
    ];

    public void Register<T>( CommandRegistry<T> router, TypographyActions actions ) where T : ICommandDeclaration
    {
        router.Register( ChangeCase, () => actions.PreviewCase( ChangeCase, [ Sentence(), Lower(), Upper() ] ), RangeUnavailable );
        router.Register( "case-sentence", () => actions.PreviewCase( "case-sentence", [ Sentence() ] ), RangeUnavailable );
        router.Register( "case-lower", () => actions.PreviewCase( "case-lower", [ Lower() ] ), RangeUnavailable );
        router.Register( "case-upper", () => actions.PreviewCase( "case-upper", [ Upper() ] ), RangeUnavailable );
        router.Register( Symbol, actions.Symbol, editingUnavailable );
        router.Register( Dash, actions.Dash, editingUnavailable );
        router.Register( Variants, actions.Variants, editingUnavailable );
        router.Register( Quotes, actions.Quotes, editingUnavailable );
        router.Register( Review, actions.Review, editingUnavailable );
        router.Register( Space, () => actions.Insert( Space, AuthorCharacter.NonbreakingSpace, text( "NonbreakingSpaceInserted" ) ), CaretUnavailable );
        router.Register( Hyphen, () => actions.Insert( Hyphen, AuthorCharacter.SoftHyphen, text( "SoftHyphenInserted" ) ), CaretUnavailable );
    }

    private CaseChoice Sentence() => new( TextTransform.SentenceCase, text( "RibbonSentenceCase" ) );

    private CaseChoice Lower() => new( TextTransform.Lowercase, text( "RibbonLowercase" ) );

    private CaseChoice Upper() => new( TextTransform.Uppercase, text( "RibbonUppercase" ) );

    private string? RangeUnavailable() => editingUnavailable() ?? ( hasSelection() ? null : text( "SelectTextForInlineFormatting" ) );

    private string? CaretUnavailable() => editingUnavailable() ?? ( hasSelection() ? ErrorText.PlaceCaretForAuthorCharacter : null );
}

using Vipl.BookProof.BookModel.Localization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// One ordered CSS transform rule. Its selector chooses elements of XHTML content documents, and its operations change
/// the style attribute of each chosen element in order. A rule never edits a stylesheet, so no element it does not
/// select changes.
/// </summary>
public sealed record CssTransformRule( string Id, string Name, bool Enabled, string Selector, ImmutableArray<CssStyleOperation> Operations, TransformScope Scope ) : IElementTransformRule
{
    public ImmutableArray<CssStyleOperation> Operations { get; init; } = Operations.IsDefault ? [] : Operations;

    /// <summary>A new enabled rule with a fresh id that reads every content document.</summary>
    public static CssTransformRule Create( string name, string selector, params ImmutableArray<CssStyleOperation> operations ) =>
        new( TransformRuleSet.NewId(), name, true, selector, operations, TransformScope.AllContentDocuments );

    public bool Equals( CssTransformRule? other ) => other is not null && Id == other.Id && Name == other.Name && Enabled == other.Enabled && Selector == other.Selector
        && Scope.Equals( other.Scope ) && Operations.AsSpan().SequenceEqual( other.Operations.AsSpan() );

    public override int GetHashCode() => HashCode.Combine( Id, Name, Enabled, Selector, Operations.Length );
}

/// <summary>
/// An ordered set of CSS transform rules, run in the order listed. A set refuses a rule a rules file could not hold;
/// whether each rule can run is a separate question <see cref="ElementTransformRuleSet{TRule}.Validate"/> answers, so an unfinished rule can be kept.
/// </summary>
public sealed class CssTransformRuleSet : ElementTransformRuleSet<CssTransformRule>
{
    public static CssTransformRuleSet Empty { get; } = new( [] );

    /// <exception cref="InvalidDataException">A rule has a missing, unusable or repeated id, an unusable name or scope, an overlong selector or too many operations.</exception>
    public CssTransformRuleSet( IEnumerable<CssTransformRule> rules )
        : base( rules,
            TransformRuleSet.MaximumTextLength,
            rule => rule.Selector.Length > TransformRuleSet.MaximumTextLength || rule.Operations.Length > CssStyleOperations.MaximumCount
            || rule.Operations.Any( IsMissingOrOverlong ) )
    {
    }

    /// <summary>Whether an operation is absent or its text is longer than a rules file holds; a rule can be built with an absent one, whatever the annotations promise.</summary>
    private static bool IsMissingOrOverlong( CssStyleOperation? operation ) => operation is null || CssStyleOperations.Format( [ operation ] ).Length > TransformRuleSet.MaximumTextLength;

    private protected override string? ProblemOf( CssTransformRule rule ) => Problem( rule );

    /// <summary>Why a rule cannot run, in the interface language and naming the rule, or null when it can.</summary>
    public static string? Problem( CssTransformRule rule )
    {
        if ( TargetProblem( rule ) is { } untargeted )
            return untargeted;
        if ( rule.Selector.Contains( "::", StringComparison.Ordinal ) || CssRules.GeneratesContent( rule.Selector ) )
            return ErrorText.Format( PreparationText.CssRuleSelectsNoElement, rule.Name );
        if ( SelectorFault( rule.Selector ) is { } fault )
            return ErrorText.Format( PreparationText.CssRuleSelectorNotValid, rule.Name, fault );
        if ( rule.Operations.IsEmpty )
            return ErrorText.Format( PreparationText.CssRuleNeedsOperation, rule.Name );
        return rule.Operations.FirstOrDefault( operation => !CssStyleOperations.IsValid( operation ) ) is { } unusable
            ? ErrorText.Format( PreparationText.CssRuleOperationNotValid, rule.Name, unusable.Property )
            : null;
    }

    /// <summary>What the local selector parser says against a selector, or null when it reads it. Nothing is loaded or run.</summary>
    internal static string? SelectorFault( string selector )
    {
        try
        {
            using var empty = new HtmlParser().ParseDocument( "" );
            empty.QuerySelectorAll( selector );
            return null;
        }
        catch ( DomException error )
        {
            return FailureReason.Of( error );
        }
    }
}

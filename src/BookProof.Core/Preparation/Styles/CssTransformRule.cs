using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.Core;

/// <summary>
/// One ordered CSS transform rule. Its selector chooses elements of XHTML content documents, and its operations change
/// the style attribute of each chosen element in order. A rule never edits a stylesheet, so no element it does not
/// select changes.
/// </summary>
public sealed record CssTransformRule( string Id, string Name, bool Enabled, string Selector, ImmutableArray<CssStyleOperation> Operations, TransformScope Scope )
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
/// whether each rule can run is a separate question <see cref="Validate"/> answers, so an unfinished rule can be kept.
/// </summary>
public sealed class CssTransformRuleSet : IEquatable<CssTransformRuleSet>
{
    public static CssTransformRuleSet Empty { get; } = new( [] );

    public ImmutableArray<CssTransformRule> Rules { get; }

    /// <exception cref="InvalidDataException">A rule has a missing, unusable or repeated id, an unusable name or scope, an overlong selector or too many operations.</exception>
    public CssTransformRuleSet( IEnumerable<CssTransformRule> rules )
    {
        ImmutableArray<CssTransformRule> listed = [ .. rules ];
        var ids = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var rule in listed )
        {
            ArgumentNullException.ThrowIfNull( rule );
            ArgumentNullException.ThrowIfNull( rule.Selector );
            TransformRuleSet.RequireStorable( rule.Id, rule.Name, rule.Scope );
            if ( rule.Selector.Length > TransformRuleSet.MaximumTextLength || rule.Operations.Length > CssStyleOperations.MaximumCount
                || rule.Operations.Any( operation => operation is null || CssStyleOperations.Format( [ operation ] ).Length > TransformRuleSet.MaximumTextLength ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TransformRuleTextTooLong, rule.Name, TransformRuleSet.MaximumTextLength ) );
            }

            if ( !ids.Add( rule.Id ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TransformRuleIdNotValid, TransformRuleSet.MaximumIdLength ) );
            }
        }

        Rules = listed;
    }

    public CssTransformRule? Find( string id ) => Rules.FirstOrDefault( rule => rule.Id == id );

    /// <summary>Each rule that cannot run, with the reason; enabled or not, so an editor can mark every unfinished rule.</summary>
    public ImmutableArray<TransformRuleProblem> Validate() => TransformRuleSet.Problems( Rules.Select( rule => ( rule.Id, Problem( rule ) ) ) );

    public bool Equals( CssTransformRuleSet? other ) => other is not null && Rules.SequenceEqual( other.Rules );

    public override bool Equals( object? obj ) => Equals( obj as CssTransformRuleSet );

    public override int GetHashCode() => Rules.Length;

    /// <summary>Why a rule cannot run, in the interface language and naming the rule, or null when it can.</summary>
    public static string? Problem( CssTransformRule rule )
    {
        if ( rule.Selector.Trim().Length == 0 )
            return ErrorText.Format( ErrorText.CssRuleNeedsSelector, rule.Name );
        if ( rule.Scope.Kind == TransformScopeKind.ListedResources && rule.Scope.Paths.IsEmpty )
            return ErrorText.Format( ErrorText.TransformRuleListsNoResources, rule.Name );
        if ( rule.Selector.Contains( "::", StringComparison.Ordinal ) || CssRules.GeneratesContent( rule.Selector ) )
            return ErrorText.Format( ErrorText.CssRuleSelectsNoElement, rule.Name );
        if ( SelectorFault( rule.Selector ) is { } fault )
            return ErrorText.Format( ErrorText.CssRuleSelectorNotValid, rule.Name, fault );
        if ( rule.Operations.IsEmpty )
            return ErrorText.Format( ErrorText.CssRuleNeedsOperation, rule.Name );
        return rule.Operations.FirstOrDefault( operation => !CssStyleOperations.IsValid( operation ) ) is { } unusable
            ? ErrorText.Format( ErrorText.CssRuleOperationNotValid, rule.Name, unusable.Property )
            : null;
    }

    /// <summary>What the local selector parser says against a selector, or null when it reads it. Nothing is loaded or run.</summary>
    private static string? SelectorFault( string selector )
    {
        try
        {
            using var empty = new HtmlParser().ParseDocument( "" );
            empty.QuerySelectorAll( selector );
            return null;
        }
        catch ( DomException error )
        {
            return error.Message;
        }
    }
}

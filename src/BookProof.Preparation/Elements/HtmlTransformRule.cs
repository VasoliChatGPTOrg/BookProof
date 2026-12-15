using System.Text.Json;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// One ordered HTML transform rule. Its selector, a CSS selector or an XPath expression that starts with a slash or a
/// parenthesis, chooses elements in the body of XHTML content documents as they read before any rule runs, and its
/// operation changes each chosen element.
/// </summary>
public sealed record HtmlTransformRule( string Id, string Name, bool Enabled, string Selector, HtmlElementOperation? Operation, TransformScope Scope ) : IElementTransformRule
{
    /// <summary>A new enabled rule with a fresh id that reads every content document.</summary>
    public static HtmlTransformRule Create( string name, string selector, HtmlElementOperation? operation ) =>
        new( TransformRuleSet.NewId(), name, true, selector, operation, TransformScope.AllContentDocuments );

    /// <summary>Whether the selector is an XPath expression rather than a CSS selector.</summary>
    public bool UsesXPath => Selector.TrimStart() is [ '/' or '(', .. ];
}

/// <summary>
/// An ordered set of HTML transform rules, run in the order listed. A set refuses a rule a rules file could not hold;
/// whether each rule can run is a separate question <see cref="ElementTransformRuleSet{TRule}.Validate"/> answers, so an unfinished rule can be kept.
/// </summary>
public sealed class HtmlTransformRuleSet : ElementTransformRuleSet<HtmlTransformRule>
{
    public static HtmlTransformRuleSet Empty { get; } = new( [] );

    /// <exception cref="InvalidDataException">A rule has a missing, unusable or repeated id, an unusable name or scope, or an overlong selector.</exception>
    public HtmlTransformRuleSet( IEnumerable<HtmlTransformRule> rules )
        : base( rules, StructureXPath.MaximumLength, rule => rule.Selector.Length > StructureXPath.MaximumLength )
    {
    }

    private protected override string? ProblemOf( HtmlTransformRule rule ) => Problem( rule );

    /// <summary>Why a rule cannot run, or null when it can: every reason is found without reading a document.</summary>
    public static string? Problem( HtmlTransformRule rule )
    {
        if ( TargetProblem( rule ) is { } untargeted )
            return untargeted;
        if ( SelectorFault( rule ) is { } fault )
            return ErrorText.Format( PreparationText.CssRuleSelectorNotValid, rule.Name, fault );
        return rule.Operation is null || !HtmlElementOperations.IsValid( rule.Operation ) ? ErrorText.Format( PreparationText.HtmlRuleOperationNotValid, rule.Name ) : null;
    }

    /// <summary>What the local XPath or selector parser says against the rule's selector, or null when it reads it.</summary>
    private static string? SelectorFault( HtmlTransformRule rule )
    {
        if ( !rule.UsesXPath )
            return CssTransformRuleSet.SelectorFault( rule.Selector );
        try
        {
            return StructureXPath.Parse( rule.Selector ).IsOff ? ErrorText.Format( PreparationText.XPathExpressionNotNodeSet, rule.Selector ) : null;
        }
        catch ( InvalidDataException error )
        {
            return error.Message;
        }
    }
}

/// <summary>An HTML transform rules file: the shared format and version, then the rules in the order they run.</summary>
internal sealed record HtmlTransformRuleFileContent( string Format, int Version, HtmlTransformRuleFileEntry?[] Rules );

/// <summary>One HTML rule as a file holds it, with the kind that tells it from a text or a CSS rule.</summary>
internal sealed record HtmlTransformRuleFileEntry( string Kind, string Id, string Name, bool Enabled, string Selector, HtmlElementOperationKind Operation, string Target, string Value,
    TransformScopeKind Scope, string?[] Paths );

/// <summary>
/// Writes and reads portable HTML transform rules files in the versioned transform rules format, with every rule of the
/// kind <c>html</c>; the readers of the other kinds refuse such a file by that kind and this reader refuses theirs. A
/// file is read as a whole: one unusable rule, or a rule without a usable operation, refuses the file.
/// </summary>
public static class HtmlTransformRuleFile
{
    /// <summary>The kind name of an HTML rule.</summary>
    public const string RuleKind = "html";

    /// <exception cref="InvalidDataException">A rule has no operation, so the file could not state it.</exception>
    public static string Serialize( HtmlTransformRuleSet rules )
    {
        ArgumentNullException.ThrowIfNull( rules );
        HtmlTransformRuleFileEntry[] entries = [ .. rules.Rules.Select( rule => rule.Operation is { } operation
            ? new HtmlTransformRuleFileEntry( RuleKind,
                rule.Id,
                rule.Name,
                rule.Enabled,
                rule.Selector,
                operation.Kind,
                operation.Name,
                operation.Value,
                rule.Scope.Kind,
                [ .. rule.Scope.Paths ] )
            : throw new InvalidDataException( ErrorText.Format( PreparationText.HtmlRuleOperationNotValid, rule.Name ) ) ) ];
        return JsonSerializer.Serialize( new HtmlTransformRuleFileContent( TransformRuleFile.FormatName, TransformRuleFile.CurrentVersion, entries ), TransformRuleFileJson.Default.HtmlTransformRuleFileContent );
    }

    /// <summary>Reads a rules file as a whole: a malformed, oversized, foreign or newer file, or one with a rule of another kind or an unusable rule, is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable HTML transform rules file.</exception>
    public static HtmlTransformRuleSet Parse( string json ) => TransformRuleFile.Read( json, RuleKind, root => new HtmlTransformRuleSet(
        ( root.Deserialize( TransformRuleFileJson.Default.HtmlTransformRuleFileContent ) ?? throw new InvalidDataException( PreparationText.TheTransformRulesFileCannotBeRead ) ).Rules.Select( Rule ) ) );

    private static HtmlTransformRule Rule( HtmlTransformRuleFileEntry? entry )
    {
        if ( entry is null || entry.Kind != RuleKind || !Enum.IsDefined( entry.Scope ) || entry.Paths.Any( path => path is null )
            || new HtmlElementOperation( entry.Operation, entry.Target, entry.Value ) is not { } operation || !HtmlElementOperations.IsValid( operation ) )
        {
            throw new InvalidDataException( PreparationText.TheTransformRulesFileCannotBeRead );
        }

        return new( entry.Id, entry.Name, entry.Enabled, entry.Selector, operation, new( entry.Scope, [ .. entry.Paths.OfType<string>() ] ) );
    }
}

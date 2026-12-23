namespace Vipl.BookProof.Preparation;

/// <summary>One CSS rule as a file holds it, with the kind that tells it from a text rule.</summary>
internal sealed record CssTransformRuleFileEntry( string Kind, string Id, string Name, bool Enabled, string Selector,
    CssStyleOperationFileEntry?[] Operations, TransformScopeKind Scope, string?[] Paths ) : ITransformRuleFileEntry;

/// <summary>One typed style operation as a file holds it.</summary>
internal sealed record CssStyleOperationFileEntry( CssStyleOperationKind Operation, string Property, string Value, string Replacement, bool Important );

/// <summary>
/// Writes and reads portable CSS transform rules files in the transform rules format, with every rule of the kind
/// <c>css</c>. The text rules reader refuses such a file by that kind and this reader refuses a text rules file, so a
/// file is never read as rules of another kind. A file is read as a whole: one unusable rule refuses the file.
/// </summary>
public static class CssTransformRuleFile
{
    /// <summary>The kind name of a CSS rule.</summary>
    public const string RuleKind = "css";

    public static string Serialize( CssTransformRuleSet rules )
    {
        ArgumentNullException.ThrowIfNull( rules );
        var entries = rules.Rules.Select( rule => new CssTransformRuleFileEntry( RuleKind,
            rule.Id,
            rule.Name,
            rule.Enabled,
            rule.Selector,
            [ .. rule.Operations.Select( operation => new CssStyleOperationFileEntry( operation.Kind, operation.Property, operation.Value, operation.Replacement, operation.Important ) ) ],
            rule.Scope.Kind,
            [ .. rule.Scope.Paths ] ) );
        return TransformRuleFile.Serialize( entries, TransformRuleFileJson.Default.CssRules );
    }

    /// <summary>Reads a rules file as a whole: a malformed, oversized, foreign or newer file, or one with a text rule or an unusable rule, is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable CSS transform rules file.</exception>
    public static CssTransformRuleSet Parse( string json ) =>
        TransformRuleFile.Read( json, RuleKind, TransformRuleFileJson.Default.CssRules, Rule, rules => new CssTransformRuleSet( rules ) );

    private static CssTransformRule Rule( CssTransformRuleFileEntry entry, TransformScope scope )
    {
        if ( entry.Operations.Any( operation => operation is null || !Enum.IsDefined( operation.Operation ) ) )
        {
            throw TransformRuleFile.Unreadable();
        }
        return new( entry.Id,
            entry.Name,
            entry.Enabled,
            entry.Selector,
            [ .. entry.Operations.OfType<CssStyleOperationFileEntry>().Select( operation => new CssStyleOperation( operation.Operation, operation.Property, operation.Value, operation.Replacement, operation.Important ) ) ],
            scope );
    }
}

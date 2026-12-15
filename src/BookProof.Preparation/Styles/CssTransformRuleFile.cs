using System.Text.Json;

namespace Vipl.BookProof.Preparation;

/// <summary>A CSS transform rules file: the shared format and version, then the rules in the order they run.</summary>
internal sealed record CssTransformRuleFileContent( string Format, int Version, CssTransformRuleFileEntry?[] Rules );

/// <summary>One CSS rule as a file holds it, with the kind that tells it from a text rule.</summary>
internal sealed record CssTransformRuleFileEntry( string Kind, string Id, string Name, bool Enabled, string Selector, CssStyleOperationFileEntry?[] Operations, TransformScopeKind Scope, string?[] Paths );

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
        CssTransformRuleFileEntry[] entries = [ .. rules.Rules.Select( rule => new CssTransformRuleFileEntry( RuleKind,
            rule.Id,
            rule.Name,
            rule.Enabled,
            rule.Selector,
            [ .. rule.Operations.Select( operation => new CssStyleOperationFileEntry( operation.Kind, operation.Property, operation.Value, operation.Replacement, operation.Important ) ) ],
            rule.Scope.Kind,
            [ .. rule.Scope.Paths ] ) ) ];
        return JsonSerializer.Serialize( new CssTransformRuleFileContent( TransformRuleFile.FormatName, TransformRuleFile.CurrentVersion, entries ), TransformRuleFileJson.Default.CssTransformRuleFileContent );
    }

    /// <summary>Reads a rules file as a whole: a malformed, oversized, foreign or newer file, or one with a text rule or an unusable rule, is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable CSS transform rules file.</exception>
    public static CssTransformRuleSet Parse( string json ) => TransformRuleFile.Read( json, RuleKind, root => new CssTransformRuleSet(
        ( root.Deserialize( TransformRuleFileJson.Default.CssTransformRuleFileContent ) ?? throw Unreadable() ).Rules.Select( Rule ) ) );

    private static InvalidDataException Unreadable() => new( PreparationText.TheTransformRulesFileCannotBeRead );

    private static CssTransformRule Rule( CssTransformRuleFileEntry? entry )
    {
        if ( entry is null || entry.Kind != RuleKind || !Enum.IsDefined( entry.Scope ) || entry.Paths.Any( path => path is null )
            || entry.Operations.Any( operation => operation is null || !Enum.IsDefined( operation.Operation ) ) )
        {
            throw Unreadable();
        }

        return new( entry.Id,
            entry.Name,
            entry.Enabled,
            entry.Selector,
            [ .. entry.Operations.OfType<CssStyleOperationFileEntry>().Select( operation => new CssStyleOperation( operation.Operation, operation.Property, operation.Value, operation.Replacement, operation.Important ) ) ],
            new( entry.Scope, [ .. entry.Paths.OfType<string>() ] ) );
    }
}

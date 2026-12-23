using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.Preparation;

/// <summary>A transform rules file: its format and version, then the rules in the order they run.</summary>
internal sealed record TransformRuleFileContent<TEntry>( string Format, int Version, TEntry?[] Rules ) where TEntry : class;

internal interface ITransformRuleFileEntry
{
    string Kind { get; }

    TransformScopeKind Scope { get; }

    string?[] Paths { get; }
}

/// <summary>One rule as a file holds it. The kind names the kind of rule, so a reader refuses a kind it does not know.</summary>
internal sealed record TransformRuleFileEntry( string Kind,
    string Id,
    string Name,
    bool Enabled,
    TextMatchKind Match,
    string Pattern,
    string Replacement,
    bool MatchCase,
    bool WholeWord,
    TransformScopeKind Scope,
    string?[] Paths ) : ITransformRuleFileEntry;

/// <summary>
/// Writes and reads portable transform rules files. A file names its format and version, so a reader refuses a newer or
/// foreign file instead of guessing, and names each rule's kind, so a later kind of rule is refused by name rather than
/// read as a text rule. A file is read as a whole: one unusable rule refuses the file.
/// </summary>
public static class TransformRuleFile
{
    private const string FormatName = "bookproof-transform-rules";
    public const int CurrentVersion = 1;

    /// <summary>The extension of a rules file of any kind; the file names its kind, so a reader refuses a file of another kind.</summary>
    public const string FileExtension = ".bprules";

    /// <summary>The largest file read; the rule set itself is unlimited, but a file this large is not one a person wrote.</summary>
    public const int MaximumCharacters = 16 * 1024 * 1024;

    private const string FormatMember = "format", VersionMember = "version", RulesMember = "rules", KindMember = "kind";

    /// <summary>The kind name of a text rule.</summary>
    private const string TextRuleKind = "text";

    public static string Serialize( TransformRuleSet rules )
    {
        ArgumentNullException.ThrowIfNull( rules );
        return Serialize( rules.Rules.Select( Entry ), TransformRuleFileJson.Default.TextRules );
    }

    internal static string Serialize<TEntry>( IEnumerable<TEntry> entries, JsonTypeInfo<TransformRuleFileContent<TEntry>> type )
        where TEntry : class =>
        JsonSerializer.Serialize( new TransformRuleFileContent<TEntry>( FormatName, CurrentVersion, [ .. entries ] ), type );

    /// <summary>Writes a serialized rules file of any kind atomically to a destination that is none of the protected input paths.</summary>
    /// <exception cref="InvalidDataException">The destination lacks the rules file extension.</exception>
    /// <exception cref="BookOperationRefusedException">The destination is a protected input.</exception>
    public static Task WriteAsync( string serialized, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, serialized, protectedPaths,
            PreparationText.ChooseTransformRulesDestination, PreparationText.TheTransformRulesFileMustUseADifferentPath, ct );

    /// <summary>Reads a rules file as a whole: a malformed, oversized, foreign or newer file, or one with an unusable rule, is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable transform rules file.</exception>
    public static TransformRuleSet Parse( string json ) =>
        Read( json, TextRuleKind, TransformRuleFileJson.Default.TextRules, Rule, rules => new TransformRuleSet( rules ) );

    /// <summary>Reads a rules file whose rules are all of one kind, under the limits and refusals every kind of rules file shares.</summary>
    internal static TRules Read<TEntry, TRule, TRules>( string json, string kind, JsonTypeInfo<TransformRuleFileContent<TEntry>> type,
        Func<TEntry, TransformScope, TRule> read, Func<IEnumerable<TRule>, TRules> create ) where TEntry : class, ITransformRuleFileEntry
    {
        ArgumentNullException.ThrowIfNull( json );
        if ( json.Length > MaximumCharacters )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.TheTransformRulesFileIsTooLarge, MaximumCharacters ) );
        }

        try
        {
            using var parsed = JsonDocument.Parse( json );
            var root = parsed.RootElement;
            RequireSupported( root, kind );
            var entries = ( root.Deserialize( type ) ?? throw Unreadable() ).Rules;
            return create( entries.Select( entry => entry is not null && entry.Kind == kind ? read( entry, ReadScope( entry ) ) : throw Unreadable() ) );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( PreparationText.TheTransformRulesFileCannotBeRead, error );
        }
    }

    /// <summary>Refuses a foreign file, a version this application does not read and a kind of rule the reader does not hold, before any rule is read.</summary>
    private static void RequireSupported( JsonElement root, string expectedKind )
    {
        if ( !TryReadHeader( root, FormatName, RulesMember, out var number, out var rules ) )
        {
            throw Unreadable();
        }

        if ( number != CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( PreparationText.UnsupportedTransformRulesVersion, number ) );
        }

        foreach ( var rule in rules.EnumerateArray() )
        {
            if ( rule.ValueKind == JsonValueKind.Object && rule.TryGetProperty( KindMember, out var kind ) && kind.ValueKind == JsonValueKind.String
                && kind.GetString() is { } name && name != expectedKind )
            {
                throw new InvalidDataException( ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, name ) );
            }
        }
    }

    /// <summary>
    /// Reads what every BookProof JSON file states first: its format name, its version number and the list it holds
    /// under <paramref name="listMember"/>. False for a file of another format or shape.
    /// </summary>
    internal static bool TryReadHeader( JsonElement root, string formatName, string listMember, out int version, out JsonElement entries )
    {
        version = 0;
        entries = default;
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty( FormatMember, out var format ) && format.ValueKind == JsonValueKind.String
            && format.GetString() == formatName && root.TryGetProperty( VersionMember, out var number ) && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32( out version ) && root.TryGetProperty( listMember, out entries ) && entries.ValueKind == JsonValueKind.Array;
    }

    private static TransformRuleFileEntry Entry( TextTransformRule rule ) => new( TextRuleKind,
        rule.Id,
        rule.Name,
        rule.Enabled,
        rule.Kind,
        rule.Pattern,
        rule.Replacement,
        rule.MatchCase,
        rule.WholeWord,
        rule.Scope.Kind,
        [ .. rule.Scope.Paths ] );

    private static TextTransformRule Rule( TransformRuleFileEntry entry, TransformScope scope )
    {
        if ( !Enum.IsDefined( entry.Match ) )
        {
            throw Unreadable();
        }
        return new( entry.Id,
            entry.Name,
            entry.Enabled,
            entry.Match,
            entry.Pattern,
            entry.Replacement,
            entry.MatchCase,
            entry.WholeWord,
            scope );
    }

    /// <summary>Reads the scope before the rule set checks whether its list of paths can be stored.</summary>
    private static TransformScope ReadScope( ITransformRuleFileEntry entry ) =>
        Enum.IsDefined( entry.Scope ) && !entry.Paths.Contains( null ) ? new( entry.Scope, [ .. entry.Paths.OfType<string>() ] ) : throw Unreadable();

    internal static InvalidDataException Unreadable() => new( PreparationText.TheTransformRulesFileCannotBeRead );
}

/// <summary>
/// The JSON of transform rules files of every kind, generated at build time: indented, with camel-case member and enum names. Every member
/// must be present and non-null, and a member the format does not define refuses the file.
/// </summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [ typeof( CamelCaseEnumConverter<TextMatchKind> ), typeof( CamelCaseEnumConverter<TransformScopeKind> ), typeof( CamelCaseEnumConverter<CssStyleOperationKind> ), typeof( CamelCaseEnumConverter<HtmlElementOperationKind> ) ] ) ]
[ JsonSerializable( typeof( TransformRuleFileContent<TransformRuleFileEntry> ), TypeInfoPropertyName = "TextRules" ) ]
[ JsonSerializable( typeof( TransformRuleFileContent<CssTransformRuleFileEntry> ), TypeInfoPropertyName = "CssRules" ) ]
[ JsonSerializable( typeof( TransformRuleFileContent<HtmlTransformRuleFileEntry> ), TypeInfoPropertyName = "HtmlRules" ) ]
internal sealed partial class TransformRuleFileJson : JsonSerializerContext;

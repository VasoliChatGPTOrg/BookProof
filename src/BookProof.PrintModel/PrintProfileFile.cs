using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Vipl.BookProof.PrintModel;

/// <summary>What a profile file holds that this application keeps without applying it.</summary>
public enum PrintProfileFindingKind
{
    /// <summary>A setting of the registry whose value this version does not accept: the setting inherits instead.</summary>
    RefusedValue,

    /// <summary>A setting inside the file's settings that the registry does not list.</summary>
    UnsupportedSetting,

    /// <summary>A field of one transform rule that this version does not know.</summary>
    UnknownRuleField,

    /// <summary>A field of the file beside its format, version, identity, name, settings and rules.</summary>
    UnknownFileField,

    /// <summary>The profile carries an embedded cover value that it cannot use.</summary>
    RefusedEmbeddedCover
}

/// <summary>
/// A validation finding: one field a profile keeps without applying it, a value this version refuses or a field a newer
/// application wrote. The field has no effect here and is written back unchanged on export, so it is neither lost nor
/// taken to apply. <paramref name="WrittenValue"/> is its JSON as the file wrote it; <paramref name="RuleIndex"/> is the
/// position of the rule, from zero, for a rule's field.
/// </summary>
public sealed record PrintProfileFinding( PrintProfileFindingKind Kind, string Name, string WrittenValue, int? RuleIndex = null )
{
    /// <summary>The field's place in the file, such as <c>settings.gutter</c>, <c>rules[2].scope</c> or <c>assets</c>; names are never translated.</summary>
    public string Path => Kind switch
    {
        PrintProfileFindingKind.RefusedValue or PrintProfileFindingKind.UnsupportedSetting => PrintProfileFile.SettingsField + "." + Name,
        PrintProfileFindingKind.UnknownRuleField => string.Create( CultureInfo.InvariantCulture, $"{PrintProfileFile.RulesField}[{RuleIndex}].{Name}" ),
        _ => Name
    };

    /// <summary>The inspector setting for a refused value or embedded cover; null for a field this version does not know.</summary>
    public PrintSettingDefinition? Setting => Kind switch
    {
        PrintProfileFindingKind.RefusedValue => PrintSettingRegistry.Find( Name ),
        PrintProfileFindingKind.RefusedEmbeddedCover => PrintSettingRegistry.Find( PrintFrontMatter.CoverFileKey ),
        _ => null
    };
}

/// <summary>
/// Writes and reads portable print profile files. A file names its format and version, so a reader refuses a newer or
/// foreign file instead of guessing. Issue #444 (invalid values): a setting of the registry with a value it does not
/// accept is refused alone, so it inherits while the rest of the file loads. That value and every field this application
/// does not know, at any level of the file, are kept exactly as written and written back on export, and
/// <see cref="Findings"/> reports each one.
/// </summary>
public static class PrintProfileFile
{
    public const string FormatName = "bookproof-print-profile";
    private const int CurrentVersion = 1;
    public const string FileExtension = ".bpprint";

    /// <summary>The maximum character count accepted when importing or exporting a profile file.</summary>
    public const int MaximumCharacters = 2 * 1024 * 1024;

    internal const string SettingsField = "settings", RulesField = "rules";
    internal const string EmbeddedCoverField = "embeddedCover";

    private const string Format = "format", Version = "version", Id = "id", Name = "name";
    private const string CoverData = "data";
    private const int MaximumEncodedCoverLength = ( PrintProfileCoverAsset.MaximumBytes + 2 ) / 3 * 4;
    private const string RuleKind = "kind", RuleEnabled = "enabled", RuleMatch = "match", RuleReplacement = "replacement", RuleRegex = "regex";

    private static readonly FrozenSet<string> FileFields = new[]
    {
        Format, Version, Id, Name, SettingsField, RulesField
    }.ToFrozenSet( StringComparer.Ordinal );

    private static readonly FrozenSet<string> RuleFields = new[]
    {
        RuleKind, RuleEnabled, RuleMatch, RuleReplacement, RuleRegex
    }.ToFrozenSet( StringComparer.Ordinal );

    private static readonly FrozenSet<string> EmbeddedCoverFields = new[] { Name, CoverData }.ToFrozenSet( StringComparer.Ordinal );

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true
    };

    private static readonly UTF8Encoding ProfileEncoding = new( false, true );

    /// <summary>
    /// The profile as a file: stated and refused settings in registry order, then the settings kept for a newer
    /// application, then the rules, each followed by its kept fields, then the file's own kept fields. Kept fields are
    /// ordered by name, so the same profile is always written the same way; refused and kept values are written as read.
    /// </summary>
    public static string Serialize( PrintProfile profile )
    {
        using var buffer = new MemoryStream();
        using ( var writer = new Utf8JsonWriter( buffer, WriterOptions ) )
        {
            writer.WriteStartObject();
            writer.WriteString( Format, FormatName );
            writer.WriteNumber( Version, CurrentVersion );
            writer.WriteString( Id, profile.Id );
            writer.WriteString( Name, PrintProfiles.ValidName( profile.Name ) );
            writer.WriteStartObject( SettingsField );
            foreach ( var definition in PrintSettingRegistry.All )
            {
                if ( profile.Values.TryGetValue( definition.Key, out var stated ) )
                {
                    WriteValue( writer, definition.Key, stated );
                }
                else if ( profile.RefusedSettings.TryGetValue( definition.Key, out var refused ) )
                {
                    writer.WritePropertyName( definition.Key );
                    writer.WriteRawValue( refused );
                }
            }

            WriteKept( writer, profile.UnknownSettings );
            writer.WriteEndObject();
            writer.WriteStartArray( RulesField );
            foreach ( var rule in profile.Rules )
            {
                writer.WriteStartObject();
                writer.WriteString( RuleKind, rule.Kind.ToString().ToLowerInvariant() );
                writer.WriteBoolean( RuleEnabled, rule.Enabled );
                writer.WriteString( RuleMatch, rule.Match );
                writer.WriteString( RuleReplacement, rule.Replacement );
                writer.WriteBoolean( RuleRegex, rule.Regex );
                WriteKept( writer, rule.UnknownFields );
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            if ( profile.EmbeddedCover is { } cover )
            {
                writer.WriteStartObject( EmbeddedCoverField );
                writer.WriteString( Name, cover.Name );
                writer.WriteBase64String( CoverData, cover.Bytes.AsSpan() );
                WriteKept( writer, cover.UnknownFields );
                writer.WriteEndObject();
            }

            WriteKept( writer, profile.UnknownFields );
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString( buffer.ToArray() );
    }

    /// <summary>
    /// The validation findings for what a profile keeps without applying, in the order the file is written: one per refused
    /// value of a registry setting, per setting the registry does not list, per unknown field of a rule and per unknown
    /// field of the file.
    /// </summary>
    public static ImmutableArray<PrintProfileFinding> Findings( PrintProfile profile ) =>
    [
        .. PrintSettingRegistry.All
            .Where( definition => profile.RefusedSettings.ContainsKey( definition.Key ) )
            .Select( definition => new PrintProfileFinding( PrintProfileFindingKind.RefusedValue, definition.Key, profile.RefusedSettings[ definition.Key ] ) ),
        .. KeptFindings( profile.UnknownSettings, PrintProfileFindingKind.UnsupportedSetting ),
        .. profile.Rules.SelectMany( ( rule, index ) => KeptFindings( rule.UnknownFields, PrintProfileFindingKind.UnknownRuleField, index ) ),
        .. KeptFindings( profile.EmbeddedCover?.UnknownFields ?? PrintProfiles.NoUnknownFields, PrintProfileFindingKind.UnknownFileField )
            .Select( field => field with
            {
                Name = EmbeddedCoverField + "." + field.Name
            } ),
        .. KeptFindings( profile.UnknownFields, PrintProfileFindingKind.UnknownFileField )
            .Select( field => field.Name == EmbeddedCoverField ? field with
            {
                Kind = PrintProfileFindingKind.RefusedEmbeddedCover
            } : field )
    ];

    /// <summary>
    /// Reads a profile file: a malformed, oversized, foreign or newer file, an unusable identity or name, and unusable rules
    /// refuse the whole file with the reason. A setting with a value it does not accept is refused alone and kept as
    /// written, and so are the fields this application does not know.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is not a usable print profile.</exception>
    public static PrintProfile Parse( string json )
    {
        VerifyLength( json );
        return ReadProfile( json );
    }

    /// <summary>Reads a UTF-8 profile file with or without its encoding marker, preserving the decoded text exactly.</summary>
    public static PrintProfile ParseUtf8( ReadOnlySpan<byte> bytes )
    {
        if ( bytes.StartsWith( Encoding.UTF8.Preamble ) )
        {
            bytes = bytes[ Encoding.UTF8.Preamble.Length .. ];
        }

        try
        {
            return Parse( ProfileEncoding.GetString( bytes ) );
        }
        catch ( DecoderFallbackException error )
        {
            throw new InvalidDataException( PrintModelText.ThePrintProfileFileCannotBeRead, error );
        }
    }

    private static PrintProfile ReadProfile( string json )
    {
        try
        {
            using var parsed = JsonDocument.Parse( json );
            var root = parsed.RootElement;
            if ( root.ValueKind != JsonValueKind.Object || Text( root, Format ) != FormatName ||
                !root.TryGetProperty( Version, out var version ) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32( out var number ) )
            {
                throw new InvalidDataException( PrintModelText.ThePrintProfileFileCannotBeRead );
            }

            if ( number != CurrentVersion )
            {
                throw new InvalidDataException( ErrorText.Format( PrintModelText.UnsupportedPrintProfileVersion, number ) );
            }

            var id = Text( root, Id );
            if ( id is null || id.Length is 0 or > CustomWorkspaces.MaximumIdLength || id.Any( character => !char.IsAsciiLetterOrDigit( character ) && character is not ( '-' or '_' ) ) )
            {
                throw new InvalidDataException( PrintModelText.ThePrintProfileFileCannotBeRead );
            }

            var cover = ReadEmbeddedCover( root );
            var unknown = Kept( root, FileFields );
            var profile = PrintProfiles.Create( id, PrintProfiles.ValidName( Text( root, Name ) ) ) with
            {
                EmbeddedCover = cover,
                UnknownFields = cover is null ? unknown : unknown.Remove( EmbeddedCoverField )
            };
            if ( root.TryGetProperty( SettingsField, out var settings ) )
            {
                profile = ReadSettings( profile, settings );
            }

            return root.TryGetProperty( RulesField, out var rules ) ? PrintProfiles.WithRules( profile, ReadRules( rules ) ) : profile;
        }
        catch ( Exception error ) when ( error is JsonException or InvalidOperationException )
        {
            // JsonDocument also reports malformed Unicode escapes when a name or string value is decoded.
            throw new InvalidDataException( PrintModelText.ThePrintProfileFileCannotBeRead, error );
        }
    }

    /// <summary>Invalid or unsupported embedded cover values stay in the file's kept fields without affecting its other settings.</summary>
    private static PrintProfileCoverAsset? ReadEmbeddedCover( JsonElement root )
    {
        if ( !root.TryGetProperty( EmbeddedCoverField, out var cover ) || cover.ValueKind != JsonValueKind.Object ||
            !cover.TryGetProperty( CoverData, out var data ) || data.ValueKind != JsonValueKind.String )
            return null;

        try
        {
            // The JSON spelling may use escape sequences for base64 characters. Count the decoded string first.
            if ( data.GetString() is not { Length: > 0 and <= MaximumEncodedCoverLength } encoded ||
                PrintProfileCoverAsset.Read( Text( cover, Name ), [ .. Convert.FromBase64String( encoded ) ] ) is not { } image )
                return null;

            return image with
            {
                UnknownFields = Kept( cover, EmbeddedCoverFields )
            };
        }
        catch ( Exception error ) when ( error is InvalidOperationException or FormatException )
        {
            return null;
        }
    }

    /// <summary>
    /// Restores the embedded profile of a project or preset, or null when it is unusable. Serialized profile text can grow
    /// past the standalone file limit when indentation and Unicode escapes are added.
    /// </summary>
    public static PrintProfile? Restore( string? json )
    {
        if ( string.IsNullOrWhiteSpace( json ) )
            return null;
        try
        {
            return ReadProfile( json );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    /// <summary>
    /// Rereads the profile a restored workspace state carries to its stable text, in place, and drops one that can no longer
    /// be read. Core carries the profile as text it does not read (#649), so the reader of a project calls this once.
    /// </summary>
    public static void RestoreSaved( WorkspaceState state )
    {
        ArgumentNullException.ThrowIfNull( state );
        state.PrintProfile = Restore( state.PrintProfile ) is { } profile ? Serialize( profile ) : null;
    }

    public static Task WriteAsync( PrintProfile profile, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        var json = Serialize( profile );
        VerifyLength( json );
        return OutputFile.WriteTextAsync( destination, FileExtension, json, protectedPaths,
            PrintModelText.ChoosePrintProfileDestination, PrintModelText.ThePrintProfileFileMustUseADifferentPath, ct );
    }

    private static void VerifyLength( string json )
    {
        if ( json.Length > MaximumCharacters )
        {
            throw new InvalidDataException( ErrorText.Format( PrintModelText.ThePrintProfileFileIsTooLarge, MaximumCharacters ) );
        }
    }

    private static PrintProfile ReadSettings( PrintProfile profile, JsonElement settings )
    {
        if ( settings.ValueKind != JsonValueKind.Object )
        {
            throw new InvalidDataException( PrintModelText.ThePrintProfileFileCannotBeRead );
        }

        var unknown = profile.UnknownSettings;
        foreach ( var setting in settings.EnumerateObject() )
        {
            if ( PrintSettingRegistry.Find( setting.Name ) is not { } definition )
            {
                unknown = unknown.SetItem( setting.Name, setting.Value.GetRawText() );
                continue;
            }

            var value = ( definition.ValueKind, setting.Value.ValueKind ) switch
            {
                ( PrintValueKind.Toggle, JsonValueKind.True or JsonValueKind.False ) => PrintSettingValue.Of( setting.Value.GetBoolean() ),
                ( PrintValueKind.Number, JsonValueKind.Number ) when setting.Value.TryGetDecimal( out var number ) => PrintSettingValue.Of( number ),
                ( PrintValueKind.Text, JsonValueKind.String ) => ReadSettingText( setting.Value ),
                _ => null
            };

            // Of a repeated name the last one counts, whether it is accepted or refused.
            profile = value is { } read && definition.Accepts( read )
                ? PrintProfiles.Set( profile, setting.Name, read )
                : PrintProfiles.Refuse( profile, setting.Name, setting.Value.GetRawText() );
        }

        return profile with
        {
            UnknownSettings = unknown
        };
    }

    private static PrintSettingValue? ReadSettingText( JsonElement value )
    {
        try
        {
            return PrintSettingValue.Of( value.GetString()! );
        }
        catch ( InvalidOperationException )
        {
            // A malformed Unicode escape in a setting is refused alone; the caller keeps its raw JSON.
            return null;
        }
    }

    private static ImmutableArray<PrintTransformRule> ReadRules( JsonElement rules )
    {
        if ( rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() > PrintProfiles.MaximumRules )
        {
            throw new InvalidDataException( PrintModelText.ThePrintProfileRulesAreNotValid );
        }

        return [ .. rules.EnumerateArray().Select( rule =>
        {
            if ( rule.ValueKind != JsonValueKind.Object || Text( rule, RuleKind )?.Trim() is not { } kindName
                || !Enum.TryParse<PrintRuleKind>( kindName, true, out var kind ) || !string.Equals( Enum.GetName( kind ), kindName, StringComparison.OrdinalIgnoreCase )
                || Text( rule, RuleMatch ) is not { } match || Text( rule, RuleReplacement ) is not { } replacement )
            {
                throw new InvalidDataException( PrintModelText.ThePrintProfileRulesAreNotValid );
            }

            return new PrintTransformRule( kind, Flag( rule, RuleEnabled, true ), match, replacement, Flag( rule, RuleRegex, false ) )
            {
                UnknownFields = Kept( rule, RuleFields )
            };
        } ) ];
    }

    /// <summary>The members of an object this application does not know, by name, each as the JSON it was written with; of a repeated name the last one counts.</summary>
    private static ImmutableDictionary<string, string> Kept( JsonElement element, FrozenSet<string> known ) => element.EnumerateObject()
        .Where( member => !known.Contains( member.Name ) )
        .Aggregate( PrintProfiles.NoUnknownFields, ( kept, member ) => kept.SetItem( member.Name, member.Value.GetRawText() ) );

    /// <summary>Writes kept fields back exactly as they were read, ordered by name.</summary>
    private static void WriteKept( Utf8JsonWriter writer, ImmutableDictionary<string, string> kept )
    {
        foreach ( var name in KeptNames( kept ) )
        {
            writer.WritePropertyName( name );
            writer.WriteRawValue( kept[ name ] );
        }
    }

    private static IEnumerable<string> KeptNames( ImmutableDictionary<string, string> kept ) => kept.Keys.Order( StringComparer.Ordinal );

    private static IEnumerable<PrintProfileFinding> KeptFindings( ImmutableDictionary<string, string> kept, PrintProfileFindingKind kind, int? ruleIndex = null ) =>
        KeptNames( kept ).Select( name => new PrintProfileFinding( kind, name, kept[ name ], ruleIndex ) );

    private static void WriteValue( Utf8JsonWriter writer, string key, PrintSettingValue value )
    {
        switch ( value.Kind )
        {
            case PrintValueKind.Toggle:
                writer.WriteBoolean( key, value.Flag );
                break;
            case PrintValueKind.Number:
                writer.WritePropertyName( key );
                writer.WriteRawValue( value.Number.ToString( CultureInfo.InvariantCulture ) );
                break;
            case PrintValueKind.Text:
                writer.WriteString( key, value.Text );
                break;
            default:
                throw new UnreachableException();
        }
    }

    private static string? Text( JsonElement element, string property ) =>
        element.TryGetProperty( property, out var value ) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag( JsonElement rule, string property, bool fallback )
    {
        if ( !rule.TryGetProperty( property, out var value ) )
            return fallback;
        return value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : throw new InvalidDataException( PrintModelText.ThePrintProfileRulesAreNotValid );
    }
}

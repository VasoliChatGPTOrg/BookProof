using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Vipl.BookProof.Core;

/// <summary>
/// Writes and reads portable print profile files. A file names its format and version, so a reader refuses a newer or
/// foreign file instead of guessing. A file is accepted or refused as a whole: a known setting with a value it does not
/// accept refuses the file and names the setting, while a setting this application does not know is kept as it was
/// written and written back on export.
/// </summary>
public static class PrintProfileFile
{
    public const string FormatName = "bookproof-print-profile";
    public const int CurrentVersion = 1;
    public const string FileExtension = ".bpprint";

    /// <summary>The largest file read; a profile with long stylesheets and many rules stays well below it.</summary>
    public const int MaximumCharacters = 2 * 1024 * 1024;

    private const string Format = "format", Version = "version", Id = "id", Name = "name", Settings = "settings", Rules = "rules";
    private const string RuleKind = "kind", RuleEnabled = "enabled", RuleMatch = "match", RuleReplacement = "replacement", RuleRegex = "regex";

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true
    };

    /// <summary>The profile as a file: stated settings in registry order, then the settings kept for a newer application, then the rules.</summary>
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
            writer.WriteStartObject( Settings );
            foreach ( var definition in PrintSettingRegistry.All.Where( definition => profile.Values.ContainsKey( definition.Key ) ) )
            {
                WriteValue( writer, definition.Key, profile.Values[ definition.Key ] );
            }

            foreach ( var ( key, raw ) in profile.Unknown.OrderBy( entry => entry.Key, StringComparer.Ordinal ) )
            {
                writer.WritePropertyName( key );
                writer.WriteRawValue( raw );
            }

            writer.WriteEndObject();
            writer.WriteStartArray( Rules );
            foreach ( var rule in profile.Rules )
            {
                writer.WriteStartObject();
                writer.WriteString( RuleKind, rule.Kind.ToString().ToLowerInvariant() );
                writer.WriteBoolean( RuleEnabled, rule.Enabled );
                writer.WriteString( RuleMatch, rule.Match );
                writer.WriteString( RuleReplacement, rule.Replacement );
                writer.WriteBoolean( RuleRegex, rule.Regex );
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString( buffer.ToArray() );
    }

    /// <summary>Reads a profile file as a whole: any malformed, oversized, foreign, newer or contradictory file is refused with the reason.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable print profile.</exception>
    public static PrintProfile Parse( string json )
    {
        if ( json.Length > MaximumCharacters )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.ThePrintProfileFileIsTooLarge, MaximumCharacters ) );
        }

        try
        {
            using var parsed = JsonDocument.Parse( json );
            var root = parsed.RootElement;
            if ( root.ValueKind != JsonValueKind.Object || Text( root, Format ) != FormatName || !root.TryGetProperty( Version, out var version ) || !version.TryGetInt32( out var number ) )
            {
                throw new InvalidDataException( ErrorText.ThePrintProfileFileCannotBeRead );
            }

            if ( number != CurrentVersion )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedPrintProfileVersion, number ) );
            }

            var id = Text( root, Id );
            if ( id is null || id.Length is 0 or > CustomWorkspaces.MaximumIdLength || id.Any( character => !char.IsAsciiLetterOrDigit( character ) && character is not ( '-' or '_' ) ) )
            {
                throw new InvalidDataException( ErrorText.ThePrintProfileFileCannotBeRead );
            }

            var profile = PrintProfiles.Create( id, PrintProfiles.ValidName( Text( root, Name ) ) );
            if ( root.TryGetProperty( Settings, out var settings ) )
            {
                profile = ReadSettings( profile, settings );
            }

            return root.TryGetProperty( Rules, out var rules ) ? PrintProfiles.WithRules( profile, ReadRules( rules ) ) : profile;
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ErrorText.ThePrintProfileFileCannotBeRead, error );
        }
    }

    /// <summary>The profile a stored file holds, or null when there is none or it is no longer a usable profile.</summary>
    public static PrintProfile? Restore( string? json )
    {
        if ( string.IsNullOrWhiteSpace( json ) )
            return null;
        try
        {
            return Parse( json );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    public static Task WriteAsync( PrintProfile profile, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, FileExtension, Serialize( profile ), protectedPaths,
            ErrorText.ChoosePrintProfileDestination, ErrorText.ThePrintProfileFileMustUseADifferentPath, ct );

    private static PrintProfile ReadSettings( PrintProfile profile, JsonElement settings )
    {
        if ( settings.ValueKind != JsonValueKind.Object )
        {
            throw new InvalidDataException( ErrorText.ThePrintProfileFileCannotBeRead );
        }

        var unknown = profile.Unknown;
        foreach ( var setting in settings.EnumerateObject() )
        {
            if ( PrintSettingRegistry.Find( setting.Name ) is not { } definition )
            {
                unknown = unknown.SetItem( setting.Name, setting.Value.GetRawText() );
                continue;
            }

            PrintSettingValue? value = ( definition.ValueKind, setting.Value.ValueKind ) switch
            {
                ( PrintValueKind.Toggle, JsonValueKind.True or JsonValueKind.False ) => PrintSettingValue.Of( setting.Value.GetBoolean() ),
                ( PrintValueKind.Number, JsonValueKind.Number ) when setting.Value.TryGetDecimal( out var number ) => PrintSettingValue.Of( number ),
                ( PrintValueKind.Text, JsonValueKind.String ) => PrintSettingValue.Of( setting.Value.GetString() ?? "" ),
                _ => null
            };
            if ( value is not { } read )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.PrintSettingValueNotAccepted, setting.Name, setting.Value.GetRawText() ) );
            }

            profile = PrintProfiles.Set( profile, setting.Name, read );
        }

        return profile with
        {
            Unknown = unknown
        };
    }

    private static ImmutableArray<PrintTransformRule> ReadRules( JsonElement rules )
    {
        if ( rules.ValueKind != JsonValueKind.Array )
        {
            throw new InvalidDataException( ErrorText.ThePrintProfileRulesAreNotValid );
        }

        return [ .. rules.EnumerateArray().Select( rule =>
        {
            if ( rule.ValueKind != JsonValueKind.Object || !Enum.TryParse<PrintRuleKind>( Text( rule, RuleKind ), true, out var kind ) || !Enum.IsDefined( kind )
                || Text( rule, RuleMatch ) is not { } match || Text( rule, RuleReplacement ) is not { } replacement )
            {
                throw new InvalidDataException( ErrorText.ThePrintProfileRulesAreNotValid );
            }

            return new PrintTransformRule( kind, Flag( rule, RuleEnabled, true ), match, replacement, Flag( rule, RuleRegex, false ) );
        } ) ];
    }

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
            default:
                writer.WriteString( key, value.Text );
                break;
        }
    }

    private static string? Text( JsonElement element, string property ) =>
        element.TryGetProperty( property, out var value ) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag( JsonElement element, string property, bool fallback ) => element.TryGetProperty( property, out var value ) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? value.GetBoolean()
        : fallback;
}

using System.Collections.Frozen;
using System.Text.Json;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// Every print and conversion setting a profile can hold, in the order the settings inspector lists them. The table is
/// the embedded <c>PrintSettings.json</c>; its keys are the field names of a profile file and never change, and a
/// setting is added there before anything reads or shows it. Transform rules are a list of their own in the profile.
/// </summary>
public static class PrintSettingRegistry
{
    private const string TableResource = "BookProof.PrintSettings.json";

    public static ImmutableArray<PrintSettingDefinition> All { get; } = Load();

    private static readonly FrozenDictionary<string, PrintSettingDefinition> ByKey = All.ToFrozenDictionary( definition => definition.Key, StringComparer.Ordinal );

    public static PrintSettingDefinition? Find( string key ) => ByKey.GetValueOrDefault( key );

    public static IEnumerable<PrintSettingDefinition> In( PrintSettingCategory category ) => All.Where( definition => definition.Category == category );

    public static IEnumerable<PrintSettingDefinition> In( PrintSettingGroup group ) => All.Where( definition => PrintSettingGroups.Of( definition.Category ) == group );

    private static ImmutableArray<PrintSettingDefinition> Load() => EmbeddedTable.Read( TableResource, root => root.EnumerateArray().Select( Definition ).ToImmutableArray() );

    private static PrintSettingDefinition Definition( JsonElement row )
    {
        var kind = Enum.Parse<PrintSettingKind>( Text( row, "kind" )! );
        var stated = row.GetProperty( "default" );
        var fallback = kind switch
        {
            PrintSettingKind.Toggle => PrintSettingValue.Of( stated.GetBoolean() ),
            PrintSettingKind.Number => PrintSettingValue.Of( stated.GetDecimal() ),
            _ => PrintSettingValue.Of( stated.GetString()! )
        };
        return new( Text( row, "key" )!,
            Enum.Parse<PrintSettingCategory>( Text( row, "category" )! ),
            kind,
            fallback,
            row.TryGetProperty( "choices", out var choices ) ? [ .. choices.EnumerateArray().Select( choice => choice.GetString()! ) ] : [],
            Number( row, "minimum" ),
            Number( row, "maximum" ),
            Number( row, "step" ),
            Text( row, "unit" ) ?? "",
            Flag( row, "documentCanSupply" ),
            Text( row, "yieldsToDocumentWhen" ),
            Text( row, "yieldsToDeviceWhen" ),
            Flag( row, "choicesAreNames" ),
            Flag( row, "help" ),
            row.TryGetProperty( "notApplied", out var issue ) ? issue.GetInt32() : null,
            Flag( row, "interfaceOnly" ),
            Text( row, "excludes" ),
            Text( row, "appliesWhen" ),
            Text( row, "appliesWhenChoice" ),
            Flag( row, "openChoices" ) );
    }

    private static string? Text( JsonElement row, string property ) => row.TryGetProperty( property, out var value ) ? value.GetString() : null;

    private static bool Flag( JsonElement row, string property ) => row.TryGetProperty( property, out var value ) && value.GetBoolean();

    private static decimal Number( JsonElement row, string property ) => row.TryGetProperty( property, out var value ) ? value.GetDecimal() : 0;
}

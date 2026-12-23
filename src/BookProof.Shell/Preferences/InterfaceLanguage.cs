using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

/// <summary>
/// The choice of BookProof's own interface language: a registered language, or the operating system's when it names none. A
/// book's language always comes from its documents.
/// </summary>
[ JsonConverter( typeof( InterfaceLanguageConverter ) ) ]
public sealed record InterfaceLanguage( InterfaceLocale? Locale )
{
    public static InterfaceLanguage System { get; } = new( ( InterfaceLocale? ) null );
    public static InterfaceLanguage English { get; } = new( InterfaceLocales.English );
    public static InterfaceLanguage Serbian { get; } = Tagged( "sr-Latn" );
    public static InterfaceLanguage SerbianCyrillic { get; } = Tagged( "sr-Cyrl" );

    /// <summary>The choice of a tag, where an alias means its target; refuses a tag that no language has.</summary>
    public static InterfaceLanguage Tagged( string tag ) => new( InterfaceLocales.Find( tag ) ?? throw new ArgumentOutOfRangeException( nameof( tag ), tag, null ) );
}

/// <summary>What the language selector offers: the current choice, the language System shows here and the languages with text.</summary>
public sealed record InterfaceLanguageRequest( InterfaceLanguage Current, InterfaceLocale System, ImmutableArray<InterfaceLocale> Available );

/// <summary>
/// Saves the choice as its language tag. Before #521 the file held a number, the position in the list of four choices, which
/// still reads as the choice it meant.
/// </summary>
internal sealed class InterfaceLanguageConverter : JsonConverter<InterfaceLanguage>
{
    private const string SystemChoice = "system";

    private static readonly InterfaceLanguage[] Numbered = [ InterfaceLanguage.System, InterfaceLanguage.English, InterfaceLanguage.Serbian, InterfaceLanguage.SerbianCyrillic ];

    public override InterfaceLanguage Read( ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options )
    {
        if ( reader.TokenType == JsonTokenType.Number )
            return reader.TryGetInt32( out var number ) && number >= 0 && number < Numbered.Length ? Numbered[ number ] : throw new JsonException();
        var tag = reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException();
        return tag == SystemChoice ? InterfaceLanguage.System : new( InterfaceLocales.Find( tag ) ?? throw new JsonException() );
    }

    public override void Write( Utf8JsonWriter writer, InterfaceLanguage value, JsonSerializerOptions options ) =>
        writer.WriteStringValue( value.Locale?.Tag ?? SystemChoice );
}

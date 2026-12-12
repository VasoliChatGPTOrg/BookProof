using System.Text.Json.Serialization;

namespace Vipl.BookProof.Lexicon;

/// <summary>The existing source list stores each dictionary path and its optional language.</summary>
[ JsonSerializable( typeof( LexicalDictionarySource[] ) ) ]
public sealed partial class DictionaryPreferenceJson : JsonSerializerContext
{
    public const string SettingsFile = "lexical-dictionaries.json";
}

using System.Text.Json.Serialization;

namespace Vipl.BookProof.Lexicon;

/// <summary>The source list stores each dictionary path and its optional language, and a second file the reader's look-up choices.</summary>
[ JsonSerializable( typeof( LexicalDictionarySource[] ) ), JsonSerializable( typeof( DictionaryReadingChoices ) ) ]
public sealed partial class DictionaryPreferenceJson : JsonSerializerContext
{
    public const string SettingsFile = "lexical-dictionaries.json";

    public const string ReadingFile = "dictionary-reading.json";
}

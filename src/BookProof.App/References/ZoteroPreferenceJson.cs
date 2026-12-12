using System.Text.Json.Serialization;

namespace Vipl.BookProof.App.References;

[ JsonSerializable( typeof( ZoteroLink ) ) ]
[ JsonSerializable( typeof( ZoteroWebKeyStorage ) ) ]
internal sealed partial class ZoteroPreferenceJson : JsonSerializerContext;

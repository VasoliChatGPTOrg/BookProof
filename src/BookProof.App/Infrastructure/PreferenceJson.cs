using System.Text.Json.Serialization;

namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// Generated metadata for the preference files, with the default options they have always been written with. A store
/// reads with these options under the <see cref="SavedEntries"/> policy.
/// </summary>
[ JsonSerializable( typeof( InterfaceLanguage ) ) ]
[ JsonSerializable( typeof( AppearancePreference ) ) ]
internal sealed partial class PreferenceJson : JsonSerializerContext;

using System.Text.Json.Serialization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Infrastructure;

/// <summary>
/// Generated metadata for the preference files, with the default options they have always been written with. A store
/// reads with these options under the <see cref="SavedEntries"/> policy.
/// </summary>
[ JsonSerializable( typeof( InterfaceLanguage ) ) ]
[ JsonSerializable( typeof( AppearancePreference ) ) ]
[ JsonSerializable( typeof( ReadingPreferences ) ) ]
[ JsonSerializable( typeof( string[] ) ) ]
[ JsonSerializable( typeof( RecentWorkspaceFile[] ) ) ]
[ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
[ JsonSerializable( typeof( CustomWorkspace[] ) ) ]
[ JsonSerializable( typeof( ImmutableArray<ProofingTerm> ) ) ]
[ JsonSerializable( typeof( UserRuleLibrary ) ) ]
internal sealed partial class PreferenceJson : JsonSerializerContext;

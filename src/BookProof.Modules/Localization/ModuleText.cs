using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Modules.Localization;

internal static partial class ModuleText
{
    private static readonly ResourceManager Resources = new( "Vipl.BookProof.Modules.Localization.ModuleText", typeof( ModuleText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

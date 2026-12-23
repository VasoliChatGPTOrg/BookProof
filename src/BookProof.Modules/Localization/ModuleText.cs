using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Modules.Localization;

public static partial class ModuleText
{
    private static readonly ResourceManager Resources = new PackedTexts( "Vipl.BookProof.Modules.Localization.ModuleText", typeof( ModuleText ).Assembly );

    internal static InvalidOperationException Invalid( string template, params object?[] arguments ) =>
        new( string.Format( CultureInfo.CurrentCulture, template, arguments ) );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

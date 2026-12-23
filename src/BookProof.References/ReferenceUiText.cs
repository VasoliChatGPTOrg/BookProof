using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.References;

public static partial class ReferenceUiText
{
    public static ResourceManager Resources { get; } = new PackedTexts( typeof( ReferenceUiText ) );

    internal static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

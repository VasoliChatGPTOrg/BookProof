using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.References;

internal static partial class ReferenceUiText
{
    internal static ResourceManager Resources { get; } = new( typeof( ReferenceUiText ) );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

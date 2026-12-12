using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.References;

internal static partial class ZoteroUiText
{
    internal static ResourceManager Resources { get; } = new( typeof( ZoteroUiText ) );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

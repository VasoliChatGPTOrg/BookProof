using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace BookProof.App.Localization;

internal static partial class UiText
{
    internal static ResourceManager Resources { get; } = new( "BookProof.App.Localization.UiText", typeof( UiText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) => Resources.GetString( key, CultureInfo.CurrentUICulture )
        ?? throw new MissingManifestResourceException( key );

    internal static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );
}

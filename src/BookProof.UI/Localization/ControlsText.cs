using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.UI.Localization;

/// <summary>The interface text of the shared dialog and control primitives, read in the current interface language.</summary>
public static partial class ControlsText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.UI.Localization.ControlsText", typeof( ControlsText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );

    /// <summary>
    /// Fills a catalog template with names and counts in the current culture. The dialogs of every module format their
    /// own templates here, so the rule has one owner.
    /// </summary>
    public static string Format( string template, params object?[] arguments ) => string.Format( CultureInfo.CurrentCulture, template, arguments );
}

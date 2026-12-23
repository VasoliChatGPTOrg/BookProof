using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.PrintSetup.Localization;

/// <summary>The interface text of the print inspector, ribbon, preview and preflight.</summary>
public static partial class PrintSetupText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.PrintSetup.Localization.PrintSetupText", typeof( PrintSetupText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) => Lookup( key );

    internal static string Lookup( string key ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

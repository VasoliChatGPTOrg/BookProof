using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Print.Localization;

/// <summary>The messages of the print engine and of its output preparation, read in the current interface language.</summary>
public static partial class PrintText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Print.Localization.PrintText", typeof( PrintText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

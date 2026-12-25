using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Review.Localization;

/// <summary>Text of the change list, the change overview and the comparison dialogs that Review owns.</summary>
public static partial class ReviewText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Review.Localization.ReviewText", typeof( ReviewText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Findings.Localization;

/// <summary>Text of the Problems panel, the validation status and the validation dialogs that Findings owns.</summary>
public static partial class FindingsText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Findings.Localization.FindingsText", typeof( FindingsText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

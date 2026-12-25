using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.PdfEvidence.Localization;

/// <summary>The text of the PDF display: what its renderer and its page images refuse.</summary>
public static partial class PdfEvidenceText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.PdfEvidence.Localization.PdfEvidenceText", typeof( PdfEvidenceText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

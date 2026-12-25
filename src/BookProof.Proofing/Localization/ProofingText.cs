using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Proofing.Localization;

/// <summary>The interface text of spelling, proofing findings and dictionaries, read in the current interface language.</summary>
public static partial class ProofingText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Proofing.Localization.ProofingText", typeof( ProofingText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

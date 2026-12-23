using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Preparation.Localization;

/// <summary>The messages of rules, heuristics, structure detection and automation plans, read in the current interface language.</summary>
public static partial class PreparationText
{
    private static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Preparation.Localization.PreparationText", typeof( PreparationText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Automation.Localization;

/// <summary>The interface text of transform rules, element moves and their review, read in the current interface language.</summary>
public static partial class AutomationText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Automation.Localization.AutomationText", typeof( AutomationText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

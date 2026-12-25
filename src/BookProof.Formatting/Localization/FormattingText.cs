using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Formatting.Localization;

/// <summary>The interface text of formatting, typography and styles, read in the current interface language.</summary>
public static partial class FormattingText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Formatting.Localization.FormattingText", typeof( FormattingText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

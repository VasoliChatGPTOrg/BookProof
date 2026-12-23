using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.SourceEditing.Localization;

/// <summary>The text of source completion and source folding, read in the current interface language.</summary>
public static partial class SourceEditingText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.SourceEditing.Localization.SourceEditingText", typeof( SourceEditingText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

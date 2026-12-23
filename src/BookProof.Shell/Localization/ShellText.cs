using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Shell.Localization;

/// <summary>The interface text of the workspace panels, dock and status bar.</summary>
public static partial class ShellText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Shell.Localization.ShellText", typeof( ShellText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

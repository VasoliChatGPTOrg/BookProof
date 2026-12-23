using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Workspaces.Compare.Localization;

/// <summary>Labels of the ribbon pages of the comparing workspace.</summary>
public static partial class CompareWorkspaceText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Workspaces.Compare.Localization.CompareWorkspaceText", typeof( CompareWorkspaceText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

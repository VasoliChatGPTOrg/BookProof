using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Workspaces.Edit.Localization;

/// <summary>Labels of the ribbon pages of the editing workspace.</summary>
public static partial class EditWorkspaceText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Workspaces.Edit.Localization.EditWorkspaceText", typeof( EditWorkspaceText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

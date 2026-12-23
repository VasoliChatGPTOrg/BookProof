using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Synchronization.Localization;

/// <summary>Titles of the synchronization commands and what a refused synchronization says.</summary>
public static partial class SynchronizationText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Synchronization.Localization.SynchronizationText", typeof( SynchronizationText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.Reading.Localization;

/// <summary>The interface text of the reading dialogs: annotation notes, bookmark names and source pages.</summary>
public static partial class ReadingText
{
    public static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.Reading.Localization.ReadingText", typeof( ReadingText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );
}

using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

[ assembly: NeutralResourcesLanguage( "en" ) ]

namespace Vipl.BookProof.PrintModel.Localization;

/// <summary>The messages of print profiles, settings, paper, print styles, the page map and PDF inspection, read in the current interface language.</summary>
public static partial class PrintModelText
{
    private static ResourceManager Resources { get; } = new PackedTexts( "Vipl.BookProof.PrintModel.Localization.PrintModelText", typeof( PrintModelText ).Assembly );

    private static string Get( [ CallerMemberName ] string key = "" ) =>
        Resources.GetString( key, CultureInfo.CurrentUICulture ) ?? throw new MissingManifestResourceException( key );

    /// <summary>The text of a key in a stated language: the title page of a print is labelled in the book's language.</summary>
    internal static string Lookup( string key, CultureInfo culture ) => ErrorText.Lookup( Resources, key, culture );
}

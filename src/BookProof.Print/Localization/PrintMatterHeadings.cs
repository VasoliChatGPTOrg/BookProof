using System.Resources;

namespace Vipl.BookProof.Print.Localization;

/// <summary>
/// The headings of the matter a print generates, in the language of its output rather than the interface (#689, from the
/// #594 open point "the Notes heading default is not localized"). A profile that states <c>tocTitle</c>, <c>indexTitle</c>
/// or <c>footnoteTitle</c> keeps its text, an empty one included; an unstated one takes the catalog heading of the output
/// language, which falls back to the registry's English default for a language the catalog does not translate. A Serbian
/// tag without a script takes the script CLDR's likely subtags give it (<see cref="PrintOutputMetadata.Culture"/>).
/// </summary>
public static class PrintMatterHeadings
{
    /// <summary>The contents settings with their title in the output language where the profile states none.</summary>
    public static PrintContentsSettings Localize( PrintContentsSettings contents, PrintProfile profile, string? language ) =>
        PrintProfiles.States( profile, PrintContentsSettings.TitleKey ) ? contents : contents with
        {
            Title = Heading( nameof( PrintText.PrintGeneratedContentsHeading ), language )
        };

    /// <summary>The index with its heading in the output language where the profile states none.</summary>
    public static PrintIndex Localize( PrintIndex index, PrintProfile profile, string? language ) =>
        PrintProfiles.States( profile, PrintIndex.TitleKey ) ? index : index with
        {
            Title = Heading( nameof( PrintText.PrintGeneratedIndexHeading ), language )
        };

    /// <summary>The note settings with their heading in the output language where the profile states none.</summary>
    public static PrintNoteSettings Localize( PrintNoteSettings notes, PrintProfile profile, string? language ) =>
        PrintProfiles.States( profile, PrintNoteSettings.TitleKey ) ? notes : notes with
        {
            Title = Heading( nameof( PrintText.PrintGeneratedNotesHeading ), language )
        };

    /// <summary>The catalog heading of the language, or the English one where the tag names no culture.</summary>
    private static string Heading( string key, string? language ) =>
        PrintText.Resources.GetString( key, PrintOutputMetadata.Culture( language ) ) ?? throw new MissingManifestResourceException( key );
}

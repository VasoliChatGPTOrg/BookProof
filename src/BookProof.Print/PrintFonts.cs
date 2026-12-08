using PeachDrawing.Text;

namespace Vipl.BookProof.Print;

/// <summary>
/// The font families the print engine finds installed on this system (#592), for the settings inspector's font selector:
/// the same families a print can set text in, each with the embedding rights its regular face states. The families are
/// discovered once per run, when first asked for, and the rights of a family when first asked for.
/// </summary>
public static class PrintFonts
{
    /// <summary>A set that sees the installed fonts only; it is entered one thread at a time by its own lock.</summary>
    private static readonly Lazy<FontSet> InstalledSet = new( () => new() );

    private static readonly Lazy<PrintFontCatalog> InstalledCatalog = new( () => new( FontSet.InstalledFamilyNames, RightsOf ) );

    /// <summary>The installed families with their rights.</summary>
    public static PrintFontCatalog Installed => InstalledCatalog.Value;

    /// <summary>The rights of a family's regular face, read from the data of the face the engine would choose for regular text.</summary>
    private static FontEmbeddingRights? RightsOf( string family )
    {
        var fonts = InstalledSet.Value;
        if ( !fonts.TryFindFamily( family, out var found ) || !found.TryMatch( new(), out var match ) || !fonts.TryGetFontData( match.Typeface.FullName, out var data ) )
            return null;
        return FontEmbeddingRights.Read( data.Span );
    }
}

namespace Vipl.BookProof.PrintSetup.Localization;

/// <summary>
/// What the paper menus, the pickers and the catalog say about a paper size (#415): its name, its dimensions in a chosen
/// unit, and whether a current standard, a withdrawn one, a trade convention or the person defines it.
/// </summary>
public static class PaperText
{
    /// <summary>A catalog format by its name, or a custom one by its dimensions in <paramref name="unit"/>.</summary>
    public static string Name( PaperFormat format, PaperUnit unit ) =>
        format.IsCustom ? ControlsText.Format( PrintSetupText.PaperCustomName, Size( format, unit ) ) : format.Name;

    public static string Size( PaperFormat format, PaperUnit unit ) => Size( format.WidthMicrometers, format.HeightMicrometers, unit );

    public static string Size( PrinterMediaSize paper, PaperUnit unit ) => Size( paper.WidthMicrometers, paper.HeightMicrometers, unit );

    /// <summary>A paper of a printer (#418): its name in the catalog, or the one its driver uses, and its dimensions.</summary>
    public static string Printer( PrinterPaper paper, PaperUnit unit )
    {
        var format = PaperCatalog.All.FirstOrDefault( format => paper.Holds( PrinterMediaSize.Of( format.WidthMicrometers, format.HeightMicrometers ) ) );
        return ControlsText.Format( ControlsText.TwoPartDetail, format?.Name ?? paper.Name, Size( paper.Size, unit ) );
    }

    private static string Size( long widthMicrometers, long heightMicrometers, PaperUnit unit ) => ControlsText.Format( PrintSetupText.PaperSize,
        PaperUnits.FromMicrometers( widthMicrometers, unit ),
        PaperUnits.FromMicrometers( heightMicrometers, unit ),
        PaperUnits.Symbol( unit ) );

    /// <summary>The paper as it lies: its name, its width and height as printed, and its orientation.</summary>
    public static string Laid( PaperChoice paper, PaperUnit unit )
    {
        var size = Size( paper.WidthMicrometers, paper.HeightMicrometers, unit );
        var named = paper.Format.IsCustom
            ? ControlsText.Format( PrintSetupText.PaperCustomName, size )
            : ControlsText.Format( ControlsText.TwoPartDetail, paper.Format.Name, size );
        return ControlsText.Format( ControlsText.TwoPartDetail, named, paper.Landscape ? PrintSetupText.PrintChoiceLandscape : PrintSetupText.PrintChoicePortrait );
    }

    /// <summary>The size in <paramref name="unit"/>, then in millimeters and inches where the unit is another one.</summary>
    public static string Sizes( PaperChoice paper, PaperUnit unit ) => new[] { unit, PaperUnit.Millimeter, PaperUnit.Inch }
        .Distinct()
        .Select( shown => Size( paper.WidthMicrometers, paper.HeightMicrometers, shown ) )
        .Aggregate( ( sizes, size ) => ControlsText.Format( ControlsText.TwoPartDetail, sizes, size ) );

    /// <summary>A text with the mark of a favorite before it.</summary>
    public static string Starred( string text, bool favorite ) => favorite ? ControlsText.Format( PrintSetupText.PaperListedFavorite, text ) : text;

    /// <summary>
    /// What sets a format apart from a sheet of a current standard, in a word or two, or null for one that is: a withdrawn
    /// standard, a trade convention, untrimmed stock or an envelope.
    /// </summary>
    public static string? Mark( PaperFormat format ) => format switch
    {
        { Status: PaperStatus.Withdrawn } => PrintSetupText.PaperMarkHistorical,
        { Status: PaperStatus.Convention } => PrintSetupText.PaperMarkConvention,
        _ => Use( format.Use )
    };

    /// <summary>What a format is used as where it is no page or sheet at its final size, in a word, or null for one that is.</summary>
    private static string? Use( PaperUse use ) => use switch
    {
        PaperUse.UntrimmedStock => PrintSetupText.PaperMarkUntrimmed,
        PaperUse.Envelope => PrintSetupText.PaperMarkEnvelope,
        _ => null
    };

    /// <summary>A format in one line: its name, its dimensions in <paramref name="unit"/>, the standard or convention that defines it, and whether it is a favorite.</summary>
    public static string Listed( PaperFormat format, PaperUnit unit, bool favorite )
    {
        if ( format.IsCustom )
            return Name( format, unit );

        var origin = ( format.Status, Mark( format ) ) switch
        {
            ( _, null ) => format.Standard,
            ( PaperStatus.Convention, { } mark ) => mark,
            ( _, { } mark ) => ControlsText.Format( PrintSetupText.PaperStandardMarked, format.Standard, mark )
        };
        return Starred( ControlsText.Format( PrintSetupText.PaperListed, format.Name, Size( format, unit ), origin ), favorite );
    }

    /// <summary>What defines a size, what it is used as where it is no page of a book, and its other names, each as a sentence.</summary>
    public static IEnumerable<string> About( PaperFormat format )
    {
        yield return format.Status switch
        {
            PaperStatus.Custom => PrintSetupText.PaperStatusCustom,
            PaperStatus.Convention => PrintSetupText.PaperStatusConvention,
            PaperStatus.Withdrawn when format.CurrentStandard.Length > 0 => ControlsText.Format( PrintSetupText.PaperStatusReplaced, format.Standard, format.CurrentStandard ),
            PaperStatus.Withdrawn => ControlsText.Format( PrintSetupText.PaperStatusWithdrawn, format.Standard ),
            _ => ControlsText.Format( PrintSetupText.PaperStatusStandard, format.Standard )
        };
        if ( format.Use != PaperUse.Sheet )
        {
            yield return format.Use == PaperUse.Envelope ? PrintSetupText.PaperUseEnvelope : PrintSetupText.PaperUseUntrimmed;
        }

        if ( !format.Aliases.IsEmpty )
        {
            yield return ControlsText.Format( PrintSetupText.PaperCatalogAliases, string.Join( ", ", format.Aliases ) );
        }
    }

    /// <summary>The heading a family of formats is listed under: its standard, its region or its trade.</summary>
    public static string Family( PaperFamily family ) => family switch
    {
        PaperFamily.IsoA => PrintSetupText.PaperFamilyIsoA,
        PaperFamily.IsoB => PrintSetupText.PaperFamilyIsoB,
        PaperFamily.JisB => PrintSetupText.PaperFamilyJisB,
        PaperFamily.IsoUntrimmed => PrintSetupText.PaperFamilyIsoUntrimmed,
        PaperFamily.Envelope => PrintSetupText.PaperFamilyEnvelope,
        PaperFamily.NorthAmerican => PrintSetupText.PaperFamilyNorthAmerican,
        PaperFamily.Architectural => PrintSetupText.PaperFamilyArchitectural,
        PaperFamily.Canadian => PrintSetupText.PaperFamilyCanadian,
        PaperFamily.Chinese => PrintSetupText.PaperFamilyChinese,
        PaperFamily.Swedish => PrintSetupText.PaperFamilySwedish,
        PaperFamily.BookTrim => PrintSetupText.PaperFamilyBookTrim,
        PaperFamily.Photo => PrintSetupText.PaperFamilyPhoto,
        PaperFamily.Card => PrintSetupText.PaperFamilyCard,
        _ => PrintSetupText.PaperStatusCustom
    };

    /// <summary>The words of the interface language a search finds a format by, beside the names and dimensions the catalog has for it.</summary>
    public static string Searchable( PaperFormat format, PaperUnit unit ) => string.Join( ' ', Listed( format, unit, false ), Family( format.Family ), Use( format.Use ) );
}

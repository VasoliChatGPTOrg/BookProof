using Xunit;
using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>
/// Issue #415 (versioned print profiles and a comprehensive searchable paper-format catalog): the sources, statuses and uses
/// of the catalog groups, the verified reference dimensions of the formats the issue lists, printer media matching that
/// never restricts a PDF, and the short list of the compact paper menu.
/// </summary>
public sealed partial class PrintModelSuite
{
    // #415: "document source/version/license for each group"; "identify envelope rather than ordinary book stock";
    // "ISO 217 RA0-RA4 and SRA0-SRA4 (untrimmed stock); distinguish trim, media and bleed".
    [ Fact( DisplayName = "Every paper format belongs to a group that names its source, reference and license, and the groups tell sheets, untrimmed stock and envelopes apart" ) ]
    public void GroupsPaperBySource()
    {
        var families = PaperCatalog.All.Select( format => format.Family ).Distinct().ToHashSet();
        Assert.True( PaperCatalog.Groups.Length == families.Count && PaperCatalog.Groups.All( group => families.Contains( group.Family ) )
               && PaperCatalog.Groups.Select( group => group.Family ).Distinct().Count() == PaperCatalog.Groups.Length,
            "A family has no group, two groups, or a group lists no format" );
        Assert.True( PaperCatalog.Groups.All( group => group.Source.Length > 0 && group.License.Length > 0 && group.Reference.StartsWith( "https://", StringComparison.Ordinal ) ),
            "A group does not name its source, reference and license" );
        Assert.True( PaperCatalog.All.All( format => format.Use == PaperCatalog.Group( format ).Use && PaperCatalog.IsCustomSize( format.WidthMicrometers, format.HeightMicrometers ) ),
            "A format does not take the use of its group, or lies outside the sizes a profile can state" );
        Assert.True( PaperCatalog.Find( "SRA4" ) is { Use: PaperUse.UntrimmedStock, Standard: "ISO 217" } sra4
               && sra4.WidthMicrometers > PaperCatalog.Find( "A4" )!.WidthMicrometers && sra4.HeightMicrometers > PaperCatalog.Find( "A4" )!.HeightMicrometers
               && PaperCatalog.Find( "A4" ) is { Use: PaperUse.Sheet },
            "SRA4 is not untrimmed stock larger than the A4 it is cut to" );
        Assert.True( PaperCatalog.Find( "C5" ) is { Use: PaperUse.Envelope, Historical: true, CurrentStandard: "DIN 678" }
               && PaperCatalog.Find( "E4" ) is { Use: PaperUse.Envelope, Status: PaperStatus.Standard, Standard: "DIN 678" }
               && PaperCatalog.Find( "C9" ) is { CurrentStandard: "" },
            "An envelope is not one, or the national standard that still specifies a withdrawn ISO 269 size is not named" );
    }

    // #415 acceptance: "tests against verified reference dimensions". The values are those of the group references:
    // mgk25's ISO paper page (ISO 217, CAN2-9.60), Wikipedia's paper size tables (ARCH, GB/T 148, SIS 01 47 11),
    // ISO/IEC 7810 and the KDP trim size list; inch sizes are exact at 25.4 mm.
    [ Fact( DisplayName = "The catalog holds the verified reference dimensions of ISO 217, ARCH, Canadian P, GB/T 148, SIS, trade, photo and card formats" ) ]
    public void HoldsReferenceDimensions()
    {
        ( string Name, long Width, long Height )[] references =
        [
            ( "RA0", 860_000, 1_220_000 ),
            ( "RA4", 215_000, 305_000 ),
            ( "SRA0", 900_000, 1_280_000 ),
            ( "SRA3", 320_000, 450_000 ),
            ( "ARCH A", 228_600, 304_800 ),
            ( "Arch 4", 609_600, 914_400 ),
            ( "ARCH E1", 762_000, 1_066_800 ),
            ( "ARCH E3", 685_800, 990_600 ),
            ( "Canadian P1", 560_000, 860_000 ),
            ( "CAN-P4", 215_000, 280_000 ),
            ( "P6 (Canada)", 107_000, 140_000 ),
            ( "GB/T D0", 764_000, 1_064_000 ),
            ( "GB-D4", 188_000, 260_000 ),
            ( "GB-D6", 92_000, 126_000 ),
            ( "SIS D3", 386_000, 545_000 ),
            ( "SIS-E4", 220_000, 310_000 ),
            ( "SIS F0", 1_044_000, 1_477_000 ),
            ( "G5 (SIS)", 169_000, 239_000 ),
            ( "C6/C5", 114_000, 229_000 ),
            ( "E4", 280_000, 400_000 ),
            ( "Government-Letter", 203_200, 266_700 ),
            ( "Trade-6.14x9.21", 155_956, 233_934 ),
            ( "Trade-8.5x8.5", 215_900, 215_900 ),
            ( "4R", 101_600, 152_400 ),
            ( "2L", 127_000, 177_800 ),
            ( "Credit card", 53_980, 85_600 ),
            ( "JIS A4", 210_000, 297_000 ),
            ( "4A0", 1_682_000, 2_378_000 )
        ];
        var wrong = references
            .Where( reference => PaperCatalog.Find( reference.Name ) is not { } format
                                                   || format.WidthMicrometers != reference.Width || format.HeightMicrometers != reference.Height )
            .Select( reference => reference.Name )
            .ToArray();
        Assert.True( wrong.Length == 0, "A format does not have its reference dimensions: " + string.Join( ", ", wrong ) );
    }

    // #415: "label DIN EN ISO 216 aliases rather than duplicate sizes"; "Japanese B distinct from ISO B"; "distinguish
    // standard, withdrawn/historical, trade convention and custom; don't imply every trade name has one universal size".
    [ Fact( DisplayName = "Standard, withdrawn, convention and custom formats are told apart, and another name of a size is an alias, never a second entry" ) ]
    public void SeparatesStatusesAndAliases()
    {
        Assert.True( PaperCatalog.All.GroupBy( format => ( format.WidthMicrometers, format.HeightMicrometers ) ).All( same => same.Count() == 1 ),
            "Two catalog entries have the same size instead of one entry with aliases" );
        Assert.True( PaperCatalog.Find( "JIS A4" )?.Id == "A4" && PaperCatalog.Find( "DIN A4" )?.Id == "A4"
               && PaperCatalog.Find( "B5" ) is { Family: PaperFamily.IsoB } && PaperCatalog.Find( "JIS B5" ) is { Family: PaperFamily.JisB },
            "JIS and DIN aliases of an ISO size became entries, or the JIS and ISO B series were merged" );
        Assert.True( PaperCatalog.Find( "A4" ) is { Status: PaperStatus.Standard } && PaperCatalog.Find( "Letter" ) is { Status: PaperStatus.Standard }
               && PaperCatalog.Find( "CAN-P4" ) is { Status: PaperStatus.Withdrawn } && PaperCatalog.Find( "SIS-G5" ) is { Status: PaperStatus.Withdrawn }
               && PaperCatalog.Find( "Legal" ) is { Status: PaperStatus.Convention } && PaperCatalog.Find( "Demy" ) is { Status: PaperStatus.Convention }
               && PaperCatalog.Custom( 100_000, 150_000 ) is { Status: PaperStatus.Custom, Use: PaperUse.Sheet },
            "A standard, withdrawn, conventional or custom format has the wrong status" );
        Assert.True( PaperCatalog.All.Where( format => format.Family == PaperFamily.BookTrim ).All( format => format.Status == PaperStatus.Convention ),
            "A trade book trim is presented as a standard size" );
        Assert.True( PaperCatalog.Search( "withdrawn" ).All( format => format.Historical ) && PaperCatalog.Search( "din 678" ).Any( format => format.Id == "C4" ),
            "The status or the current standard of a format cannot be searched" );
    }

    // #415: "searchable categorized picker"; "localization". A list shows its captions in the person's language, so a search
    // finds their words beside the catalog's own, in any letter case and with either decimal sign, and still needs every word.
    [ Fact( DisplayName = "Paper search finds the words a list shows in the person's language beside the catalog's own names and dimensions" ) ]
    public void SearchesCaptions()
    {
        Assert.Equal( [ "C5", "C6" ], Found( "istorijski 162" ) );
        Assert.Equal( [ "Letter" ], Found( "Tekući 8,5 11" ) );
        Assert.Empty( Found( "tekući c5" ) );
        Assert.Equal( PaperCatalog.Search( "jis b5" ), PaperCatalog.Search( "jis b5", Caption ) );
        return;

        static IEnumerable<string> Found( string query ) => PaperCatalog.Search( query, Caption ).Select( format => format.Id );

        static string Caption( PaperFormat format ) => format.Historical ? "Istorijski" : "tekući";
    }

    // #415: "orientation". The trim and the sheet are two settings with an orientation each, so turning one leaves the other.
    [ Fact( DisplayName = "The page and the sheet are each turned by an orientation setting of their own" ) ]
    public void TurnsPageAndSheetApart()
    {
        var profile = PrintProfiles.Create( "novel", "Novel" );
        foreach ( var ( paper, landscape ) in new[] { ( "paper", true ), ( "sheetPaper", false ) } )
        {
            profile = PrintProfiles.Set( profile, PrintPageSizes.OrientationKeyOf( paper ), PrintPageSizes.Orientation( landscape ) );
        }

        Assert.Equal( ( "landscape", "portrait" ), ( PrintProfiles.Value( profile, "orientation" ).Text, PrintProfiles.Value( profile, "sheetOrientation" ).Text ) );
        Assert.True( PrintPageSizes.Trim( profile ) is { WidthMicrometers: 210_000, HeightMicrometers: 148_000 }, "The page did not turn to landscape" );
        Assert.True( PrintImpositionSettings.Read( profile ) is { SheetWidthMicrometers: 210_000, SheetHeightMicrometers: 297_000 }, "The sheet did not stand upright" );
    }

    // #415: "printer-supported filtering without restricting PDF output"; "audit ... standard printer/IPP media
    // catalogs"; acceptance "independent of installed printer". Since #611 the catalog dialog uses the filter with what the drivers of #418
    // state, in tenths of a millimeter or whole points, so a paper is the nearest format within that rounding instead of one within 5 µm.
    // The reader of IPP sizes had no caller and is gone; the sizes it was checked with are stated here in micrometers.
    [ Fact( DisplayName = "Printer media names and sizes match catalog formats in either orientation, and filtering by printer never restricts a stated paper" ) ]
    public void MatchesPrinterMedia()
    {
        List<PrinterMediaSize> media = [ PrinterMedia.Parse( "iso_a4_210x297mm" )!.Value, PrinterMedia.Parse( "na_letter_8.5x11in" )!.Value, PrinterMediaSize.Of( 257_000, 182_000 ) ];
        Assert.True( Offering( media ).Supported( PaperCatalog.All ).Select( format => format.Id ).SequenceEqual( [ "A4", "JIS-B5", "Letter" ] ),
            "The printer media did not select exactly A4, JIS B5 and Letter in catalog order" );
        Assert.True( PrinterMedia.Parse( "na_executive_7.25x10.5in" ) is { WidthMicrometers: 184_150, HeightMicrometers: 266_700 }
               && PrinterMediaSize.Of( 279_400, 215_900 ) == PrinterMedia.Parse( "na_letter_8.5x11in" )
               && PrinterMedia.Parse( "iso_a4" ) is null && PrinterMedia.Parse( "custom_100x150" ) is null,
            "A media name or IPP size was read wrongly, or a name without dimensions was given one" );

        // A driver's rounding never makes a format another one, also where two lie closer together than drivers round.
        Assert.True( Offering( [ PrinterMediaSize.Of( 155_960, 233_930 ) ] ).Supported( PaperCatalog.All ).Select( format => format.Id ).SequenceEqual( [ "Trade-6.14x9.21" ] ),
            "A rounded size did not match its format, or matched the nearby Royal octavo" );
        Assert.Equal( PaperCatalog.All, PaperCatalog.All.Select( format => new PrinterPaper( "", Rounded( format, 10 ) ).Format ) );
        PaperFormat[] common = [ .. PaperCatalog.Common ];
        Assert.Equal( common, common.Select( format => new PrinterPaper( "", Rounded( format, 100 ) ).Format ) );
        Assert.Equal( "A4", new PrinterPaper( "w595h842", PrinterMediaSize.Of( 209_903, 297_039 ) ).Format?.Id );
        Assert.Null( new PrinterPaper( "label", PrinterMediaSize.Of( 62_000, 29_000 ) ).Format );

        var a3 = PrintProfiles.Set( PrintProfiles.Create( "p1", "Novel" ), "paper", Of( "A3" ) );
        Assert.True( Offering( media ).Supported( [ PaperCatalog.Find( "A3" )! ] ).IsEmpty && PrintPageSizes.Trim( a3 ) is { Format.Id: "A3", WidthMicrometers: 297_000 },
            "A paper the printer lacks was refused or changed for the PDF" );
        return;

        static PrinterCapabilities Offering( IEnumerable<PrinterMediaSize> media ) => new( [ .. media.Select( size => new PrinterPaper( "", size ) ) ], AnyPaper: false, BothSides: false );

        static PrinterMediaSize Rounded( PaperFormat format, long unit ) =>
            PrinterMediaSize.Of( Round( format.WidthMicrometers, unit ), Round( format.HeightMicrometers, unit ) );

        static long Round( long edge, long unit ) => ( edge + unit / 2 ) / unit * unit;
    }

    // #415: "compact Page Layout Size dropdown with only favorites/recent/common (A4/A5/A3/B5/Letter etc)"; "All catalog
    // entries reachable without permanent ribbon clutter".
    [ Fact( DisplayName = "The compact paper menu offers favorites, then recent sizes, then the common formats, each once and within its limit" ) ]
    public void ComposesShortList()
    {
        Assert.True( PaperCatalog.Common.Select( format => format.Id ).SequenceEqual( [ "A3", "A4", "A5", "B5", "Letter", "Legal", "Trade-6x9" ] ),
            "The common formats are not A3, A4, A5, B5, Letter, Legal and the US trade trim" );
        Assert.True( PaperCatalog.ShortList( [], [] ).SequenceEqual( PaperCatalog.Common ), "Without favorites or recent sizes the menu does not offer the common formats" );
        var listed = PaperCatalog.ShortList( [ "Letter", "SIS-G5" ], [ "custom:100000x150000", "Letter", "A13", "A4" ] ).Select( format => format.Id ).ToArray();
        Assert.True( listed.SequenceEqual( [ "Letter", "SIS-G5", "custom:100000x150000", "A4", "A3", "A5", "B5", "Legal", "Trade-6x9" ] ),
            "The menu does not list favorites, recent sizes and common formats once each in that order: " + string.Join( ", ", listed ) );
        Assert.True( PaperCatalog.ShortList( PaperCatalog.All.Select( format => format.Id ), [] ).Length == PaperCatalog.ShortListLimit,
            "The compact menu grew past its limit" );
    }
}

using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

/// <summary>
/// Issue #415 (versioned print profiles and a comprehensive searchable paper-format catalog): the sources, statuses and uses
/// of the catalog groups, the verified reference dimensions of the formats the issue lists, printer media matching that
/// never restricts a PDF, and the short list of the compact paper menu.
/// </summary>
internal sealed partial class PrintModelSuite
{
    private async Task PaperSourceChecks()
    {
        // #415: "document source/version/license for each group"; "identify envelope rather than ordinary book stock";
        // "ISO 217 RA0-RA4 and SRA0-SRA4 (untrimmed stock); distinguish trim, media and bleed".
        await Test( "Every paper format belongs to a group that names its source, reference and license, and the groups tell sheets, untrimmed stock and envelopes apart",
            () =>
            {
                var families = PaperCatalog.All.Select( format => format.Family ).Distinct().ToHashSet();
                Check( PaperCatalog.Groups.Length == families.Count && PaperCatalog.Groups.All( group => families.Contains( group.Family ) )
                       && PaperCatalog.Groups.Select( group => group.Family ).Distinct().Count() == PaperCatalog.Groups.Length,
                    "A family has no group, two groups, or a group lists no format" );
                Check( PaperCatalog.Groups.All( group => group.Source.Length > 0 && group.License.Length > 0 && group.Reference.StartsWith( "https://", StringComparison.Ordinal ) ),
                    "A group does not name its source, reference and license" );
                Check( PaperCatalog.All.All( format => format.Use == PaperCatalog.Group( format ).Use && PaperCatalog.IsCustomSize( format.WidthMicrometers, format.HeightMicrometers ) ),
                    "A format does not take the use of its group, or lies outside the sizes a profile can state" );
                Check( PaperCatalog.Find( "SRA4" ) is { Use: PaperUse.UntrimmedStock, Standard: "ISO 217" } sra4
                       && sra4.WidthMicrometers > PaperCatalog.Find( "A4" )!.WidthMicrometers && sra4.HeightMicrometers > PaperCatalog.Find( "A4" )!.HeightMicrometers
                       && PaperCatalog.Find( "A4" ) is { Use: PaperUse.Sheet },
                    "SRA4 is not untrimmed stock larger than the A4 it is cut to" );
                Check( PaperCatalog.Find( "C5" ) is { Use: PaperUse.Envelope, Historical: true, CurrentStandard: "DIN 678" }
                       && PaperCatalog.Find( "E4" ) is { Use: PaperUse.Envelope, Status: PaperStatus.Standard, Standard: "DIN 678" }
                       && PaperCatalog.Find( "C9" ) is { CurrentStandard: "" },
                    "An envelope is not one, or the national standard that still specifies a withdrawn ISO 269 size is not named" );
                return Task.CompletedTask;
            } );

        // #415 acceptance: "tests against verified reference dimensions". The values are those of the group references:
        // mgk25's ISO paper page (ISO 217, CAN2-9.60), Wikipedia's paper size tables (ARCH, GB/T 148, SIS 01 47 11),
        // ISO/IEC 7810 and the KDP trim size list; inch sizes are exact at 25.4 mm.
        await Test( "The catalog holds the verified reference dimensions of ISO 217, ARCH, Canadian P, GB/T 148, SIS, trade, photo and card formats",
            () =>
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
                Check( wrong.Length == 0, "A format does not have its reference dimensions: " + string.Join( ", ", wrong ) );
                return Task.CompletedTask;
            } );

        // #415: "label DIN EN ISO 216 aliases rather than duplicate sizes"; "Japanese B distinct from ISO B"; "distinguish
        // standard, withdrawn/historical, trade convention and custom; don't imply every trade name has one universal size".
        await Test( "Standard, withdrawn, convention and custom formats are told apart, and another name of a size is an alias, never a second entry",
            () =>
            {
                Check( PaperCatalog.All.GroupBy( format => ( format.WidthMicrometers, format.HeightMicrometers ) ).All( same => same.Count() == 1 ),
                    "Two catalog entries have the same size instead of one entry with aliases" );
                Check( PaperCatalog.Find( "JIS A4" )?.Id == "A4" && PaperCatalog.Find( "DIN A4" )?.Id == "A4"
                       && PaperCatalog.Find( "B5" ) is { Family: PaperFamily.IsoB } && PaperCatalog.Find( "JIS B5" ) is { Family: PaperFamily.JisB },
                    "JIS and DIN aliases of an ISO size became entries, or the JIS and ISO B series were merged" );
                Check( PaperCatalog.Find( "A4" ) is { Status: PaperStatus.Standard } && PaperCatalog.Find( "Letter" ) is { Status: PaperStatus.Standard }
                       && PaperCatalog.Find( "CAN-P4" ) is { Status: PaperStatus.Withdrawn } && PaperCatalog.Find( "SIS-G5" ) is { Status: PaperStatus.Withdrawn }
                       && PaperCatalog.Find( "Legal" ) is { Status: PaperStatus.Convention } && PaperCatalog.Find( "Demy" ) is { Status: PaperStatus.Convention }
                       && PaperCatalog.Custom( 100_000, 150_000 ) is { Status: PaperStatus.Custom, Use: PaperUse.Sheet },
                    "A standard, withdrawn, conventional or custom format has the wrong status" );
                Check( PaperCatalog.All.Where( format => format.Family == PaperFamily.BookTrim ).All( format => format.Status == PaperStatus.Convention ),
                    "A trade book trim is presented as a standard size" );
                Check( PaperCatalog.Search( "withdrawn" ).All( format => format.Historical ) && PaperCatalog.Search( "din 678" ).Any( format => format.Id == "C4" ),
                    "The status or the current standard of a format cannot be searched" );
                return Task.CompletedTask;
            } );

        // #415: "printer-supported filtering without restricting PDF output"; "audit ... standard printer/IPP media
        // catalogs"; acceptance "independent of installed printer".
        await Test( "Printer media names and IPP sizes match catalog formats in either orientation, and filtering by printer never restricts a stated paper",
            () =>
            {
                List<PrinterMediaSize> media = [ PrinterMedia.Parse( "iso_a4_210x297mm" )!.Value, PrinterMedia.Parse( "na_letter_8.5x11in" )!.Value, PrinterMedia.FromIpp( 25700, 18200 ) ];
                Check( PrinterMedia.Supported( PaperCatalog.All, media ).Select( format => format.Id ).SequenceEqual( [ "A4", "JIS-B5", "Letter" ] ),
                    "The printer media did not select exactly A4, JIS B5 and Letter in catalog order" );
                Check( PrinterMedia.Parse( "na_executive_7.25x10.5in" ) is { WidthMicrometers: 184_150, HeightMicrometers: 266_700 }
                       && PrinterMedia.FromIpp( 21590, 27940 ) == PrinterMedia.Parse( "na_letter_8.5x11in" )
                       && PrinterMedia.Parse( "iso_a4" ) is null && PrinterMedia.Parse( "custom_100x150" ) is null,
                    "A media name or IPP size was read wrongly, or a name without dimensions was given one" );

                // Hundredths of a millimeter put an inch size at most 5 µm off; distinct catalog sizes never fall within that.
                Check( PrinterMedia.Supported( PaperCatalog.All, [ PrinterMedia.FromIpp( 15596, 23393 ) ] ).Select( format => format.Id ).SequenceEqual( [ "Trade-6.14x9.21" ] ),
                    "A rounded IPP size did not match its format, or matched the nearby Royal octavo" );
                var tooClose = PaperCatalog.All.SelectMany( ( format, index ) => PaperCatalog.All.Skip( index + 1 )
                        .Where( other => PrinterMedia.Matches( other, new( format.WidthMicrometers, format.HeightMicrometers ) ) ) )
                    .ToArray();
                Check( tooClose.Length == 0, "The media tolerance merges two catalog sizes: " + string.Join( ", ", tooClose.Select( format => format.Id ) ) );

                var a3 = PrintProfiles.Set( PrintProfiles.Create( "p1", "Novel" ), "paper", Of( "A3" ) );
                Check( PrinterMedia.Supported( [ PaperCatalog.Find( "A3" )! ], media ).IsEmpty && PrintPageSizes.Trim( a3 ) is { Format.Id: "A3", WidthMicrometers: 297_000 },
                    "A paper the printer lacks was refused or changed for the PDF" );
                return Task.CompletedTask;
            } );

        // #415: "compact Page Layout Size dropdown with only favorites/recent/common (A4/A5/A3/B5/Letter etc)"; "All catalog
        // entries reachable without permanent ribbon clutter".
        await Test( "The compact paper menu offers favorites, then recent sizes, then the common formats, each once and within its limit",
            () =>
            {
                Check( PaperCatalog.Common.Select( format => format.Id ).SequenceEqual( [ "A3", "A4", "A5", "B5", "Letter", "Legal", "Trade-6x9" ] ),
                    "The common formats are not A3, A4, A5, B5, Letter, Legal and the US trade trim" );
                Check( PaperCatalog.ShortList( [], [] ).SequenceEqual( PaperCatalog.Common ), "Without favorites or recent sizes the menu does not offer the common formats" );
                var listed = PaperCatalog.ShortList( [ "Letter", "SIS-G5" ], [ "custom:100000x150000", "Letter", "A13", "A4" ] ).Select( format => format.Id ).ToArray();
                Check( listed.SequenceEqual( [ "Letter", "SIS-G5", "custom:100000x150000", "A4", "A3", "A5", "B5", "Legal", "Trade-6x9" ] ),
                    "The menu does not list favorites, recent sizes and common formats once each in that order: " + string.Join( ", ", listed ) );
                Check( PaperCatalog.ShortList( PaperCatalog.All.Select( format => format.Id ), [] ).Length == PaperCatalog.ShortListLimit,
                    "The compact menu grew past its limit" );
                return Task.CompletedTask;
            } );
    }
}

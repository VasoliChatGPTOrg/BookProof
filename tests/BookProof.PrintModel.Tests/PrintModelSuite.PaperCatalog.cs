using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

internal sealed partial class PrintModelSuite
{
    private async Task PaperCatalogChecks()
    {
        // Issue #445 (versioned paper catalog). Issue #415 grew the table to version 2 with the formats its acceptance list names
        // (ISO 217, ARCH, Canadian P, GB/T 148, SIS 01 47 11, trade, photo and card sizes), so the exact count moved from 62
        // to 154; the check still pins the count and the version, so that any further change to the table is deliberate.
        await Test( "The paper catalog lists portrait trim and sheet formats once with their standard, aliases and historical labels",
            () =>
            {
                var all = PaperCatalog.All;
                Check( PaperCatalog.Version == 2 && all.Length == 154 && all.Select( format => format.Id ).Distinct( StringComparer.OrdinalIgnoreCase ).Count() == all.Length,
                    "The catalog does not hold 154 distinct versioned formats" );
                Check( all.All( format => format.WidthMicrometers <= format.HeightMicrometers && format.Standard.Length > 0 && !format.IsCustom ),
                    "A catalog format is landscape, custom or without its standard" );
                Check( PaperCatalog.Find( "A4" ) is { WidthMicrometers: 210_000, HeightMicrometers: 297_000, Family: PaperFamily.IsoA }
                       && PaperCatalog.Find( "us letter" ) is { Id: "Letter", WidthMicrometers: 215_900, HeightMicrometers: 279_400 }
                       && PaperCatalog.Find( "DIN A5" )?.Id == "A5" && PaperCatalog.Find( "Ledger" )?.Id == "Tabloid",
                    "An identifier or alias does not find its exact format" );
                Check( PaperCatalog.Find( "B5" ) is { WidthMicrometers: 176_000, Family: PaperFamily.IsoB } && PaperCatalog.Find( "JIS B5" ) is { WidthMicrometers: 182_000, Family: PaperFamily.JisB },
                    "ISO and JIS B formats are not kept apart" );
                Check( PaperCatalog.Find( "C5" ) is { Historical: true, Standard: "ISO 269" } && PaperCatalog.Find( "A5" ) is { Historical: false },
                    "A format of a withdrawn standard lost its historical label" );
                Check( PaperCatalog.Find( "nonexistent" ) is null && PaperCatalog.Resolve( "Kindle" ) is null, "An unknown name or a device resolved to paper" );
                return Task.CompletedTask;
            } );

        await Test( "Physical and typographic units convert sizes exactly, and every catalog size survives a round trip in every unit",
            () =>
            {
                Check( PaperUnits.FromMicrometers( 25_400, PaperUnit.Inch ) == 1 && PaperUnits.FromMicrometers( 25_400, PaperUnit.Point ) == 72
                    && PaperUnits.FromMicrometers( 25_400, PaperUnit.Pica ) == 6 && PaperUnits.FromMicrometers( 210_000, PaperUnit.Centimeter ) == 21,
                    "An inch is not 72 points or 6 picas, or a centimeter is not ten millimeters" );
                Check( PaperUnits.ToMicrometers( 12, PaperUnit.Didot ) == PaperUnits.ToMicrometers( 1, PaperUnit.Cicero ) && PaperUnits.ToMicrometers( 1, PaperUnit.Cicero ) == 4_513,
                    "A cicero is not twelve Didot points of 0.376065 mm" );
                var units = Enum.GetValues<PaperUnit>();
                Check( PaperCatalog.All.All( format => units.All( unit =>
                        PaperUnits.ToMicrometers( PaperUnits.FromMicrometers( format.WidthMicrometers, unit ), unit ) == format.WidthMicrometers
                        && PaperUnits.ToMicrometers( PaperUnits.FromMicrometers( format.HeightMicrometers, unit ), unit ) == format.HeightMicrometers ) ),
                    "A catalog size changed after a round trip through a unit" );
                Check( units.All( unit => PaperUnits.Parse( PaperUnitSetting( unit ) ) == unit ) && PaperUnits.Parse( "device-px" ) is null,
                    "A unit setting does not name its unit, or device pixels were taken for a physical unit" );
                return Task.CompletedTask;
            } );

        await Test( "Custom paper sizes stay within physical limits and give the catalog format that already has the size",
            () =>
            {
                Check( PaperCatalog.Resolve( "custom:100000x150000" ) is { IsCustom: true, WidthMicrometers: 100_000, HeightMicrometers: 150_000 }
                       && PaperCatalog.Custom( 150_000, 100_000 ) is { WidthMicrometers: 100_000, HeightMicrometers: 150_000 },
                    "A custom size was not stored portrait in micrometers" );
                Check( PaperCatalog.Custom( 297_000, 210_000 ).Id == "A4", "A custom size equal to A4 was listed under a second name" );
                Check( PaperCatalog.Resolve( "custom:9999x150000" ) is null && PaperCatalog.Resolve( "custom:100000x5000001" ) is null
                                                                            && PaperCatalog.Resolve( "custom:-1x100000" ) is null && PaperCatalog.Resolve( "custom:100000" ) is null && PaperCatalog.Resolve( "custom:1e5x2e5" ) is null,
                    "A custom size outside the limits or written another way was accepted" );
                Check( Refusal( () => PaperCatalog.Custom( 5_000, 100_000 ) ).Contains( "10", StringComparison.Ordinal ), "An undersized custom format was not refused with its limits" );
                return Task.CompletedTask;
            } );

        await Test( "Paper search matches names, aliases, standards and typed dimensions in millimeters or inches",
            () =>
            {
                Check( Found( "a4" ).Contains( "A4" ) && Found( "148×210" ).SequenceEqual( [ "A5" ] ) && Found( "8,5 x 11" ).SequenceEqual( [ "Letter" ] ),
                    "A name or typed dimensions did not find the format" );
                Check( Found( "jis b5" ).SequenceEqual( [ "JIS-B5" ] ) && Found( "ISO 269" ).All( id => PaperCatalog.Find( id )!.Family == PaperFamily.Envelope )
                                                                       && Found( "" ).Length == PaperCatalog.All.Length && Found( "no such paper" ).Length == 0,
                    "A standard, an alias or an empty query did not list the right formats" );
                return Task.CompletedTask;

                static string[] Found( string query ) => [ .. PaperCatalog.Search( query ).Select( format => format.Id ) ];
            } );

        // Issue #445 (versioned paper catalog and devices by role), from 09ffab34: a profile accepts only catalog papers,
        // custom sizes and devices. Issue #444 (invalid values) changed what a profile file with an unknown paper does: the
        // paper alone is refused, kept as written and reported, and the trim inherits instead of the whole file failing.
        await Test( "Device profiles describe screens apart from paper, and a profile accepts only catalog papers, custom sizes and devices",
            () =>
            {
                Check( DeviceProfileCatalog.All.Length == 40 && DeviceProfileCatalog.Source.Length > 0 && DeviceProfileCatalog.Find( "default" ) is { Input: not null, Output: not null }
                       && DeviceProfileCatalog.Find( "kindle_pw" ) is { Input: null, Output: { PixelsPerInch: 212, WidthPixels: 658, HeightPixels: 940 } }
                       && DeviceProfileCatalog.Find( "tablet" )?.Output?.PhysicalSize is null,
                    "A device lost its screen, its role or the absence of a fixed screen" );
                Check( DeviceProfileCatalog.Inputs.All( device => device.Input is not null ) && DeviceProfileCatalog.Outputs.Count() > DeviceProfileCatalog.Inputs.Count(),
                    "Input and output devices are not listed by their role" );
                var empty = PrintProfiles.Create( "p1", "Novel" );
                Check( PrintProfiles.Set( empty, "paper", Of( "custom:120000x190000" ) ).Values[ "paper" ].Text == "custom:120000x190000"
                       && PrintProfiles.Set( empty, "outputProfile", Of( "kindle_pw" ) ).Values.ContainsKey( "outputProfile" ),
                    "A custom size or a catalog device was refused" );
                Check( SetRefusal( empty, "paper", Of( "Kindle" ) ).Contains( "paper", StringComparison.Ordinal )
                       && SetRefusal( empty, "sheetPaper", Of( "A13" ) ).Length > 0
                       && SetRefusal( empty, "inputProfile", Of( "A4" ) ).Length > 0,
                    "An unknown paper, a device named as paper or paper named as a device was accepted" );
                var saved = PrintProfiles.Set( PrintProfiles.Set( empty, "paper", Of( "custom:120000x190000" ) ), "outputProfile", Of( "kobo" ) );
                Check( PrintProfileFile.Parse( PrintProfileFile.Serialize( saved ) ).Equals( saved ), "A custom paper or a device did not survive the profile file" );
                var written = PrintProfileFile.Serialize( PrintProfiles.Set( empty, "paper", Of( "A5" ) ) );
                var unknownPaper = PrintProfileFile.Parse( written.Replace( "\"paper\": \"A5\"", "\"paper\": \"A13\"", StringComparison.Ordinal ) );
                Check( written.Contains( "\"paper\": \"A5\"", StringComparison.Ordinal ) && !PrintProfiles.States( unknownPaper, "paper" )
                    && PrintProfileFile.Findings( unknownPaper ) is [ { Kind: PrintProfileFindingKind.RefusedValue, Path: "settings.paper", WrittenValue: "\"A13\"" } ]
                    && PrintPageSizes.Trim( unknownPaper ).Origin == PrintSettingOrigin.Default,
                    "An unknown paper in a profile file was taken, or not refused alone and reported" );
                return Task.CompletedTask;
            } );

        await Test( "The trim follows paper and orientation, a device sets it only for a device-sized document, and the sheet and image resolution never follow a device",
            () =>
            {
                var empty = PrintProfiles.Create( "p1", "Novel" );
                Check( PrintPageSizes.Trim( empty ) is { WidthMicrometers: 148_000, HeightMicrometers: 210_000, Origin: PrintSettingOrigin.Default, Format.Id: "A5" },
                    "The default trim is not portrait A5" );
                var landscape = PrintProfiles.Set( PrintProfiles.Set( empty, "paper", Of( "Letter" ) ), "orientation", Of( "landscape" ) );
                Check( PrintPageSizes.Trim( landscape ) is { WidthMicrometers: 279_400, HeightMicrometers: 215_900, Origin: PrintSettingOrigin.Profile },
                    "Landscape did not swap the edges of the stated paper" );
                Check( PrintPageSizes.Trim( empty, "B5", "landscape" ) is { WidthMicrometers: 250_000, HeightMicrometers: 176_000, Origin: PrintSettingOrigin.Document }
                       && PrintPageSizes.Trim( landscape, "B5" ).Format.Id == "Letter",
                    "The book's page size did not fill an unstated paper, or overrode a stated one" );

                var device = PrintProfiles.Set( landscape, "outputProfile", Of( "kindle_pw" ) );
                Check( PrintPageSizes.Trim( device ).Format.Id == "Letter", "A device changed the trim without a device-sized document" );
                var sized = PrintProfiles.Set( PrintProfiles.Set( device, "profileSize", Of( true ) ), "orientation", Of( "portrait" ) );
                Check( PrintPageSizes.Trim( sized ) is { WidthMicrometers: 78_836, HeightMicrometers: 112_623, Origin: PrintSettingOrigin.Device, Format.IsCustom: true },
                    "A device-sized document does not have the device screen at its resolution" );
                Check( PrintPageSizes.Trim( PrintProfiles.Set( sized, "outputProfile", Of( "tablet" ) ) ).Format.Id == "Letter",
                    "A device without a fixed screen replaced the paper" );
                Check( PrintPageSizes.Sheet( sized ) is { WidthMicrometers: 210_000, HeightMicrometers: 297_000, Origin: PrintSettingOrigin.Default }
                       && PrintProfiles.Value( sized, "pdfImageDpi" ).Number == 300,
                    "The device changed the sheet or the image resolution" );
                return Task.CompletedTask;
            } );
    }

    private static string PaperUnitSetting( PaperUnit unit ) => unit switch
    {
        PaperUnit.Millimeter => "mm",
        PaperUnit.Centimeter => "cm",
        PaperUnit.Inch => "in",
        PaperUnit.Point => "pt",
        PaperUnit.Pica => "pc",
        PaperUnit.Didot => "didot",
        _ => "cicero"
    };
}

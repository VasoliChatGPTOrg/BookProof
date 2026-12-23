using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

public sealed partial class PrintModelSuite
{
    /// <summary>
    /// A stand-in for the programs of CUPS, installed under each of their names. It answers as they do for two printers, appends every argument to
    /// <c>arguments.log</c>, one a line, and keeps what <c>lp</c> reads from its standard input. The <c>mode</c> file chooses how it answers:
    /// <c>ok</c>, <c>refuse</c> (the queue takes no job) or <c>hang</c> (a print server that does not answer).
    /// </summary>
    private const string FakeCups = """
        #!/bin/sh
        dir=$(dirname "$0")
        mode=$(cat "$dir/mode")
        printf '%s\n' "$(basename "$0")" "$@" >> "$dir/arguments.log"
        [ "$mode" = hang ] && sleep 30
        case "$(basename "$0") $1" in
            "lpstat -e") printf 'Kitchen\nOffice_Laser\n' ;;
            "lpstat -d") echo "podrazumevano odredište sistema: Office_Laser" ;;
            lpoptions*) printf 'PageSize/Media Size: Letter *A4 A5\nDuplex/2-Sided Printing: *None DuplexNoTumble DuplexTumble\n' ;;
            lp\ *)
                [ "$mode" = refuse ] && { echo "lp: The printer or class does not exist." >&2; exit 1; }
                cat > "$dir/job.pdf"
                echo "request id is Office_Laser-7 (1 file(s))" ;;
        esac
        """;

    private static readonly PrinterMediaSize A4 = PrinterMediaSize.Of( 210_000, 297_000 ), A5 = PrinterMediaSize.Of( 148_000, 210_000 );

    // Issue #418 ("native print dialog or device capabilities", "copies, duplex, scaling", "platform adapters", "verification with an actual printer
    // or a documented simulated-device limitation"): the queue of Linux and macOS is reached through the programs of CUPS. There is no printer
    // where the checks run, so a stand-in for these programs shows which printers and capabilities are read, and that a job arrives with its bytes,
    // its printer and its options as separate arguments, whatever characters the name of the book has.
    [ Fact( DisplayName = "A print reaches the CUPS queue of the chosen printer with its copies, sides, paper and scaling" ) ]
    public async Task CupsTakesJob()
    {
        using FakeCupsFolder cups = new( "ok" );
        var ( folder, printers ) = ( cups.Path, cups.Printers );
        Assert.Equal( PrinterAccess.Listed, printers.Access );
        var installed = await printers.ListAsync( TestContext.Current.CancellationToken );
        Assert.Equal( [ new( "Office_Laser", "Office Laser", IsDefault: true ), new( "Kitchen", "Kitchen" ) ], installed );

        var offered = await printers.CapabilitiesAsync( installed[ 0 ], TestContext.Current.CancellationToken );
        Assert.True( offered.BothSides );
        Assert.Equal( [ "Letter", "A4", "A5" ], offered.Papers.Select( paper => paper.Id ) );
        Assert.Equal( "A4", offered.Papers.Single( paper => paper.IsDefault ).Id );

        File.Delete( Path.Combine( folder, "arguments.log" ) );
        ImmutableArray<byte> pdf = [ .. "%PDF-1.7 "u8, 0, 255, 10 ];
        PrintJob job = new( installed[ 0 ], "Knjiga \"$(whoami)\"; -d Kitchen", 3, PrinterSides.ShortEdge, offered.PaperOf( A5 ), FitsPaper: false );
        await printers.PrintAsync( job, pdf, TestContext.Current.CancellationToken );
        Assert.Equal( pdf, await File.ReadAllBytesAsync( Path.Combine( folder, "job.pdf" ), TestContext.Current.CancellationToken ) );
        Assert.Equal( [ "lp", "-d", "Office_Laser", "-n", "3", "-t", job.Title, "-o", "collate=true", "-o", "sides=two-sided-short-edge", "-o", "media=A5", "-o", "print-scaling=none" ],
            await File.ReadAllLinesAsync( Path.Combine( folder, "arguments.log" ), TestContext.Current.CancellationToken ) );
    }

    // Issue #418 ("printer failure", "cancel"): the reason a queue gives reaches the person who prints, a queue that does not answer is given up when
    // the work is canceled, and a computer without CUPS has no printers instead of an error.
    [ Fact( DisplayName = "A refused print says why, a canceled one stops, and a computer without CUPS has no printers" ) ]
    public async Task CupsRefusesJob()
    {
        using FakeCupsFolder cups = new( "refuse" );
        var ( folder, printers ) = ( cups.Path, cups.Printers );
        PrintJob job = new( new( "Gone", "Gone" ), "Book", 1, PrinterSides.OneSided, null, FitsPaper: true );
        ImmutableArray<byte> large = [ .. new byte[ 1 << 20 ] ];

        var refused = await Assert.ThrowsAsync<BookOperationRefusedException>( () => printers.PrintAsync( job, large, TestContext.Current.CancellationToken ) );
        Assert.Contains( "The printer or class does not exist.", refused.Message, StringComparison.Ordinal );

        await File.WriteAllTextAsync( Path.Combine( folder, "mode" ), "hang", TestContext.Current.CancellationToken );
        using CancellationTokenSource stopped = new( TimeSpan.FromMilliseconds( 200 ) );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => printers.PrintAsync( job, large, stopped.Token ) );

        CupsPrinters missing = new( null );
        Assert.Equal( PrinterAccess.None, missing.Access );
        Assert.Empty( await missing.ListAsync( TestContext.Current.CancellationToken ) );
        Assert.Equal( PrinterAccess.None, new NoPrinters().Access );
        await Assert.ThrowsAsync<BookOperationRefusedException>( () => new NoPrinters().PrintAsync( job, large, TestContext.Current.CancellationToken ) );
    }

    // Issue #418 ("device capabilities"): drivers name their papers after the catalog, in points or as PWG 5101.1 does (#415), and one that takes any
    // size says so with a Custom entry. A paper is found by its size, so pages of A4 find iso_a4_210x297mm; a size the driver has no name for is stated.
    [ Fact( DisplayName = "The papers of a CUPS driver are read in every way drivers name them" ) ]
    public void CupsPapers()
    {
        var named = CupsAnswers.Capabilities( "PageSize/Media Size: Letter *A4.Borderless w612h1008 EnvDL Unknown Custom.WIDTHxHEIGHT\nHPDuplex/Duplexer: *True False\nDuplex/Two-Sided: *None" );
        Assert.Equal( [ "Letter", "A4.Borderless", "w612h1008", "EnvDL" ], named.Papers.Select( paper => paper.Id ) );
        Assert.True( named.AnyPaper );
        Assert.False( named.BothSides );
        Assert.Equal( "A4.Borderless", named.PaperFor( A4 )?.Id );
        Assert.Equal( "w612h1008", named.PaperOf( PrinterMediaSize.Of( 215_900, 355_600 ) )?.Id );
        Assert.Equal( new( "", A5 ), named.PaperOf( A5 ) );
        Assert.Contains( "media=Custom.148x210mm", CupsAnswers.Arguments( new( null, "Book", 1, PrinterSides.LongEdge, named.PaperOf( A5 ), FitsPaper: true ) ) );

        var everywhere = CupsAnswers.Capabilities( "PageSize/Media Size: iso_a4_210x297mm *na_letter_8.5x11in\nDuplex/Duplex: None *DuplexNoTumble DuplexTumble\n" );
        Assert.False( everywhere.AnyPaper );
        Assert.True( everywhere.BothSides );
        Assert.Equal( "iso_a4_210x297mm", everywhere.PaperFor( A4 )?.Id );
        Assert.Equal( "na_letter_8.5x11in", everywhere.PaperFor( A5 )?.Id );

        Assert.Empty( CupsAnswers.Capabilities( "" ).Papers );
        Assert.Equal( [ new( "Only", "Only" ) ], CupsAnswers.Printers( "Only\n", "no system default destination\n" ) );
    }

    // Issue #418 ("copies, duplex"): the profile states how many copies a print has and over which edge its sheets turn. Sheets that are turned by
    // hand reach the printer one side at a time, since the imposition already gives them in that order.
    [ Fact( DisplayName = "A job starts with the copies and the sides the profile states" ) ]
    public void JobOfProfile()
    {
        var profile = PrintProfiles.Create( "copies", "Copies" );
        Assert.Equal( new( 1, PrinterSides.LongEdge ), PrintJobDefaults.Read( profile ) );
        Assert.Equal( ( 1, 100 ), PrintJobDefaults.CopyLimits );

        profile = PrintProfiles.Edit( profile, "copies", PrintSettingValue.Of( 4m ) );
        Assert.Equal( PrinterSides.LongEdge, Turned( "long-edge" ).Sides );
        Assert.Equal( PrinterSides.ShortEdge, Turned( "short-edge" ).Sides );
        Assert.Equal( new( 4, PrinterSides.OneSided ), Turned( "manual" ) );
        Assert.Equal( PrinterSides.OneSided, Turned( "off" ).Sides );
        return;

        PrintJobDefaults Turned( string duplex ) => PrintJobDefaults.Read( PrintProfiles.Edit( profile, "duplex", PrintSettingValue.Of( duplex ) ) );
    }

    /// <summary>A folder with <see cref="FakeCups"/> under each name; the test is skipped where it cannot run.</summary>
    private sealed class FakeCupsFolder : IDisposable
    {
        private readonly DirectoryInfo _folder;

        public FakeCupsFolder( string mode )
        {
            Assert.SkipWhen( OperatingSystem.IsWindows(), "The stand-in for CUPS needs a POSIX shell." );
            _folder = Directory.CreateTempSubdirectory( "bookproof-cups" );
            File.WriteAllText( System.IO.Path.Combine( Path, "mode" ), mode );
            foreach ( var tool in new[] { "lp", "lpstat", "lpoptions" } )
            {
                var path = System.IO.Path.Combine( Path, tool );
                File.WriteAllText( path, FakeCups );
                if ( !OperatingSystem.IsWindows() )
                {
                    File.SetUnixFileMode( path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
                }
            }

            Printers = new( Path );
        }

        public string Path => _folder.FullName;

        public CupsPrinters Printers { get; }

        public void Dispose() => _folder.Delete( true );
    }
}

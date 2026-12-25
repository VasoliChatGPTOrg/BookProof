using System.Buffers.Binary;
using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>Printing on a printer (#418) with printers that only record what they are asked.</summary>
public sealed class PrintingTests
{
    private static readonly PrinterMediaSize A4 = PrinterMediaSize.Of( 210_000, 297_000 ), A5 = PrinterMediaSize.Of( 148_000, 210_000 );

    /// <summary>A Windows printer at 600 dots per inch that leaves 5 mm along the edges of A4 blank.</summary>
    private static readonly PrinterDevice Laser = new( new( 600, 600 ), new( 4961, 7016 ), new( 118, 118, 4725, 6780 ) );

    private static PrintProfile Profile => PrintProfiles.Create( "printing", "Printing" );

    // Issue #418 ("scaling and orientation", "printable-area warnings"): a printer that draws page by page counts from the corner of the area it
    // reaches. A page keeps its size in the middle of the paper, a landscape page is turned onto portrait paper, and a page that is to fit is as large as
    // that area. Windows prints this way; no printer is needed to check where a page stands.
    [ Theory( DisplayName = "A page stands in the middle of the paper at its size, turned where it lies across, or fills what the printer reaches" ) ]
    [ MemberData( nameof( Places ) ) ]
    public void PagePlaces( double width, double height, bool fits, string place, bool turned ) =>
        Assert.Equal( ( PixelRect.Parse( place ), turned ), Laser.Place( new( width, height ), fits ) );

    public static TheoryData<double, double, bool, string, bool> Places => new()
    {
        {
            595.28, 841.89, false, "-118, -118, 4961, 7016", false
        },
        {
            419.53, 595.28, false, "614, 910, 3496, 4961", false
        },
        {
            595.28, 419.53, false, "614, 910, 3496, 4961", true
        },
        {
            419.53, 595.28, true, "0, 38, 4725, 6704", false
        }
    };

    // Issue #418 ("copies, duplex", "device capabilities"): the driver takes the sides, the paper and the orientation in its own structure, and copies
    // printed on both sides each start on a new sheet. What else the driver has in the structure stays.
    [ Fact( DisplayName = "A Windows driver is asked for the paper, the sides and the orientation, and every copy starts on a new sheet" ) ]
    public void DriverMode()
    {
        var mode = new byte[ 220 ];
        BinaryPrimitives.WriteInt32LittleEndian( mode.AsSpan( 72 ), 0x800 );
        PrintJob job = new( null, "Book", 2, PrinterSides.ShortEdge, new( "9", A4 ), FitsPaper: false );
        PrinterDriverMode.Apply( mode, job, landscape: true );
        Assert.Equal( 0x800 | 0x1 | 0x2 | 0x100 | 0x1000, BinaryPrimitives.ReadInt32LittleEndian( mode.AsSpan( 72 ) ) );
        Assert.Equal( ( 2, 9, 1, 3 ), ( At( 76 ), PrinterDriverMode.PaperOf( mode ), At( 86 ), At( 94 ) ) );

        PrinterDriverMode.Apply( mode, job with
        {
            Paper = new( "", A5 ),
            Sides = PrinterSides.LongEdge
        }, landscape: false );
        Assert.Equal( ( 1, 256, 2100, 1480, 2 ), ( At( 76 ), At( 78 ), At( 80 ), At( 82 ), At( 94 ) ) );
        Assert.Equal( 0x4 | 0x8, BinaryPrimitives.ReadInt32LittleEndian( mode.AsSpan( 72 ) ) & ( 0x4 | 0x8 ) );

        Assert.Equal( [ 0, 1, 2, null, 0, 1, 2 ], PrinterDriverMode.Pages( 3, job ) );
        Assert.Equal( [ 0, 1, 2, 0, 1, 2 ], PrinterDriverMode.Pages( 3, job with
        {
            Sides = PrinterSides.OneSided
        } ) );
        Assert.Equal( 4_995, Laser.UnprintableEdge );
        return;

        short At( int offset ) => BinaryPrimitives.ReadInt16LittleEndian( mode.AsSpan( offset ) );
    }

    // Issue #418 ("native print dialog or device capabilities, copies, duplex, scaling", "printable-area warnings"): the dialog starts from the profile,
    // offers only what the chosen printer has, and says before anything is printed what that printer would do differently.
    [ AvaloniaFact( DisplayName = "The print dialog starts from the profile and offers what the chosen printer can do" ) ]
    public void DialogFollowsPrinter()
    {
        RibbonMenu.LoadStyles( true );
        Printers printers = new( new( "Laser", "Laser", IsDefault: true ), new( "Labels", "Labels" ) )
        {
            Offered =
            {
                [ "Laser" ] = new( [ new( "A4", A4, IsDefault: true ), new( "A5", A5 ) ], AnyPaper: false, BothSides: true ),
                [ "Labels" ] = new( [ new( "A4", A4 ), new( "w283h425", PrinterMediaSize.Of( 100_000, 150_000 ), IsDefault: true ) ], AnyPaper: false, BothSides: false )
                {
                    UnprintableEdge = 6_000
                }
            }
        };
        var profile = PrintProfiles.Edit( PrintProfiles.Edit( Profile, "copies", PrintSettingValue.Of( 3m ) ), "duplex", PrintSettingValue.Of( "long-edge" ) );
        var report = Report( profile );
        using var dialog = new PrintJobDialog( new( printers, printers.Installed, report, "Book" ) );
        object? answer = null;
        dialog.CloseRequested += result => answer = result;
        dialog.ReportOpened();
        Dispatcher.UIThread.RunJobs();
        Assert.True( dialog.Print.IsEnabled );
        Assert.Equal( "A5", Paper( dialog ).Id );
        Assert.Equal( 3m, dialog.Copies.Value );
        Assert.DoesNotContain( PrintSetupText.PrintJobNeedsHand, dialog.Notes.Text, StringComparison.Ordinal );
        Press( dialog.Print );
        Assert.Equal( new PrintJobChoice( new( printers.Installed[ 0 ], "Book", 3, PrinterSides.LongEdge, new( "A5", A5 ), FitsPaper: false ) ), answer );

        dialog.Printers.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( "w283h425", Paper( dialog ).Id );
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintJobPaperTooSmall, PaperText.Size( A5, PaperUnit.Millimeter ) ), dialog.Notes.Text, StringComparison.Ordinal );
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintJobEdge, 6m, 3m, "mm" ), dialog.Notes.Text, StringComparison.Ordinal );
        Assert.Contains( PrintSetupText.PrintJobNeedsHand, dialog.Notes.Text, StringComparison.Ordinal );
        dialog.Paper.SelectedIndex = 0;
        Assert.Contains( ControlsText.Format( PrintSetupText.PrintJobPaperLarger, PaperText.Size( A5, PaperUnit.Millimeter ) ), dialog.Notes.Text, StringComparison.Ordinal );
        dialog.Scaling.SelectedIndex = 1;
        dialog.Copies.Value = 1m;
        Press( dialog.Print );
        Assert.Equal( new PrintJobChoice( new( printers.Installed[ 1 ], "Book", 1, PrinterSides.OneSided, new( "A4", A4 ), FitsPaper: true ) ), answer );

        Press( dialog.Export );
        Assert.Equal( new PrintJobChoice( null ), answer );
    }

    // Issue #418 ("platform adapters with a PDF fallback"): where no printer is installed the dialog says so and still leads to the PDF.
    [ AvaloniaFact( DisplayName = "Without a printer the print dialog offers the PDF" ) ]
    public void DialogWithoutPrinters()
    {
        RibbonMenu.LoadStyles( true );
        using var dialog = new PrintJobDialog( new( new NoPrinters(), [], Report( Profile ), "Book" ) );
        dialog.ReportOpened();
        Assert.False( dialog.Print.IsVisible );
        Assert.False( dialog.Notes.IsVisible );
        Assert.Equal( PrintSetupText.PrintJobNoPrinters, dialog.FindControl<TextBlock>( "PrintJobSummary" )!.Text );
        object? answer = null;
        dialog.CloseRequested += result => answer = result;
        Press( dialog.Export );
        Assert.Equal( new PrintJobChoice( null ), answer );
    }

    // Issue #418 ("print and export the same output", "printer failure", "source or profile changed while a dialog is open"): the printer gets the PDF that
    // Export PDF would write, a refusal is said, a print whose profile changed under the dialog is not printed, and the dialog can lead to Export PDF.
    // A platform with a print dialog of its own, such as a browser, is asked at once.
    [ AvaloniaFact( DisplayName = "Print sends the PDF that Export PDF writes, unless the profile changed meanwhile or the printer refuses" ) ]
    public async Task WorkspacePrints()
    {
        using var opened = await PrintOutputRangeTests.Opened.CreateAsync();
        var ( host, workspace ) = ( opened.Host, opened.Workspace );
        Printers printers = new( new Printer( "Laser", "Laser", IsDefault: true ) );
        host.Printers = printers;
        PrintJob job = new( printers.Installed[ 0 ], "Book", 2, PrinterSides.OneSided, null, FitsPaper: false );
        host.ChoosePrinter = _ => Answer( new( job ) );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.ExportPdf );
        var sent = Assert.Single( printers.Sent );
        Assert.Equal( job, sent.Job );
        Assert.Equal( Assert.Single( host.Written ), sent.Pdf );

        host.ChoosePrinter = _ => Answer( null );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        Assert.Single( printers.Sent );

        host.ChoosePrinter = _ => Answer( new( null ) );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        Assert.Equal( 2, host.Written.Count );
        Assert.Single( printers.Sent );

        printers.Refusal = "Out of paper.";
        host.ChoosePrinter = _ => Answer( new( job ) );
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        Assert.Equal( ControlsText.Format( PrintSetupText.PrintJobNotPrinted, "Out of paper." ), host.Status );
        Assert.Equal( 2, host.Works.Count( work => work.Work == PrintWork.Printing ) );
        Assert.Equal( 0, host.RunningWorks );

        printers.Refusal = null;
        printers.Access = PrinterAccess.PlatformDialog;
        host.ChoosePrinter = _ => throw new InvalidOperationException();
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        Assert.Null( printers.Sent[ ^ 1 ].Job.Printer );
        Assert.Equal( PrintSetupText.PrintJobHandedOver, host.Status );

        printers.Access = PrinterAccess.Listed;
        host.ChoosePrinter = async _ =>
        {
            await opened.StateAsync( ( PrintOutputRange.SelectionKey, "2" ) );
            return new( job );
        };
        var before = printers.Sent.Count;
        await workspace.RunPrintOutputCommandAsync( PrintOutputCommand.Print );
        Assert.Equal( before, printers.Sent.Count );
        Assert.Equal( PrintSetupText.PrintOutputSourceChanged, host.Status );
        return;

        static Task<PrintJobChoice?> Answer( PrintJobChoice? choice ) => Task.FromResult( choice );
    }

    // Issue #418 ("cancel/progress"): while a print is laid out the status line shows it and offers to cancel it. A canceled preview says how it
    // starts again and shows no old print as current, a canceled export writes nothing, and the next output lays the print out anew.
    [ AvaloniaFact( DisplayName = "A long layout is shown as running work and can be canceled" ) ]
    public async Task LayoutIsCanceled()
    {
        using var opened = await PrintOutputRangeTests.Opened.CreateAsync();
        var ( host, workspace ) = ( opened.Host, opened.Workspace );
        TaskCompletionSource waiting = new( TaskCreationOptions.RunContinuationsAsynchronously );
        host.RenderAsyncOverride = async ( _, cancellationToken ) =>
        {
            waiting.SetResult();
            await Task.Delay( Timeout.Infinite, cancellationToken );
            throw new InvalidOperationException();
        };
        var laidOut = opened.StateAsync( ( "orientation", "landscape" ) );
        await waiting.Task;
        Assert.Equal( 1, host.RunningWorks );
        Assert.Equal( PrintWork.LayingOut, host.Works[ ^ 1 ].Work );
        host.Works[ ^ 1 ].Cancel();
        await laidOut;
        Assert.Equal( 0, host.RunningWorks );
        Assert.Equal( PrintSetupText.PrintPreviewStopped, workspace.PrintPreview.Message );

        waiting = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var exported = opened.ExportAsync();
        await waiting.Task;
        host.Works[ ^ 1 ].Cancel();
        await exported;
        Assert.Empty( host.Written );
        Assert.Equal( 0, host.RunningWorks );

        host.RenderAsyncOverride = null;
        await opened.ExportAsync();
        Assert.Single( host.Written );
    }

    private static PrinterPaper Paper( PrintJobDialog dialog ) => Assert.IsType<DialogOption<PrinterPaper?>>( dialog.Paper.SelectedItem ).Value!;

    private static void Press( Button button ) => button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

    /// <summary>A print of one A5 page, whose PDF states only that.</summary>
    private static PrintPreflightReport Report( PrintProfile profile )
    {
        ImmutableArray<byte> pdf = [ .. "%PDF-1.7\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 419.53 595.28]>>endobj\ntrailer<</Root 1 0 R>>"u8 ];
        PrintArtifacts print = new( pdf, [], 1, 419.53, 595.28, PrintSetupTests.PreviewSheets( 1 ), [], [] );
        return PrintPreflightReport.Create( print, profile, PrintPreviewSurface.Pages );
    }

    /// <summary>Printers that answer from a table and keep what they are sent.</summary>
    internal sealed class Printers( params Printer[] installed ) : IPrinters
    {
        public ImmutableArray<Printer> Installed { get; } = [ .. installed ];

        public Dictionary<string, PrinterCapabilities> Offered { get; } = [];

        public List<( PrintJob Job, ImmutableArray<byte> Pdf )> Sent { get; } = [];

        public string? Refusal { get; set; }

        /// <summary>What a question about a printer waits for before it is answered.</summary>
        public Task Answers { get; set; } = Task.CompletedTask;

        public PrinterAccess Access { get; set; } = PrinterAccess.Listed;

        public Task<ImmutableArray<Printer>> ListAsync( CancellationToken cancellationToken ) => Task.FromResult( Installed );

        public async Task<PrinterCapabilities> CapabilitiesAsync( Printer printer, CancellationToken cancellationToken )
        {
            await Answers;
            return Offered[ printer.Id ];
        }

        public Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken )
        {
            if ( Refusal is not null )
            {
                throw new BookOperationRefusedException( Refusal );
            }
            Sent.Add( ( job, pdf ) );
            return Task.CompletedTask;
        }
    }
}

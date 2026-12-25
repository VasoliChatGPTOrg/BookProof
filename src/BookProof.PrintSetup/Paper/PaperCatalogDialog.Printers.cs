using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

public sealed partial class PaperCatalogDialog
{
    private readonly IPrinters _printers;
    private readonly TextBlock _printerNote;

    // Session: kept, the dialog is modal and cancels it when it closes.
    private readonly LatestOperation _asking = new();

    private PrinterCapabilities? _capabilities;

    /// <summary>Whose papers are listed (#415: "filter unsupported hardware only when requested"): every size, until one of the installed printers is chosen.</summary>
    public ComboBox Printers { get; }

    /// <summary>What there is to say about the chosen printer: that it is being asked, or that it does not name its papers.</summary>
    public string? PrinterNote => _printerNote.IsVisible ? _printerNote.Text : null;

    private Printer? ChosenPrinter => ( Printers.SelectedItem as DialogOption<Printer?> )?.Value;

    /// <summary>The printer whose papers the list is narrowed to; one that names none narrows nothing.</summary>
    private Printer? NarrowedTo => _capabilities is { Papers.IsEmpty: false } ? ChosenPrinter : null;

    protected override void Dispose( bool disposing )
    {
        _asking.Dispose();
        base.Dispose( disposing );
    }

    /// <summary>Offers the installed printers once they are known. The catalog does not wait for them, and is the same without any.</summary>
    private Task ListPrintersAsync() => _printers.Access != PrinterAccess.Listed
        ? Task.CompletedTask
        : _asking.RunAsync( async work =>
        {
            var installed = await _printers.ListAsync( work.Token );
            if ( !work.IsCurrent || IsClosed || installed.IsEmpty )
                return;

            var options = PrinterOptions( installed );
            Printers.ItemsSource = options;
            Printers.SelectedItem = options[ 0 ];
            Printers.IsVisible = true;
        } );

    private static DialogOption<Printer?>[] PrinterOptions( ImmutableArray<Printer> installed ) =>
    [
        new( null, PrintSetupText.PaperCatalogAnyPrinter ),
        .. installed.Select( printer => new DialogOption<Printer?>( printer, ControlsText.Format( PrintSetupText.PaperCatalogOfPrinter, printer.Name ) ) )
    ];

    /// <summary>Narrows the list to the papers of the chosen printer when it has named them. Without a search the shown paper stays, whether the printer has it or not.</summary>
    private Task AskPrinterAsync()
    {
        if ( ChosenPrinter is { } printer )
            return _asking.RunAsync( work => NarrowToAsync( printer, work ) );

        _asking.Cancel();
        NotePrinter( "" );

        // The list of printers itself arrives here too; it changes nothing that is typed or chosen meanwhile.
        if ( _capabilities is not null )
        {
            Narrow( null );
        }

        return Task.CompletedTask;
    }

    private async Task NarrowToAsync( Printer printer, LatestOperation.Ticket work )
    {
        NotePrinter( PrintSetupText.PrintJobAsking );
        var capabilities = await _printers.CapabilitiesAsync( printer, work.Token );
        if ( !work.IsCurrent || IsClosed )
            return;

        Narrow( capabilities );
    }

    private void Narrow( PrinterCapabilities? capabilities )
    {
        _capabilities = capabilities;
        NotePrinter( capabilities is { Papers.IsEmpty: true } ? PrintSetupText.PaperCatalogPrinterUnknown : "" );
        List();
    }

    private void NotePrinter( string note ) => ( _printerNote.Text, _printerNote.IsVisible ) = ( note, note.Length > 0 );

    private ImmutableArray<PaperFormat> OfPrinter( ImmutableArray<PaperFormat> formats ) =>
        NarrowedTo is null ? formats : _capabilities!.Supported( formats );
}

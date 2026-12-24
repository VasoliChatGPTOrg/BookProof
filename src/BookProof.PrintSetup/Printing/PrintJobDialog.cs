using Avalonia.Layout;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The print dialog (#418: "native print dialog or device capabilities, copies, duplex, scaling and orientation, printable-area warnings"). It
/// offers what the chosen printer says it can do, starts from what the profile states, and says beforehand what that printer would do differently.
/// What is chosen here holds for one job; the profile stays as it is.
/// </summary>
public sealed class PrintJobDialog : DialogView
{
    private readonly PrintJobRequest _request;
    private readonly PrintJobDefaults _defaults;
    private readonly PrinterMediaSize? _pages;
    private readonly PaperUnit _unit;

    // Session: kept, the dialog is modal and cancels it when it closes.
    private readonly LatestOperation _asking = new();

    private PrinterCapabilities _capabilities = PrinterCapabilities.Unknown;

    public PrintJobDialog( PrintJobRequest request )
    {
        _request = request;
        _defaults = PrintJobDefaults.Read( request.Report.Profile );
        _pages = request.PageSize;
        _unit = PaperUnits.Parse( PrintProfiles.Value( request.Report.Profile, "unit" ).Text ) ?? PaperUnit.Millimeter;
        Classes.Add( StudioClasses.PrintJobDialog );
        CanResize = true;
        Title = PrintSetupText.PrintCommandDocument;

        Printers = Forms.Register( "PrintJobPrinter", new ComboBox
        {
            ItemsSource = request.Installed,
            SelectedItem = request.Installed.FirstOrDefault(),
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        Copies = Forms.Register( "PrintJobCopies", new NumericUpDown
        {
            Minimum = PrintJobDefaults.CopyLimits.Least,
            Maximum = PrintJobDefaults.CopyLimits.Most,
            Value = _defaults.Copies,
            Increment = 1,
            FormatString = "0"
        } );
        Sides = Forms.ChoiceField( "PrintJobSides", SideOptions( bothSides: true ), _defaults.Sides, PrintSetupText.PrintJobSides );
        Paper = Forms.ChoiceField( "PrintJobPaper", PaperOptions(), null, PrintSetupText.PrintJobPaper );
        Scaling = Forms.ChoiceField( "PrintJobScaling",
            [ new( false, PrintSetupText.PrintChoiceActualSize ), new( true, PrintSetupText.PrintJobFitPaper ) ],
            current: false,
            PrintSetupText.PrintJobScaling );
        Notes = Forms.Register( "PrintJobNotes", WrappedText( "" ) );
        Print = Forms.PrimaryButton( PrintSetupText.PrintJobPrint, () => new PrintJobChoice( Job() ) );
        Export = Forms.ActionButton( "PrintJobExport", PrintSetupText.PrintCommandExportPdf, () => Close( new PrintJobChoice( null ) ) );

        var offered = !request.Installed.IsEmpty;
        var fields = FormFields( Pair( PrintSetupText.PrintJobPrinter, Printers, PrintSetupText.PrintCommandCopies, Copies ),
            Pair( PrintSetupText.PrintJobPaper, Paper, PrintSetupText.PrintJobScaling, Scaling ),
            Field( PrintSetupText.PrintJobSides, Sides ) );
        fields.IsVisible = offered;
        Print.IsVisible = offered;
        Content = Forms.ScrollingForm(
            [
                DialogTitle( Title ),
                Forms.Register( "PrintJobSummary", WrappedText( offered ? request.Report.Summary : PrintSetupText.PrintJobNoPrinters ) ),
                Notes
            ],
            Print,
            fields,
            Export );

        Printers.SelectionChanged += ( _, _ ) => Events.Start( AskPrinterAsync );
        Paper.SelectionChanged += ( _, _ ) => ShowNotes();
        Scaling.SelectionChanged += ( _, _ ) => ShowNotes();
        Sides.SelectionChanged += ( _, _ ) => ShowNotes();
        ShowNotes();
        Opened += ( _, _ ) => Events.Start( AskPrinterAsync );
    }

    public ComboBox Printers { get; }

    public NumericUpDown Copies { get; }

    /// <summary>One side, or both and the edge the paper turns over, as far as the printer turns it.</summary>
    private ComboBox Sides { get; }

    /// <summary>The papers of the printer, the one of the pages first where the printer takes it only by its size.</summary>
    public ComboBox Paper { get; }

    public ComboBox Scaling { get; }

    /// <summary>What the printer would do differently from the preview, and what the preflight warns of.</summary>
    public TextBlock Notes { get; }

    public Button Print { get; }

    /// <summary>Saves the same output as a PDF instead, which every platform can.</summary>
    public Button Export { get; }

    private Printer? ChosenPrinter => Printers.SelectedItem as Printer;

    private PrinterPaper? ChosenPaper => ( Paper.SelectedItem as DialogOption<PrinterPaper?> )?.Value;

    private PrinterSides ChosenSides => ( Sides.SelectedItem as DialogOption<PrinterSides> )?.Value ?? PrinterSides.OneSided;

    private bool FitsPaper => Scaling.SelectedItem is DialogOption<bool> { Value: true };

    protected override void Dispose( bool disposing )
    {
        _asking.Dispose();
        base.Dispose( disposing );
    }

    private PrintJob Job() => new( ChosenPrinter, _request.Title, ( int ) ( Copies.Value ?? _defaults.Copies ), ChosenSides, ChosenPaper, FitsPaper );

    /// <summary>Asks the chosen printer what it can do and offers that; printing waits for the answer.</summary>
    private Task AskPrinterAsync() => ChosenPrinter is not { } printer
        ? Task.CompletedTask
        : _asking.RunAsync( async work =>
        {
            Print.IsEnabled = false;
            Notes.Text = PrintSetupText.PrintJobAsking;
            var capabilities = await _request.Printers.CapabilitiesAsync( printer, work.Token );
            if ( !work.IsCurrent || IsClosed )
                return;

            _capabilities = capabilities;
            var papers = PaperOptions();
            Paper.ItemsSource = papers;
            Paper.SelectedItem = _pages is { } pages && capabilities.PaperFor( pages ) is { } fitting
                ? papers.FirstOrDefault( option => option.Value == fitting )
                : papers.FirstOrDefault();
            var sides = SideOptions( capabilities.BothSides );
            var asked = ChosenSides;
            Sides.ItemsSource = sides;
            Sides.SelectedItem = sides.FirstOrDefault( option => option.Value == asked ) ?? sides[ 0 ];
            Print.IsEnabled = true;
            ShowNotes();
        } );

    private DialogOption<PrinterPaper?>[] PaperOptions()
    {
        var own = _pages is { } pages && _capabilities.PaperOf( pages ) is { Id: "" } stated ? stated : null;
        var papers = _capabilities.Papers.Select( paper => new DialogOption<PrinterPaper?>( paper, PaperText.Printer( paper, _unit ) ) );
        return
        [
            .. own is null ? papers : papers.Prepend( new( own, ControlsText.Format( PrintSetupText.PrintJobPaperOfPages, PaperText.Size( own.Size, _unit ) ) ) ),
            .. _capabilities.Papers.IsEmpty && own is null ? [ new( null, PrintSetupText.PrintJobPaperOfPrinter ) ] : ( DialogOption<PrinterPaper?>[] ) []
        ];
    }

    private static DialogOption<PrinterSides>[] SideOptions( bool bothSides )
    {
        DialogOption<PrinterSides> one = new( PrinterSides.OneSided, PrintSetupText.PrintJobOneSided );
        return bothSides
            ? [ one, new( PrinterSides.LongEdge, PrintSetupText.PrintJobLongEdge ), new( PrinterSides.ShortEdge, PrintSetupText.PrintJobShortEdge ) ]
            : [ one ];
    }

    private void ShowNotes()
    {
        Notes.Text = string.Join( " ", NotesOf() );
        Notes.IsVisible = Notes.Text.Length > 0;
    }

    private IEnumerable<string> NotesOf()
    {
        if ( _request.Installed.IsEmpty )
        {
            yield break;
        }

        if ( _pages is { } pages && ChosenPaper is { } paper && !FitsPaper && !paper.Holds( pages ) )
        {
            var larger = pages.WidthMicrometers > paper.Size.WidthMicrometers || pages.HeightMicrometers > paper.Size.HeightMicrometers;
            yield return ControlsText.Format( larger ? PrintSetupText.PrintJobPaperTooSmall : PrintSetupText.PrintJobPaperLarger, PaperText.Size( pages, _unit ) );
        }

        // The profile states the edge its preview checks the pages against, so only a printer that leaves more says something new.
        var counted = PaperUnits.ToMicrometers( PrintProfiles.Value( _request.Report.Profile, "hardMargin" ).Number, PaperUnit.Millimeter );
        if ( _capabilities.UnprintableEdge is { } edge && edge > counted )
        {
            yield return ControlsText.Format( PrintSetupText.PrintJobEdge,
                PaperUnits.FromMicrometers( edge, _unit ),
                PaperUnits.FromMicrometers( counted, _unit ),
                PaperUnits.Symbol( _unit ) );
        }

        if ( _defaults.Sides != PrinterSides.OneSided && !_capabilities.BothSides )
        {
            yield return PrintSetupText.PrintJobNeedsHand;
        }

        if ( _request.Report.Warnings is > 0 and var warnings )
        {
            yield return ControlsText.Format( PrintSetupText.PrintOutputWarnings, warnings );
        }
    }
}

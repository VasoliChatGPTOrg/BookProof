using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.PrintSetup;

/// <summary>The words for what a print cannot do as stated; the preview and the preflight say the same.</summary>
public static class PrintProblemText
{
    private const decimal MicrometersPerMillimetre = 1000, Percent = 100;

    /// <summary>The percentage of a page scaled to its sheet: two decimals tell a page scaled by a hair from one at its own size.</summary>
    private const string ScaleFormat = "0.##";

    public static string Of( PrintGuideProblem problem ) => problem switch
    {
        PrintGuideProblem.TextAreaIsEmpty => PrintSetupText.PrintPreviewNoTextArea,
        PrintGuideProblem.PrintableAreaIsEmpty => PrintSetupText.PrintPreviewNoPrintableArea,
        PrintGuideProblem.TextAreaOutsideTrim => PrintSetupText.PrintPreviewTextOutsideTrim,
        PrintGuideProblem.TextAreaInPrinterMargin => PrintSetupText.PrintPreviewTextInPrinterMargin,
        _ => PrintSetupText.PrintPreviewPageOutsidePrintable
    };

    /// <summary>
    /// What a problem of the sheets of a print means. Pages that do not fit say what they need and what the sheet offers
    /// (#591), so the remedy can be read from the numbers instead of guessed.
    /// </summary>
    public static string Of( PrintImpositionProblem problem, PrintArtifacts print ) => Of( problem, print, PrintSetupText.PrintPreviewPagesDoNotFitSheet );

    /// <summary>Every problem of the sheets of a print, as the sheet view and a refused export say them.</summary>
    public static string Of( PrintArtifacts print ) => string.Join( " ", print.Sheets.Problems.Select( problem => Of( problem, print ) ) );

    /// <summary>
    /// The problems of the sheets as a note beside the pages, which are not what is looked at there (#591): the numbers
    /// stay, the remedies are left to the sheet view.
    /// </summary>
    public static string SheetNote( PrintArtifacts print ) =>
        string.Join( " ", print.Sheets.Problems.Select( problem => Of( problem, print, PrintSetupText.PrintPreviewSheetsDoNotFit ) ) );

    /// <summary>
    /// What the sheets add to the pages of a print or change about them, which is no problem but is never left unsaid (#419:
    /// "no undocumented scaling", "blank padding", "signature remainders"): the scale of pages set to fit the sheet, the
    /// positions that hold no page, and how much of its count a short last signature holds. Sheets with a problem are not
    /// printed, so nothing is said of them.
    /// </summary>
    public static IEnumerable<string> SheetFacts( PrintArtifacts print )
    {
        var sheets = print.Sheets;
        if ( !sheets.Problems.IsEmpty )
        {
            yield break;
        }

        if ( !sheets.Scale.IsActualSize )
        {
            yield return ControlsText.Format( PrintSetupText.PrintSheetScaled, ( sheets.Scale.Factor * Percent ).ToString( ScaleFormat, CultureInfo.CurrentCulture ) );
        }

        if ( sheets.BlankPages is var blanks and > 0 )
        {
            yield return ControlsText.Format( PrintSetupText.PrintSheetBlankPages, blanks );
        }

        if ( sheets.SignatureRemainder( print.PageCount ) is { } remainder )
        {
            yield return ControlsText.Format( PrintSetupText.PrintSheetSignatureRemainder, remainder, sheets.Settings.SignaturePages );
        }
    }

    private static string Of( PrintImpositionProblem problem, PrintArtifacts print, string doesNotFit )
    {
        var settings = print.Sheets.Settings;
        var fit = PrintSheetFit.Of( settings, print.PageWidthMicrometers, print.PageHeightMicrometers );
        var ( offsetX, offsetY ) = settings.Offsets.Largest;
        return problem switch
        {
            PrintImpositionProblem.FoldedSheetsNeedBothSides => PrintSetupText.PrintPreviewFoldedNeedBothSides,

            // Issue #597 (warnings/hardware limits): a signature whole sheets cannot make, and offsets that reach the printer margin, with their numbers.
            PrintImpositionProblem.SignatureIsNotWholeSheets => ControlsText.Format( PrintSetupText.PrintPreviewSignatureNotWholeSheets, settings.SignaturePages ),
            PrintImpositionProblem.OffsetsLeavePrintableArea => ControlsText.Format( PrintSetupText.PrintPreviewOffsetsLeavePrintableArea,
                Millimetres( fit.NeededWidth + 2 * offsetX ),
                Millimetres( fit.NeededHeight + 2 * offsetY ),
                Millimetres( fit.PrintableWidth ),
                Millimetres( fit.PrintableHeight ) ),

            // Issue #419: pages set to fit the sheet have no size of their own to compare with it; the sheet has no room for any.
            PrintImpositionProblem.PagesDoNotFitSheet when settings.Scaling == PrintSheetScaling.Fit => PrintSetupText.PrintPreviewNoRoomOnSheet,
            _ => ControlsText.Format( doesNotFit, Millimetres( fit.NeededWidth ), Millimetres( fit.NeededHeight ), Millimetres( fit.PrintableWidth ), Millimetres( fit.PrintableHeight ) )
        };
    }

    /// <summary>A length in whole millimetres; half a millimetre is too little to decide a choice of sheet.</summary>
    private static decimal Millimetres( long micrometers ) => Math.Round( micrometers / MicrometersPerMillimetre, MidpointRounding.AwayFromZero );
}

/// <summary>How much a preflight item matters: it is only said, it deserves a look, or the output cannot be written with it.</summary>
public enum PrintPreflightSeverity
{
    Note, Warning, Blocking
}

/// <summary>What the preflight dialog was closed with (#596): nothing to save, the report, or the diagnostics.</summary>
public enum PrintPreflightAction
{
    Close, SaveReport, SaveDiagnostics
}

/// <summary>The answer of the preflight dialog: what to save and whether the diagnostics include the book's text, which they leave out unless the user asks.</summary>
public sealed record PrintPreflightChoice( PrintPreflightAction Action, bool IncludesBookText = false );

public sealed record PrintPreflightItem( PrintPreflightSeverity Severity, string Message )
{
    public string Line => ControlsText.Format( Severity switch
    {
        PrintPreflightSeverity.Blocking => PrintSetupText.PrintPreflightBlocking,
        PrintPreflightSeverity.Warning => PrintSetupText.PrintPreflightWarning,
        _ => PrintSetupText.PrintPreflightNote
    },
        Message );
}

/// <summary>
/// The preflight of one print (#461, #418, #596): what the output of a surface holds and everything that could not be
/// printed as the book and the profile state it. Beside the findings of the layout it states what the written PDF
/// actually holds, read back from its bytes (<see cref="PrintPdfInspection"/>): its page boxes against the size and bleed
/// of the profile, its fonts, the resolution of its images, its tagged structure and the conformance it claims, a claim
/// the file contradicts blocking the output. The report reads the print; it changes neither the print nor the book.
/// </summary>
public sealed record PrintPreflightReport( PrintArtifacts Print, PrintProfile Profile, PrintPreviewSurface Surface, ImmutableArray<PrintPreflightItem> Items )
{
    /// <summary>An odd and an even page: every other page repeats the margins of one of them.</summary>
    private const int OddAndEvenPage = 2;

    /// <summary>What the written PDF of the surface holds; null where there is none or it cannot be read back.</summary>
    public PrintPdfInspection? Inspection { get; private init; }

    /// <summary>The statements about the written PDF, which the items include.</summary>
    public ImmutableArray<PrintPdfCheck> Checks { get; private init; } = [];

    /// <summary>The PDF the output of this surface writes: the pages of the book, or the sides of its sheets.</summary>
    public ImmutableArray<byte> Pdf => Print.Pdf( Surface );

    /// <summary>The count of PDF pages the output writes.</summary>
    public int OutputPages => Surface == PrintPreviewSurface.Sheets ? Print.Sheets.Sides.Length : Print.PageCount;

    public bool CanWrite => Items.All( item => item.Severity != PrintPreflightSeverity.Blocking );

    /// <summary>The reasons the output cannot be written, in one text; empty when it can.</summary>
    public string Blocking => string.Join( " ", Items.Where( item => item.Severity == PrintPreflightSeverity.Blocking ).Select( item => item.Message ) );

    public int Warnings => Items.Count( item => item.Severity == PrintPreflightSeverity.Warning );

    public string Summary => ControlsText.Format( PrintSetupText.PrintPreflightSummary, Profile.Name, Print.PageCount, Print.Sheets.SheetCount, Print.Sheets.Sides.Length );

    public string Output => Surface == PrintPreviewSurface.Sheets ? PrintSetupText.PrintPreflightOutputSheets : PrintSetupText.PrintPreflightOutputPages;

    /// <summary>The items as the report lists them; a print without any says so.</summary>
    public IEnumerable<string> Lines => Items.IsEmpty ? [ PrintSetupText.PrintPreflightClean ] : Items.Select( item => item.Line );

    public string ToText() => string.Join( Environment.NewLine, [ PrintSetupText.PrintPreflightTitle, Summary, Output, "", .. Lines, "" ] );

    /// <summary>
    /// The diagnostics of this print as a ZIP file (#596): without the book's text unless the user includes it, with the
    /// stages <c>debugStages</c> kept and as much detail as <c>verbose</c> asks.
    /// </summary>
    public byte[] Diagnostics( bool includesBookText ) => PrintDiagnostics.Write( new( Profile,
        Surface.ToString(),
        Print.PageCount,
        Print.Sheets.SheetCount,
        Inspection,
        Checks,
        Print.FindingRecords,
        Print.Stages,
        ToText() ),
        includesBookText );

    public static PrintPreflightReport Create( PrintArtifacts print, PrintProfile profile, PrintPreviewSurface surface )
    {
        List<PrintPreflightItem> items = [];
        if ( print.PageCount == 0 )
        {
            items.Add( new( PrintPreflightSeverity.Blocking, PrintSetupText.PrintPreviewNoPages ) );
        }

        // Sheets that cannot be imposed stop the output of sheets; the pages of the book can still be written.
        var sheetSeverity = surface == PrintPreviewSurface.Sheets ? PrintPreflightSeverity.Blocking : PrintPreflightSeverity.Note;
        items.AddRange( print.Sheets.Problems.Select( problem => new PrintPreflightItem( sheetSeverity, PrintProblemText.Of( problem, print ) ) ) );
        if ( surface == PrintPreviewSurface.Sheets )
        {
            items.AddRange( PrintProblemText.SheetFacts( print ).Select( fact => new PrintPreflightItem( PrintPreflightSeverity.Note, fact ) ) );
        }

        items.AddRange( MarginProblems( print, profile, surface ).Select( problem => new PrintPreflightItem( PrintPreflightSeverity.Warning, PrintProblemText.Of( problem ) ) ) );

        items.AddRange( print.Findings.Select( finding => new PrintPreflightItem( PrintPreflightSeverity.Warning, finding ) ) );
        if ( print.PreparationChanges is { IsEmpty: false } changes )
        {
            items.Add( new( PrintPreflightSeverity.Note, PreparationNote( changes ) ) );
        }

        // The settings that are not applied are findings above; the stated ones that are, are named once (#596).
        if ( PrintPdfSettings.StatedAndApplied( profile ) is { IsEmpty: false } applied )
        {
            items.Add( new( PrintPreflightSeverity.Note, ErrorText.Format( PrintSetupText.PrintPdfSettingsApplied, string.Join( ", ", applied ) ) ) );
        }

        var ( inspection, checks ) = Inspect( print, profile, surface );
        if ( print.Pdf( surface ).IsDefaultOrEmpty && items.All( item => item.Severity != PrintPreflightSeverity.Blocking ) )
        {
            items.Add( new( PrintPreflightSeverity.Blocking, PrintModelText.ThePrintHasNothingToWrite ) );
        }

        items.AddRange( checks.Select( check => new PrintPreflightItem( check.Severity switch
        {
            PrintPdfCheckSeverity.Contradiction or PrintPdfCheckSeverity.Unreadable => PrintPreflightSeverity.Blocking,
            PrintPdfCheckSeverity.Warning => PrintPreflightSeverity.Warning,
            _ => PrintPreflightSeverity.Note
        }, check.Message ) ) );
        return new( print, profile, surface, [ .. items ] )
        {
            Inspection = inspection,
            Checks = checks
        };
    }

    /// <summary>How many blocks of the book preparing the print changed, in all and by kind (#427), without their text, which a saved report does not hold.</summary>
    private static string PreparationNote( ImmutableArray<PrintPreparationChange> changes )
    {
        return ControlsText.Format( PrintSetupText.PrintPreflightChanges, changes.Length, Count( PrintPreparationChangeKind.Text ), Count( PrintPreparationChangeKind.Structure ), Count( PrintPreparationChangeKind.Style ) );

        int Count( PrintPreparationChangeKind kind ) => changes.Count( change => change.Kind == kind );
    }

    /// <summary>
    /// What the margins make impossible on the odd or the even pages, which the binding gutter and the odd/even shift set
    /// apart (#416: "recto/verso parity"). The edge a printer cannot print concerns pages printed on paper of their own size;
    /// on a sheet the page stands inside the printable area or the sheet has a problem of its own.
    /// </summary>
    private static IEnumerable<PrintGuideProblem> MarginProblems( PrintArtifacts print, PrintProfile profile, PrintPreviewSurface surface ) =>
        Enumerable.Range( 0, Math.Min( print.PageCount, OddAndEvenPage ) )
            .SelectMany( page => PrintPreviewGuides.ForPage( print, profile, page ).Problems )
            .Where( problem => surface == PrintPreviewSurface.Pages || problem != PrintGuideProblem.TextAreaInPrinterMargin )
            .Distinct();

    /// <summary>
    /// What the written PDF of the surface holds, against the paper the print was asked for and the bleed of the profile, or
    /// the size of its sheets; a PDF that cannot be read back is said instead.
    /// </summary>
    private static ( PrintPdfInspection? Inspection, ImmutableArray<PrintPdfCheck> Checks ) Inspect( PrintArtifacts print, PrintProfile profile, PrintPreviewSurface surface )
    {
        var pdf = print.Pdf( surface );
        if ( pdf.IsDefaultOrEmpty )
            return ( null, [] );

        var trim = print.Paper ?? PrintPageSizes.Trim( profile );
        var expected = surface == PrintPreviewSurface.Sheets
            ? new PrintPdfExpectation( print.Sheets.Settings.SheetWidthMicrometers, print.Sheets.Settings.SheetHeightMicrometers, 0 )
            : new PrintPdfExpectation( trim.WidthMicrometers, trim.HeightMicrometers, PrintImpositionSettings.Read( profile ).BleedMicrometers );
        try
        {
            var inspection = PrintPdfInspection.Read( pdf.AsSpan() );
            return ( inspection, PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( profile ), expected ) );
        }
        catch ( InvalidDataException )
        {
            return ( null, [ new( PrintPdfCheckSeverity.Unreadable, PrintModelText.ThePrintPdfCannotBeReadBack ) ] );
        }
    }
}

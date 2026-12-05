namespace Vipl.BookProof.App.Print;

/// <summary>The words for what a print cannot do as stated; the preview and the preflight say the same.</summary>
internal static class PrintProblemText
{
    internal static string Of( PrintGuideProblem problem ) => problem switch
    {
        PrintGuideProblem.TextAreaIsEmpty => UiText.PrintPreviewNoTextArea,
        PrintGuideProblem.PrintableAreaIsEmpty => UiText.PrintPreviewNoPrintableArea,
        _ => UiText.PrintPreviewPageOutsidePrintable
    };

    internal static string Of( PrintImpositionProblem problem ) => problem switch
    {
        PrintImpositionProblem.FoldedSheetsNeedBothSides => UiText.PrintPreviewFoldedNeedBothSides,
        _ => UiText.PrintPreviewPagesDoNotFitSheet
    };

    internal static string Of( PrintImpositionPlan sheets ) => string.Join( " ", sheets.Problems.Select( Of ) );
}

/// <summary>How much a preflight item matters: it is only said, it deserves a look, or the output cannot be written with it.</summary>
internal enum PrintPreflightSeverity
{
    Note, Warning, Blocking
}

internal sealed record PrintPreflightItem( PrintPreflightSeverity Severity, string Message )
{
    internal string Line => UiText.Format( Severity switch
    {
        PrintPreflightSeverity.Blocking => UiText.PrintPreflightBlocking,
        PrintPreflightSeverity.Warning => UiText.PrintPreflightWarning,
        _ => UiText.PrintPreflightNote
    },
        Message );
}

/// <summary>
/// The preflight of one print (#461, #418): what the output of a surface holds and everything that could not be printed
/// as the book and the profile state it. The report reads the print; it changes neither the print nor the book.
/// </summary>
internal sealed record PrintPreflightReport( PrintArtifacts Print, string Profile, PrintPreviewSurface Surface, ImmutableArray<PrintPreflightItem> Items )
{
    /// <summary>The PDF the output of this surface writes: the pages of the book, or the sides of its sheets.</summary>
    internal ImmutableArray<byte> Pdf => Print.Pdf( Surface );

    /// <summary>The count of PDF pages the output writes.</summary>
    internal int OutputPages => Surface == PrintPreviewSurface.Sheets ? Print.Sheets.Sides.Length : Print.PageCount;

    internal bool CanWrite => Items.All( item => item.Severity != PrintPreflightSeverity.Blocking );

    /// <summary>The reasons the output cannot be written, in one text; empty when it can.</summary>
    internal string Blocking => string.Join( " ", Items.Where( item => item.Severity == PrintPreflightSeverity.Blocking ).Select( item => item.Message ) );

    internal int Warnings => Items.Count( item => item.Severity == PrintPreflightSeverity.Warning );

    internal string Summary => UiText.Format( UiText.PrintPreflightSummary, Profile, Print.PageCount, Print.Sheets.SheetCount, Print.Sheets.Sides.Length );

    internal string Output => Surface == PrintPreviewSurface.Sheets ? UiText.PrintPreflightOutputSheets : UiText.PrintPreflightOutputPages;

    /// <summary>The items as the report lists them; a print without any says so.</summary>
    internal IEnumerable<string> Lines => Items.IsEmpty ? [ UiText.PrintPreflightClean ] : Items.Select( item => item.Line );

    internal string ToText() => string.Join( Environment.NewLine, [ UiText.PrintPreflightTitle, Summary, Output, "", .. Lines, "" ] );

    internal static PrintPreflightReport Create( PrintArtifacts print, PrintProfile profile, PrintPreviewSurface surface )
    {
        List<PrintPreflightItem> items = [];
        if ( print.PageCount == 0 )
        {
            items.Add( new( PrintPreflightSeverity.Blocking, UiText.PrintPreviewNoPages ) );
        }

        // Sheets that cannot be imposed stop the output of sheets; the pages of the book can still be written.
        var sheetSeverity = surface == PrintPreviewSurface.Sheets ? PrintPreflightSeverity.Blocking : PrintPreflightSeverity.Note;
        items.AddRange( print.Sheets.Problems.Select( problem => new PrintPreflightItem( sheetSeverity, PrintProblemText.Of( problem ) ) ) );
        if ( print.PageCount > 0 )
        {
            items.AddRange( PrintPreviewGuides.ForPage( profile, 0, print.PageWidthMicrometers, print.PageHeightMicrometers ).Problems
                .Select( problem => new PrintPreflightItem( PrintPreflightSeverity.Warning, PrintProblemText.Of( problem ) ) ) );
        }

        items.AddRange( print.Findings.Select( finding => new PrintPreflightItem( PrintPreflightSeverity.Warning, finding ) ) );
        return new( print, profile.Name, surface, [ .. items ] );
    }
}

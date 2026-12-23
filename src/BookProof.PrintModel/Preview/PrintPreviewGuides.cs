namespace Vipl.BookProof.PrintModel;

/// <summary>A rectangle on a page or a sheet, in micrometres from the top-left corner.</summary>
public readonly record struct PrintBox( long Left, long Top, long Width, long Height )
{
    private long Right => Left + Width;

    private long Bottom => Top + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>The box with each edge moved inwards by its own length; a negative length moves the edge outwards.</summary>
    public PrintBox Inset( long left, long top, long right, long bottom ) => new( Left + left, Top + top, Width - left - right, Height - top - bottom );

    /// <summary>The box as it lies after a half turn of the area of the given size it stands on.</summary>
    public PrintBox Turned( long areaWidth, long areaHeight ) => new( areaWidth - Right, areaHeight - Bottom, Width, Height );

    /// <summary>The box moved right and down by the given lengths; negative lengths move it left and up.</summary>
    public PrintBox Moved( long right, long down ) => this with
    {
        Left = Left + right,
        Top = Top + down
    };

    public bool Contains( PrintBox other ) => other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;
}

/// <summary>Why the guides of a page or a side show a layout that cannot be printed as stated.</summary>
public enum PrintGuideProblem
{
    /// <summary>The margins leave no area for the text.</summary>
    TextAreaIsEmpty,

    /// <summary>A page with its bleed reaches outside the printable area of the sheet.</summary>
    PageOutsidePrintableArea,

    /// <summary>The hard margins leave no printable area on the sheet.</summary>
    PrintableAreaIsEmpty,

    /// <summary>The odd/even shift moves the text area past an edge of the trim.</summary>
    TextAreaOutsideTrim,

    /// <summary>
    /// The text area stands closer to an edge of the page than the printer can print (#416: "printer hard margins"), so pages
    /// printed on paper of their own size lose text there. A PDF, or a larger sheet, keeps it.
    /// </summary>
    TextAreaInPrinterMargin
}

/// <summary>
/// The guides of one page (#446), each a separate box: the trim (the page itself), the bleed around it and the text area
/// inside its margins. The text area is the one the print laid the page out with (#591: "actual rendered CSS page-margin
/// guides rather than profile-only approximations"), or that of the profile's margins where there is no print of the page.
/// </summary>
public sealed record PrintPageGuides( PrintBox Trim, PrintBox Bleed, PrintBox Text, ImmutableArray<PrintGuideProblem> Problems );

/// <summary>A page as it stands on a side of a sheet: its position in the book, or null for a blank, its trim and its bleed.</summary>
public sealed record PrintPlacedPage( int? Page, PrintBox Trim, PrintBox Bleed );

/// <summary>
/// The guides of one side of a sheet (#446), each a separate box: the media (the sheet), the area a printer can print
/// inside its hard margins, and the trim and bleed of every page on the side as the side is printed, turned where the
/// plan turns it and moved by the printer offset of the side (#597).
/// </summary>
public sealed record PrintSheetGuides( PrintBox Media, PrintBox Printable, ImmutableArray<PrintPlacedPage> Pages, ImmutableArray<PrintGuideProblem> Problems );

/// <summary>Works out the guides the print preview draws from the profile and the plan of the sheets; it reads and never clamps.</summary>
public static class PrintPreviewGuides
{
    /// <summary>The guides of a page of a print, which has its binding edge from the profile or from its book (#618).</summary>
    /// <param name="print">The print the page belongs to.</param>
    /// <param name="profile">The profile the print was made with.</param>
    /// <param name="pageIndex">The zero-based page.</param>
    public static PrintPageGuides ForPage( PrintArtifacts print, PrintProfile profile, int pageIndex )
    {
        ArgumentNullException.ThrowIfNull( print );
        var stated = ForPage( PrintMargins.Bound( profile, print.Sheets.Settings.BoundRight ), pageIndex, print.PageWidthMicrometers, print.PageHeightMicrometers );
        if ( pageIndex < 0 || pageIndex >= print.TextAreas.Length )
            return stated;
        var text = print.TextAreas[ pageIndex ];
        var margins = new PrintPageMargins( text.Top, stated.Trim.Width - text.Left - text.Width, stated.Trim.Height - text.Top - text.Height, text.Left );
        return stated with
        {
            Text = text,
            Problems = Problems( text, stated.Problems.Contains( PrintGuideProblem.TextAreaOutsideTrim ), margins, PrintImpositionSettings.Read( profile ).HardMarginMicrometers )
        };
    }

    /// <param name="profile">The print profile.</param>
    /// <param name="pageIndex">The zero-based page; the first page and every second one after it take the odd margins.</param>
    /// <param name="pageWidthMicrometers">The width of the page in the layout.</param>
    /// <param name="pageHeightMicrometers">The height of the page in the layout.</param>
    public static PrintPageGuides ForPage( PrintProfile profile, int pageIndex, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( profile );
        var preset = ( PrintMargins.Preset( profile ) ?? PrintMargins.Default ).On( pageWidthMicrometers, pageHeightMicrometers );
        var margins = PrintMargins.ForPage( preset, profile, pageIndex % 2 == 0 );
        var sheet = PrintImpositionSettings.Read( profile );
        var bleed = sheet.BleedMicrometers;
        var trim = new PrintBox( 0, 0, pageWidthMicrometers, pageHeightMicrometers );
        var text = trim.Inset( margins.Left, margins.Top, margins.Right, margins.Bottom );
        return new( trim,
            trim.Inset( - bleed, - bleed, - bleed, - bleed ),
            text,
            Problems( text, margins.Left < 0 || margins.Right < 0, margins, sheet.HardMarginMicrometers ) );
    }

    private static ImmutableArray<PrintGuideProblem> Problems( PrintBox text, bool outsideTrim, PrintPageMargins margins, long hardMargin )
    {
        var problems = ImmutableArray.CreateBuilder<PrintGuideProblem>();
        if ( text.IsEmpty )
        {
            problems.Add( PrintGuideProblem.TextAreaIsEmpty );
        }

        if ( outsideTrim )
        {
            problems.Add( PrintGuideProblem.TextAreaOutsideTrim );
        }
        else if ( !text.IsEmpty && margins.Narrowest < hardMargin )
        {
            problems.Add( PrintGuideProblem.TextAreaInPrinterMargin );
        }

        return problems.ToImmutable();
    }

    /// <param name="plan">The plan of the sheets.</param>
    /// <param name="side">The zero-based side, in printing order.</param>
    /// <param name="pageWidthMicrometers">The width of a page in the layout.</param>
    /// <param name="pageHeightMicrometers">The height of a page in the layout.</param>
    public static PrintSheetGuides ForSide( PrintImpositionPlan plan, int side, long pageWidthMicrometers, long pageHeightMicrometers )
    {
        ArgumentNullException.ThrowIfNull( plan );
        var shown = plan.Sides[ side ];
        var media = new PrintBox( 0, 0, plan.Settings.SheetWidthMicrometers, plan.Settings.SheetHeightMicrometers );
        var hard = plan.Settings.HardMarginMicrometers;
        var printable = media.Inset( hard, hard, hard, hard );
        var pages = shown.Pages.Select( ( page, position ) => new PrintPlacedPage( page,
            plan.AsPrinted( shown, plan.Trim( shown, position, pageWidthMicrometers, pageHeightMicrometers ) ),
            plan.AsPrinted( shown, plan.Bleed( shown, position, pageWidthMicrometers, pageHeightMicrometers ) ) ) )
            .ToImmutableArray();
        var problems = ImmutableArray.CreateBuilder<PrintGuideProblem>();
        if ( printable.IsEmpty )
        {
            problems.Add( PrintGuideProblem.PrintableAreaIsEmpty );
        }
        else if ( pages.Any( page => !printable.Contains( page.Bleed ) ) )
        {
            problems.Add( PrintGuideProblem.PageOutsidePrintableArea );
        }

        return new( media, printable, pages, problems.ToImmutable() );
    }
}

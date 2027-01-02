using System.Globalization;

namespace Vipl.BookProof.PrintModel;

/// <summary>Which pages of a print its output writes (<c>range</c>, #418).</summary>
public enum PrintOutputPages
{
    All, Current, Selected
}

/// <summary>Pages that follow each other, by their places in the print from 1; without a last one they run to the end of the print.</summary>
public readonly record struct PrintPageSpan( int First, int? Last );

/// <summary>
/// The pages of a print that its output writes (#418; V17 Output, "Output range"): all of them, the one the preview stands on, or
/// the ones <c>rangeCustom</c> names, such as "5-9, 12, 20-". A page is named by its place in the print, as the preview counts it,
/// whatever number its header or footer shows. The pages keep the order of the print and none is written twice. A part of the text
/// that names no pages, or no text at all, is a problem, and nothing is written until it is corrected.
/// Neither setting changes the layout: the output takes its part out of the print that is there.
/// </summary>
/// <param name="Pages">Which pages are written.</param>
/// <param name="Spans">The pages the profile names, as it names them.</param>
/// <param name="Text">What the profile states in <c>rangeCustom</c>.</param>
public sealed record PrintOutputRange( PrintOutputPages Pages, ImmutableArray<PrintPageSpan> Spans, string Text )
{
    public const string PagesKey = "range", SelectionKey = "rangeCustom";

    private const string CurrentChoice = "current-page", SelectionChoice = "selection";

    private const char Hyphen = '-';

    /// <summary>What separates the parts of a selection; a line break does too, so that a pasted list of lines is read.</summary>
    private static readonly char[] Separators = [ ',', ';', '\n', '\r' ];

    /// <summary>The dashes a person or a word processor writes between two page numbers: hyphens, the figure, en and em dash and the minus sign.</summary>
    private static readonly char[] Dashes = [ Hyphen, '\u2010', '\u2011', '\u2012', '\u2013', '\u2014', '\u2212' ];

    public static ImmutableArray<string> SettingKeys { get; } = [ PagesKey, SelectionKey ];

    /// <summary>The range and the settings only the interface shows: another value of one of them lays out nothing anew.</summary>
    private static readonly ImmutableArray<string> KeysNotLaidOut =
    [
        .. SettingKeys,
        .. PrintSettingRegistry.All
            .Where( definition => definition.InterfaceOnly )
            .Select( definition => definition.Key )
    ];

    /// <summary>The whole print, which is what a profile that states nothing writes.</summary>
    public static PrintOutputRange Everything { get; } = new( PrintOutputPages.All, [], "" );

    /// <summary>Why the text of <c>rangeCustom</c> cannot be read, whether or not the output uses it; null where it can.</summary>
    public string? Unreadable { get; private init; }

    /// <summary>Why the pages to write are not known; null where they are.</summary>
    public string? Problem => Pages != PrintOutputPages.Selected ? null : Unreadable ?? ( Spans.IsEmpty ? PrintModelText.PrintRangeEmpty : null );

    public static PrintOutputRange Read( PrintProfile profile )
    {
        var pages = PrintProfiles.Value( profile, PagesKey ).Text switch
        {
            CurrentChoice => PrintOutputPages.Current,
            SelectionChoice => PrintOutputPages.Selected,
            _ => PrintOutputPages.All
        };
        var text = PrintProfiles.Value( profile, SelectionKey ).Text.Trim();
        var spans = ImmutableArray.CreateBuilder<PrintPageSpan>();
        foreach ( var part in text.Split( Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) )
        {
            if ( Span( part ) is not { } span )
            {
                return new( pages, [], text )
                {
                    Unreadable = ErrorText.Format( PrintModelText.PrintRangeNotReadable, part )
                };
            }

            spans.Add( span );
        }

        return new( pages, spans.ToImmutable(), text );
    }

    /// <summary>
    /// The profile without the range and without what only the interface shows, such as the display units (#757), which is all of it that a
    /// print is laid out from: the print stays as it is while a person states which of its pages an output writes, or measures it in inches.
    /// </summary>
    public static PrintProfile Without( PrintProfile profile ) => profile with
    {
        Values = profile.Values.RemoveRange( KeysNotLaidOut ),
        RefusedSettings = profile.RefusedSettings.RemoveRange( KeysNotLaidOut )
    };

    /// <summary>The part of a print the range names on the surface the preview shows, where the preview stands in it.</summary>
    public PrintOutputPart Of( PrintArtifacts print, PrintPreviewView view )
    {
        ArgumentNullException.ThrowIfNull( print );
        view = PrintPreviewPlan.Create( print.PageCount, print.Sheets ).Normalize( view );
        var pages = Pages switch
        {
            PrintOutputPages.Selected => Selected( print.PageCount ),
            PrintOutputPages.Current => Shown( print, view ),
            _ => [ .. Enumerable.Range( 0, print.PageCount ) ]
        };
        var part = view.Surface == PrintPreviewSurface.Sheets ? OnSheets( print.Sheets, pages ) : new( view.Surface, pages, pages, pages, print.PageCount );
        if ( Pages != PrintOutputPages.Selected )
            return part;

        var problem = Problem ?? ( pages.IsEmpty && print.PageCount > 0 ? ErrorText.Format( PrintModelText.PrintRangeOutsidePrint, Text, print.PageCount ) : null );
        var pastEnd = problem is null && Spans.Any( span => span.First > print.PageCount || span.Last > print.PageCount );
        return part with
        {
            Problem = problem,
            PastEnd = pastEnd ? ErrorText.Format( PrintModelText.PrintRangePastEnd, Text, print.PageCount ) : null
        };
    }

    /// <summary>The pages of a print the spans name, by their zero-based places.</summary>
    private ImmutableArray<int> Selected( int pageCount ) =>
        [ .. Enumerable.Range( 0, pageCount ).Where( page => Spans.Any( span => page + 1 >= span.First && ( span.Last is not { } last || page + 1 <= last ) ) ) ];

    /// <summary>The page the preview stands on, or every page of the sheet whose side it shows.</summary>
    private static ImmutableArray<int> Shown( PrintArtifacts print, PrintPreviewView view )
    {
        if ( view.Surface == PrintPreviewSurface.Pages )
            return print.PageCount > 0 ? [ view.Page ] : [];
        var sides = print.Sheets.Sides;
        return sides.IsEmpty ? [] : PagesOf( sides.Where( side => side.Sheet == sides[ view.Side ].Sheet ) );
    }

    /// <summary>The sheets that carry one of the pages. A sheet is printed whole, with both of its sides, so that fronts and backs stay together.</summary>
    private static PrintOutputPart OnSheets( PrintImpositionPlan plan, ImmutableArray<int> pages )
    {
        ImmutableArray<int> sheets = [ .. plan.Sides
            .Where( side => side.Pages.OfType<int>().Any( page => pages.BinarySearch( page ) >= 0 ) )
            .Select( side => side.Sheet )
            .Distinct().Order() ];
        ImmutableArray<int> units = [ .. Enumerable.Range( 0, plan.Sides.Length ).Where( side => sheets.BinarySearch( plan.Sides[ side ].Sheet ) >= 0 ) ];
        return new( PrintPreviewSurface.Sheets, units, sheets, PagesOf( units.Select( side => plan.Sides[ side ] ) ), plan.SheetCount );
    }

    private static ImmutableArray<int> PagesOf( IEnumerable<PrintSheetSide> sides ) => [ .. sides.SelectMany( side => side.Pages ).OfType<int>().Order() ];

    /// <summary>One part of a selection: a page, two with a dash between them, or one with a dash that runs from the first page or to the last one.</summary>
    private static PrintPageSpan? Span( string part )
    {
        var dash = part.IndexOfAny( Dashes );
        if ( dash < 0 )
            return Page( part ) is { } page ? new( page, page ) : null;

        var ( before, after ) = ( part[ .. dash ].Trim(), part[ ( dash + 1 ) .. ].Trim() );
        return ( Page( before ), Page( after ) ) switch
        {
            ( { } first, { } last ) when first <= last => new( first, last ),
            ( { } first, null ) when after.Length == 0 => new( first, null ),
            ( null, { } last ) when before.Length == 0 => new( 1, last ),
            _ => null
        };
    }

    private static int? Page( string text ) => int.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var page ) && page > 0 ? page : null;

    /// <summary>Two ranges are the same when they were read from the same settings.</summary>
    public bool Equals( PrintOutputRange? other ) => other is not null && Pages == other.Pages && Text == other.Text;

    public override int GetHashCode() => HashCode.Combine( Pages, Text );
}

/// <summary>
/// The part of a print one output writes (#418): the units of its surface, which are pages of the book or sides of sheets, by their
/// zero-based places in the order of the print.
/// </summary>
/// <param name="Surface">Whether the units are pages or sides of sheets.</param>
/// <param name="Units">The units that are written.</param>
/// <param name="Named">The pages, or the sheets those sides belong to, by which a person knows the part.</param>
/// <param name="PrintedPages">The pages of the book that stand on the units.</param>
/// <param name="Count">How many pages, or sheets, the whole print has.</param>
public sealed record PrintOutputPart( PrintPreviewSurface Surface, ImmutableArray<int> Units, ImmutableArray<int> Named, ImmutableArray<int> PrintedPages, int Count )
{
    /// <summary>The most runs of pages a description lists; the ones between the first and the last are left out beyond it.</summary>
    private const int ListedRuns = 8;

    /// <summary>Why nothing can be written; null where the part is known and holds at least one unit.</summary>
    public string? Problem { get; init; }

    /// <summary>That the range names pages after the last one, which are not there to be written; null where it names none.</summary>
    public string? PastEnd { get; init; }

    /// <summary>Whether the part is the whole print, whose PDF is written as it is.</summary>
    public bool Whole => Named.Length == Count;

    /// <summary>The whole print on a surface.</summary>
    public static PrintOutputPart All( PrintArtifacts print, PrintPreviewSurface surface ) => PrintOutputRange.Everything.Of( print, PrintPreviewView.Default with
    {
        Surface = surface
    } );

    /// <summary>Whether a page of the book, by its zero-based place, stands on one of the units.</summary>
    public bool Prints( int page ) => PrintedPages.BinarySearch( page ) >= 0;

    /// <summary>The numbers of the pages, or sheets, from 1 with each run of them as one range, such as "5–9, 12".</summary>
    public string Numbers
    {
        get
        {
            List<( int First, int Last )> runs = [];
            foreach ( var number in Named.Select( place => place + 1 ) )
            {
                if ( runs.Count > 0 && runs[ ^ 1 ].Last == number - 1 )
                {
                    runs[ ^ 1 ] = ( runs[ ^ 1 ].First, number );
                }
                else
                {
                    runs.Add( ( number, number ) );
                }
            }

            var texts = runs.Select( run => run.First == run.Last ? Number( run.First ) : $"{Number( run.First )}\u2013{Number( run.Last )}" ).ToList();
            return string.Join( ", ", texts.Count <= ListedRuns ? texts : [ .. texts.Take( ListedRuns - 1 ), "…", texts[ ^ 1 ] ] );

            static string Number( int number ) => number.ToString( CultureInfo.CurrentCulture );
        }
    }
}

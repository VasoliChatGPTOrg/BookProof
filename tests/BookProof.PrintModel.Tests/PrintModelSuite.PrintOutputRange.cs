using System.Globalization;
using Xunit;

namespace Vipl.BookProof.PrintModel.Tests;

// The pages an output writes (#418; approved V17, Print Output › Output range: Pages, Custom page range).
public sealed partial class PrintModelSuite
{
    /// <summary>The range of a profile that has the output write the pages it names.</summary>
    private static PrintOutputRange SelectedPages( string pages ) => PrintOutputRange.Read( PrintProfileStating( ( "range", "selection" ), ( "rangeCustom", pages ) ) );

    private static PrintArtifacts PrintOfPages( int pages, params ( string Key, object Value )[] settings ) => new( [], [], pages, 420, 595, PrintPlan( pages, settings ), [], [] );

    // #675, #591. A preview can reconstruct page metadata while retaining the original PDF buffers.
    [ Fact ]
    public void ComparesPrintMetadataInPageOrder()
    {
        var print = PrintOfPages( 2 ) with
        {
            PagesPdf = [ 1 ],
            PageTexts = [ "first", "second" ],
            PageSources = [ [ new( "chapter.xhtml", "intro" ) ], default ]
        };
        var copy = print with
        {
            PageTexts = [ "first", "second" ],
            PageSources = [ [ new( "chapter.xhtml", "intro" ) ], default ]
        };

        Assert.Equal( print, copy );
        Assert.Equal( print.GetHashCode(), copy.GetHashCode() );
        Assert.NotEqual( print, copy with
        {
            PageSources = [ default, copy.PageSources[ 0 ] ]
        } );
        Assert.NotEqual( print, copy with
        {
            PageTexts = [ "second", "first" ]
        } );
        Assert.NotEqual( print, copy with
        {
            PagesPdf = [ 1 ]
        } );
    }

    // #675. Empty profile text selects the shared map without running labels.
    [ Fact ]
    public void BlankPageMapUsesEmptyMap() => Assert.Same( PrintPageMap.Empty, PrintPageMap.Parse( "  \n\t" ) );

    /// <summary>A part as its units, its named pages or sheets and the pages it prints, all from 1.</summary>
    private static string PartOf( PrintOutputPart part )
    {
        return $"{Listed( part.Units )} | {Listed( part.Named )} of {part.Count.ToString( CultureInfo.InvariantCulture )} | {Listed( part.PrintedPages )}";

        static string Listed( ImmutableArray<int> places ) => string.Join( " ", places.Select( place => ( place + 1 ).ToString( CultureInfo.InvariantCulture ) ) );
    }

    public static TheoryData<string, string> PageRanges =>
    [
        ( "5-9, 12", "5–9, 12" ),
        ( "7", "7" ),
        ( " 3 \u2013 5 ; 1 ", "1, 3–5" ),
        ( "18-", "18–20" ),
        ( "\u22124", "1–4" ),
        ( "2\n4\r\n6", "2, 4, 6" ),
        ( "5-8, 4\u20146, 7,", "4–8" ),
        ( "3\u20113", "3" ),
        ( "1-20", "1–20" ),
        ( "1,3,5,7,9,11,13,15,17,19", "1, 3, 5, 7, 9, 11, 13, …, 19" )
    ];

    // Issue #418 ("print ranges"; V17 rangeCustom, "Custom page range"): pages are named by numbers and ranges, with the separators
    // and the dashes a person or a word processor writes. They keep the order of the print, and none is written twice.
    [ Theory( DisplayName = "A custom page range names pages by numbers and ranges, in the order of the print and each once" ) ]
    [ MemberData( nameof( PageRanges ) ) ]
    public void NamesPages( string range, string numbers )
    {
        var part = SelectedPages( range ).Of( PrintOfPages( 20 ), PrintPreviewView.Default );
        Assert.Equal( ( numbers, null, null ), ( part.Numbers, part.Problem, part.PastEnd ) );
        Assert.Equal( part.Units, part.PrintedPages );
        Assert.Equal( numbers == "1–20", part.Whole );
    }

    public static TheoryData<string, string> UnreadableRanges =>
    [
        .. new[]
        {
            "all", "0", "9-5", "-", "1-2-3", "5\u20139 12", "1.5", "99999999999"
        }.Select( invalid => ( invalid, invalid ) ),
        ( "5, x, 9", "x" )
    ];

    // Issue #418 ("print ranges") and #443 (errors at the field): a text that does not name pages is never guessed at or read in
    // part. The first part of it that cannot be read is named, and nothing is written.
    [ Theory( DisplayName = "A custom page range that names no pages writes nothing and names the part that cannot be read" ) ]
    [ MemberData( nameof( UnreadableRanges ) ) ]
    public void RefusesUnreadablePages( string range, string unread )
    {
        var part = SelectedPages( range ).Of( PrintOfPages( 20 ), PrintPreviewView.Default );
        Assert.Equal( ErrorText.Format( PrintModelText.PrintRangeNotReadable, unread ), part.Problem );
        Assert.Empty( part.Units );
    }

    // Issue #418 ("print ranges"): pages beyond the last one are said, not dropped in silence, and a range without any page of the
    // print, or a selection that names none, writes nothing. The text of a selection is not used while the output writes all pages.
    [ Fact( DisplayName = "An output writes all pages, the page shown or the pages named, and says what a range names beyond the print" ) ]
    public void TakesPartOfPrint()
    {
        var print = PrintOfPages( 12 );
        var onFifth = PrintPreviewPlan.Create( print.PageCount, print.Sheets ).Go( PrintPreviewView.Default, 4 );
        Assert.Equal( "1 2 3 4 5 6 7 8 9 10 11 12 | 1 2 3 4 5 6 7 8 9 10 11 12 of 12 | 1 2 3 4 5 6 7 8 9 10 11 12", PartOf( PrintOutputRange.Read( PrintProfileStating( ( "rangeCustom", "3" ) ) ).Of( print, onFifth ) ) );
        Assert.Equal( "5 | 5 of 12 | 5", PartOf( PrintOutputRange.Read( PrintProfileStating( ( "range", "current-page" ) ) ).Of( print, onFifth ) ) );

        var past = SelectedPages( "11-15" ).Of( print, onFifth );
        Assert.Equal( "11 12 | 11 12 of 12 | 11 12", PartOf( past ) );
        Assert.Equal( ( null, ErrorText.Format( PrintModelText.PrintRangePastEnd, "11-15", 12 ) ), ( past.Problem, past.PastEnd ) );
        var outside = SelectedPages( "13" ).Of( print, onFifth );
        Assert.Equal( ( ErrorText.Format( PrintModelText.PrintRangeOutsidePrint, "13", 12 ), null, true ), ( outside.Problem, outside.PastEnd, outside.Units.IsEmpty ) );
        Assert.Equal( ( PrintModelText.PrintRangeEmpty, true ), ( SelectedPages( " " ).Of( print, onFifth ).Problem, SelectedPages( " " ).Of( print, onFifth ).Units.IsEmpty ) );
        Assert.Null( SelectedPages( "4" ).Of( PrintOfPages( 0 ), PrintPreviewView.Default ).Problem );
    }

    public static TheoryData<string, string, string, string> SheetRanges =>
    [
        ( "2-up", "long-edge", "5", "3 4 | 2 of 3 | 5 6 7 8" ),
        ( "2-up", "manual", "5, 12", "2 3 5 6 | 2 3 of 3 | 5 6 7 8 9 10 11 12" ),
        ( "2-up", "off", "5", "3 | 3 of 6 | 5 6" ),
        ( "booklet", "long-edge", "2", "1 2 | 1 of 3 | 1 2 11 12" ),
        ( "booklet", "long-edge", "3-7", "3 4 5 6 | 2 3 of 3 | 3 4 5 6 7 8 9 10" )
    ];

    // Issue #418 ("print ranges") with #419 (booklet, signatures, manual duplex): on sheets a page is written with the whole sheet
    // that carries it, front and back in the order of printing, since a sheet with one side missing could not be bound.
    [ Theory( DisplayName = "On sheets a range writes both sides of every sheet that carries one of its pages" ) ]
    [ MemberData( nameof( SheetRanges ) ) ]
    public void TakesWholeSheets( string imposition, string duplex, string range, string part )
    {
        var print = PrintOfPages( 12, ( "imposition", imposition ), ( "duplex", duplex ) );
        var onSheets = PrintPreviewView.Default with
        {
            Surface = PrintPreviewSurface.Sheets
        };
        Assert.Equal( part, PartOf( SelectedPages( range ).Of( print, onSheets ) ) );
        Assert.True( PrintOutputPart.All( print, PrintPreviewSurface.Sheets ) is { Whole: true } all && all.Units.Length == print.Sheets.Sides.Length );
    }

    // Issue #418 ("print ranges"; V17 "Current page"): on sheets the current page is the sheet the preview shows, from either side.
    [ Fact( DisplayName = "On sheets the current page is the whole sheet whose side the preview shows" ) ]
    public void TakesShownSheet()
    {
        var print = PrintOfPages( 12, ( "imposition", "booklet" ) );
        var current = PrintOutputRange.Read( PrintProfileStating( ( "range", "current-page" ) ) );
        Assert.Equal( [ "3 4 | 2 of 3 | 3 4 9 10", "3 4 | 2 of 3 | 3 4 9 10" ],
            new[] { 2, 3 }.Select( side => PartOf( current.Of( print, PrintPreviewView.Default with
            {
                Surface = PrintPreviewSurface.Sheets,
                Side = side
            } ) ) ) );
    }

    // Issues #418 ("print ranges") and #443 (errors at the field; contextual dependencies): the custom page range says at its own
    // field what is wrong with it, whether or not the output uses it, and that it waits for the selection. An empty field is wrong
    // only once the selection asks for it.
    [ Fact( DisplayName = "The custom page range reports its text at its field and the choice it waits for" ) ]
    public void InspectsCustomRange()
    {
        var unreadable = ErrorText.Format( PrintModelText.PrintRangeNotReadable, "x" );
        Assert.Equal( [ "range=selection:", $"range=selection:{unreadable}", $":{PrintModelText.PrintRangeEmpty}", ":", $":{unreadable}" ],
            new[]
            {
                PrintProfileStating(),
                PrintProfileStating( ( "rangeCustom", "x" ) ),
                PrintProfileStating( ( "range", "selection" ) ),
                PrintProfileStating( ( "range", "selection" ), ( "rangeCustom", "5-9" ) ),
                PrintProfileStating( ( "range", "selection" ), ( "rangeCustom", "5, x" ) )
            }.Select( Described ) );
        return;

        static string Described( PrintProfile profile )
        {
            var status = SettingStatus( profile, PrintOutputRange.SelectionKey, PrintAuthorStyle.None );
            var waiting = status.WaitingFor is { } setting ? setting.Key + "=" + status.WaitingForChoice : "";
            return $"{waiting}:{string.Join( " ", status.Problems )}";
        }
    }

    // Issue #418 ("profile switches recompute safely") with #591 ("the revision with the profile before its last change"): the range
    // says what an output writes and not how the book is laid out, so stating it is no change of the print, and the comparison goes
    // back to the change before it that was one.
    [ Fact( DisplayName = "A range of pages is no part of the layout, and the last change of the layout is the one before it" ) ]
    public void RangeLeavesLayout()
    {
        var plain = PrintProfileStating();
        var gutter = PrintProfileStating( ( "gutter", 12 ) );
        var range = PrintProfileStating( ( "gutter", 12 ), ( "range", "selection" ), ( "rangeCustom", "2-4" ) );
        Assert.Equal( ( gutter, gutter ), ( PrintOutputRange.Without( range ), PrintOutputRange.Without( gutter ) ) );

        PrintProfileHistory history = new();
        history.Record( gutter, range, "range" );
        Assert.Null( history.LastLayoutChange );
        history.Clear();
        history.Record( plain, gutter, "gutter" );
        history.Record( gutter, range, "range" );
        Assert.Equal( ( "range", "gutter" ), ( history.NextUndo?.Description, history.LastLayoutChange?.Description ) );
    }

    // Issue #757 ("Change margins, font, ruler units and page spread. Preserve the current passage"): the units are those the interface
    // shows measures in and print nothing, so another unit is no change of the layout.
    [ Fact( DisplayName = "The display units are no part of the layout" ) ]
    public void DisplayUnitsLeaveLayout()
    {
        var gutter = PrintProfileStating( ( "gutter", 12 ) );
        var inches = PrintProfileStating( ( "gutter", 12 ), ( "unit", "in" ) );
        Assert.NotEqual( gutter, inches );
        Assert.Equal( gutter, PrintOutputRange.Without( inches ) );

        PrintProfileHistory history = new();
        history.Record( gutter, inches, "unit" );
        Assert.Null( history.LastLayoutChange );
    }
}

using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The text columns of a print profile (#588, settings columns and columnGap, transferred from #449): the documents of the
// book in real columns that continue from page to page, as CSS for the engine and as read from the laid-out pages and the PDF.
public sealed partial class CoreSuite
{
    /// <summary>The selector the print gives the documents of the book, as the column style is asked for it.</summary>
    private const string PrintColumnDocuments = "bookproof-document[data-bookproof-document]";
    // Issue #588 ("columns/columnGap engine mapping"): a column count the profile states puts every document of the
    // book, not the body, in that many columns with the resolved gap and takes the book's own body columns away; one
    // column is no multi-column layout at all; a gap stated alone replaces the gap of the book's body columns; a profile
    // that states neither leaves the book to decide. The book's count is read from column-count and from the columns
    // shorthand, and neither setting waits for an issue any more. Acceptance audit of #427: the declarations for the root
    // and the body stand in the style of the columns, now that its important declarations win over the book's.
    [ Fact( DisplayName = "The column settings of a print profile put the documents of the book in columns with the resolved gap, and a gap alone replaces the book's" ) ]
    public void ColumnSettings()
    {
        var book = PrintAuthorStyle.Read( [ "body { column-count: 3; column-gap: 5mm }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( PrintColumnStyle.Read( PrintProfileStating(), PrintAuthorStyle.None, PrintColumnDocuments ) is { Columns: 1, Css.Length: 0 }
            && PrintColumnStyle.Read( PrintProfileStating(), book, PrintColumnDocuments ) is { Columns: 3, Css.Length: 0 },
            "A profile that states no columns declared some, or did not take the book's count" );
        var two = PrintColumnStyle.Read( PrintProfileStating( ( "columns", 2 ) ), book, PrintColumnDocuments );
        Assert.Equal( new( 2, $"html, body {{ columns: auto !important }} {PrintColumnDocuments} {{ columns: 2 !important }} {PrintColumnDocuments} {{ column-gap: 5mm !important }}" ), two );
        var defaultGap = PrintColumnStyle.Read( PrintProfileStating( ( "columns", 3 ), ( "columnGap", 0 ) ), PrintAuthorStyle.None, PrintColumnDocuments ).Css;
        Assert.True( defaultGap.EndsWith( $"{PrintColumnDocuments} {{ columns: 3 !important }} {PrintColumnDocuments} {{ column-gap: 0mm !important }}", StringComparison.Ordinal )
            && PrintColumnStyle.Read( PrintProfileStating( ( "columns", 2 ) ), PrintAuthorStyle.None, PrintColumnDocuments ).Css.EndsWith( "column-gap: 3.175mm !important }", StringComparison.Ordinal ),
            "A stated gap of zero or the default gap is not the gap of the columns: " + defaultGap );
        Assert.Equal( new( 1, $"html, body, {PrintColumnDocuments} {{ columns: auto !important }}" ), PrintColumnStyle.Read( PrintProfileStating( ( "columns", 1 ) ), book, PrintColumnDocuments ) );
        Assert.Equal( new( 3, "html, body { column-gap: 6.5mm !important }" ), PrintColumnStyle.Read( PrintProfileStating( ( "columnGap", 6.5 ) ), book, PrintColumnDocuments ) );
        Assert.True( PrintAuthorStyle.Read( [ "body { columns: 12em 2 }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "columns" ) == PrintSettingValue.Of( 2 )
            && PrintAuthorStyle.Read( [ "html { columns: 3 }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "columns" ) == PrintSettingValue.Of( 3 )
            && PrintAuthorStyle.Read( [ "body { columns: 12em }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "columns" ) is null
            && PrintAuthorStyle.Read( [ "body { columns: auto }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "columns" ) is null
            && PrintAuthorStyle.Read( [ "body { column-count: 2; columns: 3 }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "columns" ) == PrintSettingValue.Of( 3 ),
            "The count of the columns shorthand is not read as the book's columns" );
        Assert.True( PrintSettingsAreKnown( PrintColumnStyle.SettingKeys )
            && PrintColumnStyle.SettingKeys.All( key => PrintSettingRegistry.Find( key ) is { Printed: true, DocumentCanSupply: true } ), "A column setting is unknown or still waits for an issue" );
        Assert.True( Throws<ArgumentException>( () => PrintColumnStyle.Read( PrintProfileStating(), PrintAuthorStyle.None, " " ) ), "A column style without a selector for the documents was written" );
    }

    [ Fact( DisplayName = "Stated columns lay the book out side by side with their gap, and long paragraphs continue across columns and pages without losing a letter in the layout or the PDF" ) ]
    public async Task ExplicitColumnFlow()
    {
        // Issue #588 ("columns/columnGap engine mapping"; "verify long paragraphs"; "no truncation/loop and preview/PDF
        // identity"): on the laid-out pages two or three stated columns stand side by side, a larger gap moves the next column
        // by half the difference, and long paragraphs continue from column to column and page to page with every letter of the
        // source in order. The PDF holds the letters of each laid-out page, the same settings give the same bytes,
        // and the book does not change.
        var paragraphs = $"<h1>Naslov</h1>{string.Concat( Enumerable.Range( 1, 6 ).Select( index => $"<p>{index}. {PrintLatinParagraph} {PrintLatinParagraph} {PrintLatinParagraph}</p>" ) )}";
        var book = await MeasuredBook( " p, h1 { text-indent: 0 }", paragraphs );
        var before = ResourceBytes( book );
        var single = ( await PrintColumnBook( book ) ).Layout;
        var two = await PrintColumnBook( book, ( "columns", 2 ), ( "columnGap", 2 ) );
        var three = ( await PrintColumnBook( book, ( "columns", 3 ), ( "columnGap", 2 ) ) ).Layout;
        var wide = ( await PrintColumnBook( book, ( "columns", 2 ), ( "columnGap", 12 ) ) ).Layout;
        Assert.True( single.Pages.All( page => ColumnLefts( page ).Length == 1 )
            && ColumnLefts( two.Layout.Pages[ 0 ] ).Length == 2
            && ColumnLefts( three.Pages[ 0 ] ).Length == 3
            && ColumnLefts( wide.Pages[ 0 ] ).Length == 2,
            $"The pages do not show the stated columns: {ColumnLefts( single.Pages[ 0 ] ).Length} / {ColumnLefts( two.Layout.Pages[ 0 ] ).Length} / {ColumnLefts( three.Pages[ 0 ] ).Length}" );
        var moved = ColumnStep( wide.Pages[ 0 ] ) - ColumnStep( two.Layout.Pages[ 0 ] );
        Assert.True( Math.Abs( moved - PrintMillimetres( 5 ) ) <= 1, $"Ten millimetres more gap did not move the second column by half of it: {moved}pt" );
        var source = PrintLetters( single );
        foreach ( var ( layout, what ) in new[]
        {
            ( two.Layout, "two" ),
            ( three, "three" ),
            ( wide, "two wide" )
        }

        )
        {
            Assert.True( PrintLetters( layout ) == source
                && layout.Findings.IsEmpty
                && layout.PageCount > 1
                && layout.Pages.SelectMany( page => page.TextRuns ).All( run => run.Bounds.Left >= 0
                && run.Bounds.Left + run.Bounds.Width <= layout.Pages[ 0 ].WidthPoints ),
                $"The {what} columns lost, reordered or cut letters, or reported a finding: {string.Join( " | ", layout.Findings.Select( finding => finding.Message ) )}" );
        }

        // The paragraphs continue from the foot of one column to the head of the next and from page to page.
        Assert.True( two.Layout.Pages.Take( two.Layout.PageCount - 1 ).All( page => ColumnLefts( page ).Length == 2 ),
            $"A long paragraph did not fill the columns of every full page: {string.Join( ",", two.Layout.Pages.Select( page => ColumnLefts( page ).Length ) )}" );
        Assert.True( PdfPageTexts( two ).Select( PrintLettersOf ).SequenceEqual( two.Layout.Pages.Select( page => PrintLettersOf( string.Concat( page.TextRuns.Select( run => run.Text ) ) ) ) )
            && two.Pdf.SequenceEqual( ( await PrintColumnBook( book, ( "columns", 2 ), ( "columnGap", 2 ) ) ).Pdf ),
            "The PDF does not hold the letters of each laid-out page in columns, or the same settings gave other bytes" );
        // #588 requires all text in order even when keep-together changes the packing between columns.
        var kept = ( await PrintColumnBook( book, ( "columns", 3 ), ( "columnGap", 2 ), ( "keepTogether", true ) ) ).Layout;
        var keptText = PrintLetters( kept );
        Assert.True( keptText == source, $"Paragraphs kept together in columns changed the text: {keptText.Length} of {source.Length} characters across {kept.PageCount} pages" );
        Assert.True( PrintLeftBook( book, before ), "Laying the book out in columns changed the book" );
    }

    // #588 (no truncation or loop): forced lines make a paragraph taller than an A6 column with any font.
    // Wrapped paragraphs can fit whole in a column on one OS and require a break on another (macOS build 820).
    [ Fact( DisplayName = "A paragraph taller than a print column still breaks and finishes with keep-together on" ) ]
    public async Task OversizedParagraph()
    {
        const int tallLineCount = 76;
        var lines = Enumerable.Range( 1, tallLineCount ).Select( index => $"Line{index}" ).ToArray();
        var tall = await MeasuredBook( "", $"<p>{string.Join( "<br/>", lines )}</p><p>End.</p>" );
        var tallSingle = ( await PrintColumnBook( tall ) ).Layout;
        var tallKept = ( await PrintColumnBook( tall, ( "columns", 3 ), ( "columnGap", 2 ), ( "keepTogether", true ) ) ).Layout;
        Assert.True( PrintLetters( tallKept ) == string.Concat( lines ) + "End", "The oversized paragraph or its successor lost or reordered text" );
        Assert.True( tallSingle.PageCount > 1
            && ColumnLefts( tallKept.Pages[ 0 ] ).Length == 3
            && tallKept.PageCount <= tallSingle.PageCount
            && tallKept.Pages.All( page => !page.TextRuns.IsEmpty ),
            $"An oversized paragraph kept together did not progress through the columns: {tallSingle.PageCount} single-column pages, {tallKept.PageCount} three-column pages" );
    }

    // Issue #588 ("columns/columnGap engine mapping"; "coordinate page setup #417/#427", whose registry lets the document
    // supply the columns): the book's own body columns apply while the profile states no count; a stated count replaces
    // them on the book's pages, one column takes them away, and the generated contents page stays in one column across
    // the text area in every case.
    [ Fact( DisplayName = "The book's own body columns apply until the profile states its columns, and the generated contents page stays in one column" ) ]
    public async Task AuthorBodyColumns()
    {
        // Issue #588 ("columns/columnGap engine mapping"; "verify long paragraphs"; "no truncation/loop and preview/PDF
        // identity"): on the laid-out pages two or three stated columns stand side by side, a larger gap moves the next column
        // by half the difference, and long paragraphs continue from column to column and page to page with every letter of the
        // source in order. The PDF holds the letters of each laid-out page, the same settings give the same bytes,
        // and the book does not change.
        var paragraphs = $"<h1>Naslov</h1>{string.Concat( Enumerable.Range( 1, 6 ).Select( index => $"<p>{index}. {PrintLatinParagraph} {PrintLatinParagraph} {PrintLatinParagraph}</p>" ) )}";
        var styled = await MeasuredBook( " p, h1 { text-indent: 0 } body { columns: 2; column-gap: 2mm }", paragraphs );
        ( string Key, object Value )[] contents = [ ( "tocPlacement", "beginning" ), ( "tocMode", "generate-from-headings" ) ];
        var own = ( await PrintColumnBook( styled, contents ) ).Layout;
        var stated = ( await PrintColumnBook( styled, [ .. contents, ( "columns", 3 ) ] ) ).Layout;
        var one = ( await PrintColumnBook( styled, [ .. contents, ( "columns", 1 ) ] ) ).Layout;
        Assert.True( ColumnLefts( own.Pages[ 1 ] ).Length == 2
            && ColumnLefts( stated.Pages[ 1 ] ).Length == 3
            && one.Pages.Skip( 1 ).All( page => ColumnLefts( page ).Length == 1 ),
            "The book's body columns, the stated three columns or the stated one column did not reach the book's pages" );
        Assert.True( RightEdge( own.Pages[ 0 ] ) > own.Pages[ 0 ].WidthPoints / 2
            && RightEdge( stated.Pages[ 0 ] ) == RightEdge( own.Pages[ 0 ] )
            && RightEdge( one.Pages[ 0 ] ) == RightEdge( own.Pages[ 0 ] ),
            $"The contents page is not in one column across the text area: {RightEdge( own.Pages[ 0 ] )} / {RightEdge( stated.Pages[ 0 ] )} / {RightEdge( one.Pages[ 0 ] )}" );
        Assert.True( PrintLetters( own ) == PrintLetters( stated )
            && PrintLetters( stated ) == PrintLetters( one ), "Moving the columns from the body to the documents changed the text" );
    }

    // Issue #588 ("generated title page, contents, collected notes and an index without its own section stay in one column",
    // the contract recorded on the issue): columns the book states on its root or body divide its text and not the pages the
    // print writes before it. Their lines stand where they stand in a print without columns; they used to fill the first column.
    [ Theory( DisplayName = "The generated title page and contents stand across the columns the book states on its root or body" ) ]
    [ InlineData( "html" ) ]
    [ InlineData( "body" ) ]
    public async Task GeneratedPagesAcrossAuthorColumns( string element )
    {
        var headings = string.Concat( Enumerable.Range( 1, 6 ).Select( index => $"<h2>Odeljak {index}</h2>" ) );
        var book = await MeasuredBook( $" {element} {{ columns: 2; column-gap: 2mm }}", $"<h1>Naslov</h1>{headings}" );
        ( string Key, object Value )[] generated = [ ( "coverMode", "generated-title-page" ), ( "tocPlacement", "beginning" ), ( "tocMode", "generate-from-headings" ) ];
        var own = ( await PrintColumnBook( book, generated ) ).Layout;
        var one = ( await PrintColumnBook( book, [ .. generated, ( "columns", 1 ) ] ) ).Layout;
        Assert.Equal( GeneratedLines( one ), GeneratedLines( own ) );
        Assert.True( own.Pages[ 2 ].TextRuns.Any( run => run.Text.Contains( "Naslov", StringComparison.Ordinal ) ), "The book does not begin after its two generated pages" );
        return;

        static string[] GeneratedLines( PrintLayout layout ) => [ .. layout.Pages
            .Take( 2 )
            .SelectMany( page => page.TextRuns )
            .Select( run => $"{run.Text} {run.Bounds.Left:F1} {run.Bounds.Top:F1}" ) ];
    }

    // Issue #588: a count set on the document root must not wrap the profile's columns in another column layout.
    [ Fact( DisplayName = "Explicit print columns replace author columns on the XHTML root" ) ]
    public async Task PrintColumnOverride()
    {
        // Issue #588 ("columns/columnGap engine mapping"; "verify long paragraphs"; "no truncation/loop and preview/PDF
        // identity"): on the laid-out pages two or three stated columns stand side by side, a larger gap moves the next column
        // by half the difference, and long paragraphs continue from column to column and page to page with every letter of the
        // source in order. The PDF holds the letters of each laid-out page, the same settings give the same bytes,
        // and the book does not change.
        var paragraphs = $"<h1>Naslov</h1>{string.Concat( Enumerable.Range( 1, 6 ).Select( index => $"<p>{index}. {PrintLatinParagraph} {PrintLatinParagraph} {PrintLatinParagraph}</p>" ) )}";
        var rootColumns = await MeasuredBook( " p, h1 { text-indent: 0 } :root { columns: 2 !important; column-gap: 5mm !important }", paragraphs );
        var one = await PrintColumnBook( rootColumns, ( "columns", 1 ) );
        var three = await PrintColumnBook( rootColumns, ( "columns", 3 ) );
        var oneColumnCounts = one.Layout.Pages.Select( page => ColumnLefts( page ).Length ).ToArray();
        var threeColumnLefts = ColumnLefts( three.Layout.Pages[ 0 ] );
        Assert.True( oneColumnCounts.All( count => count == 1 )
            && threeColumnLefts.Length == 3,
            $"Author columns on the root still surrounded the columns stated by the profile: {string.Join( ", ", oneColumnCounts )}; {string.Join( ", ", threeColumnLefts )}" );
        Assert.True( PrintLetters( one.Layout ) == PrintLetters( three.Layout )
            && string.Concat( PdfPageTexts( three ).Select( PrintLettersOf ) ) == PrintLetters( three.Layout ), "Replacing the root columns altered reading order or dropped text from the PDF" );
        // Issue #588: overriding just the gap must retain the column count authored on the root.
        var authored = ( await PrintColumnBook( rootColumns ) ).Layout.Pages[ 0 ];
        var gapOnly = ( await PrintColumnBook( rootColumns, ( "columnGap", 9 ) ) ).Layout.Pages[ 0 ];
        Assert.True( ColumnLefts( authored ).Length == 2
            && ColumnLefts( gapOnly ).Length == 2
            && Math.Abs( ColumnStep( gapOnly ) - ColumnStep( authored ) - PrintMillimetres( 2 ) ) <= 1,
            "Changing the gap did not move the second authored column by half the gap difference" );
    }

    // Issue #588: an author-selected spanning heading uses the whole measure and retains its XHTML and PDF evidence.
    [ Fact( DisplayName = "An author heading spans both stated print columns and retains its source anchor" ) ]
    public async Task SpanningHeading()
    {
        const string heading = "SpanningHeading";
        const string anchor = "spanning-heading";
        const string css = " h2 { text-align: right; break-before: auto; text-indent: 0 }";
        const string body = $"<h2 id='{anchor}'>{heading}</h2><p>First paragraph.</p><p>Second paragraph.</p>";
        var unspanned = await MeasuredBook( css, body );
        var bookWithSpan = await MeasuredBook( css + " h2 { column-span: all }", body );
        var before = ResourceBytes( bookWithSpan );
        var columns = await PrintColumnBook( unspanned, ( "columns", 2 ) );
        var spanning = await PrintColumnBook( bookWithSpan, ( "columns", 2 ) );
        var ordinary = columns.Layout.Pages[ 0 ].TextRuns.Single( run => run.Text == heading );
        var wide = spanning.Layout.Pages[ 0 ].TextRuns.Single( run => run.Text == heading );
        Assert.True( wide.Bounds.Left > ordinary.Bounds.Left + spanning.Layout.Pages[ 0 ].WidthPoints / 4
            && wide.Source is { Fragment: anchor, Path: PrintStyleChapter }, "The author-selected heading did not span the columns or lost its XHTML anchor" );
        Assert.True( PrintLetters( spanning.Layout ) == PrintLetters( columns.Layout )
            && string.Concat( PdfPageTexts( spanning ).Select( PrintLettersOf ) ) == PrintLetters( spanning.Layout )
            && PrintLeftBook( bookWithSpan, before ),
            "The span changed reading order, PDF text or committed resources" );
    }

    // Issue #588 ("explicit selection of layout tables if required, and never flatten data tables"; "no truncation"): in
    // two columns a data table taller than a page keeps every row with its cells side by side and continues from column
    // to column and page to page; linearizing still reaches only the table whose role says it lays out, so the explicit
    // selection is the table's role and a data table is never flattened.
    [ Fact( DisplayName = "In columns a data table taller than a page keeps every row whole across columns and pages, and linearizing reaches only the layout table" ) ]
    public async Task ColumnTable()
    {
        var rows = string.Concat( Enumerable.Range( 1, 80 ).Select( index => $"<tr><td>red{index}</td><td>vrednost{index}</td></tr>" ) );
        var tables = await MeasuredBook( "", $"<table role='presentation'><tr><td>levo</td><td>desno</td></tr></table><table><tr><th>red</th><th>vrednost</th></tr>{rows}</table><p>Posle.</p>" );
        var before = ResourceBytes( tables );
        var columns = ( await PrintColumnBook( tables, ( "columns", 2 ), ( "columnGap", 4 ), ( "linearizeTables", true ) ) ).Layout;
        Assert.True( Enumerable.Range( 1, 80 ).All( index => SameLine( columns, $"red{index}", $"vrednost{index}" ) )
            && SameLine( columns, "red", "vrednost" ),
            "A row of the data table lost a cell or was flattened in columns" );
        Assert.True( columns.PageCount > 1
            && columns.Pages.Any( page => ColumnLefts( page, TableCellsOnly ).Length == 4 )
            && !SameLine( columns, "levo", "desno" ), "The data table did not continue into the next column, or the layout table was not linearized" );
        var whole = ( await PrintColumnBook( tables, ( "linearizeTables", true ) ) ).Layout;
        Assert.True( PrintLetters( columns ) == PrintLetters( whole )
            && columns.Findings.IsEmpty
            && PrintLeftBook( tables, before ), "The tables in columns lost text, reported a finding or changed the book" );
        return;
        static bool TableCellsOnly( PrintTextRun run ) => run.Source?.ElementPath.Contains( "/tr[", StringComparison.Ordinal ) == true;
    }

    // Without running heads and feet the text layer of a PDF page is the text of its laid-out page.
    private static Task<PrintOutput> PrintColumnBook( Book source, params ( string Key, object Value )[] values ) => PrintLinesOnA6( source, ( "exactLine", 12 ), [ ( "header", "none" ), ( "footer", "none" ), .. values ] );

    private static double RightEdge( PrintPage page ) => Math.Round( page.TextRuns.Max( run => run.Bounds.Left + run.Bounds.Width ), 1 );

    private static double ColumnStep( PrintPage page ) => ColumnLefts( page ) is [ var first, var second, .. ] ? second - first : 0;

    private static bool SameLine( PrintLayout layout, string left, string right ) => layout.Pages.Any( page => FindTextRun( page, left ) is { } first
        && FindTextRun( page, right ) is { } second
        && Math.Abs( first.Baseline - second.Baseline ) < 1
        && first.Bounds.Left < second.Bounds.Left );

    private static PrintTextRun? FindTextRun( PrintPage page, string text ) => page.TextRuns.FirstOrDefault( run => run.Text.Trim() == text );
    /// <summary>The distinct left edges of the text on a page, rounded to a point: one for each column where every line starts at its column's edge.</summary>
    private static double[] ColumnLefts( PrintPage page, Func<PrintTextRun, bool>? counted = null ) => [ .. page.TextRuns.Where( run => counted?.Invoke( run ) ?? true ).Select( run => Math.Round( run.Bounds.Left ) ).Distinct().Order() ];
    /// <summary>A length in millimetres as points, the unit of the layout.</summary>
    private static double PrintMillimetres( double millimetres ) => millimetres * 72 / 25.4;
    /// <summary>The letters and digits of a print's pages in reading order: the source text without spaces, punctuation and the hyphens of hyphenation.</summary>
    private static string PrintLetters( PrintLayout layout ) => PrintLettersOf( string.Concat( layout.Pages.SelectMany( page => page.TextRuns ).Select( run => run.Text ) ) );

    private static string PrintLettersOf( string text ) => string.Concat( text.Where( char.IsLetterOrDigit ) );
}

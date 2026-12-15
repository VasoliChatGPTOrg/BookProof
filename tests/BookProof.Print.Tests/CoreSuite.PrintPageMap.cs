using System.Globalization;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.Tests;

// The advanced running matter of a print (#590, follow-up to #459): the declarative page map, header and footer variants,
// mirrored positions, blank pages and the historical, logical and physical labels of a page.
internal sealed partial class CoreSuite
{
    private async Task PrintPageMapChecks()
    {
        // Issue #590 ("Define safe pageMap format"; #459 "declarative page-number map (no arbitrary JS)", "skip/start
        // numbering, Roman front matter"): the map is read as statements of ranges, variants and an alignment and nothing
        // else; each range labels its physical pages from the label of its first page in decimal or Roman numerals with
        // an optional Unicode prefix, and pages outside every range keep the numbering of the settings. A statement that
        // cannot be read, an overlapping range or a repeated variant is left out and listed, and the rest still applies.
        await Test( "The page map numbers physical page ranges from the label of their first page, reads variants and alignment, and lists every statement it leaves out",
            () =>
            {
                var map = PrintPageMap.Parse( "# naslovne strane\n1-2 = none; 3-5 = iii\n6- = 1\n\nodd header = {section}; even header = {title}\nfirst header =\nsection 2 footer = Прилог {page}\nblank footer = {page}\nalign = outside" );
                Check( map is { Problems.IsEmpty: true, Alignment: PrintRunningAlignment.Outside, Variants.Length: 5 }
                       && map.Numbering.SequenceEqual( [ new( 1, 2, "", PrintLabelStyle.None, 0 ),
                           new( 3, 5, "", PrintLabelStyle.LowerRoman, 3 ),
                           new( 6, null, "", PrintLabelStyle.Decimal, 1 ) ] ),
                    "The statements of a valid map were not read as written: " + string.Join( "; ", map.Problems ) );
                Check( PrintRunningMatter.Labels( RunningSettings( ( "pageMap", "1-2 = none; 3-5 = iii\n6- = 1" ) ), 8 ).SequenceEqual( [ "", "", "iii", "iv", "v", "1", "2", "3" ] )
                       && PrintRunningMatter.Labels( RunningSettings( ( "pageMap", "2-3 = Прилог-IX; 5 = A1" ), ( "numberStart", 10m ) ), 6 ).SequenceEqual( [ "10", "Прилог-IX", "Прилог-X", "13", "A1", "15" ] )
                       && PrintRunningMatter.Labels( RunningSettings( ( "pageMap", "1 = §xl" ), ( "skipNumber", 2m ), ( "frontRoman", true ) ), 3 ).SequenceEqual( [ "§xl", "ii", "1" ] ),
                    "A range did not label its pages from its first label, or a page outside every range lost the numbering of the settings" );
                Check( RunningSettings( ( "pageMap", "1 = i" ) ) is { NumbersDifferFromPages: true, UsesSections: false } && RunningSettings( ( "pageMap", "align = inside" ) ) is { NumbersDifferFromPages: false }
                       && RunningSettings( ( "pageMap", "first footer = {page}" ), ( "header", "none" ) ) is { UsesSections: true, HasRunningText: true }
                       && RunningSettings( ( "pageMap", "section 1 header = x" ), ( "header", "none" ), ( "footer", "none" ) ) is { UsesSections: true },
                    "A map that numbers pages or needs the sections of the output was not said to" );

                var faulty = PrintPageMap.Parse( "kraj; 0 = 1; 4-2 = 1; 1 = Appendix; 1 = iiii; 1-3 = 1; 2- = i; odd header = a; odd header = b; align = levo; align = inside; align = center; section x header = y; odd margin = 1" );
                Check( faulty.Problems.SequenceEqual( [
                    ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 1, "kraj" ),
                    ErrorText.Format( PrintModelText.PrintPageMapRangeNotValid, 1, "0", PrintPageMap.MaximumNumber ),
                    ErrorText.Format( PrintModelText.PrintPageMapRangeNotValid, 1, "4-2", PrintPageMap.MaximumNumber ),
                    ErrorText.Format( PrintModelText.PrintPageMapLabelNotValid, 1, "Appendix", PrintPageMap.MaximumNumber, PrintPageMap.MaximumRomanNumber ),
                    ErrorText.Format( PrintModelText.PrintPageMapLabelNotValid, 1, "iiii", PrintPageMap.MaximumNumber, PrintPageMap.MaximumRomanNumber ),
                    ErrorText.Format( PrintModelText.PrintPageMapRangeOverlaps, 1, "2-" ),
                    ErrorText.Format( PrintModelText.PrintPageMapStatementRepeated, 1, "odd header = b" ),
                    ErrorText.Format( PrintModelText.PrintPageMapAlignmentNotValid, 1, "levo" ),
                    ErrorText.Format( PrintModelText.PrintPageMapStatementRepeated, 1, "align = center" ),
                    ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 1, "section x header = y" ),
                    ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 1, "odd margin = 1" ) ] )
                       && faulty.Numbering.SequenceEqual( [ new( 1, 3, "", PrintLabelStyle.Decimal, 1 ) ] ) && faulty.Variants.Single().Template == "a" && faulty.Alignment == PrintRunningAlignment.Inside,
                    "The statements a map leaves out were not listed, or the valid ones did not apply: " + string.Join( " | ", faulty.Problems ) );
                Check( PrintPageMap.Parse( string.Join( ";", Enumerable.Repeat( "align = center", PrintPageMap.MaximumStatements + 5 ) ) ).Problems[ ^ 1 ] == ErrorText.Format( PrintModelText.PrintPageMapTooLong, PrintPageMap.MaximumStatements )
                       && PrintPageMap.Parse( " \n# nichts\n" ) is { Numbers: false, Variants.IsEmpty: true, Problems.IsEmpty: true, Alignment: PrintRunningAlignment.Center },
                    "A map longer than its limit was not cut off with a problem, or an empty map is not empty" );

                var inspected = PrintSettingStatuses.Of( PrintProfileStating( ( "pageMap", "1 = i; kraj" ) ), PrintSettingRegistry.Find( "pageMap" )!, PrintAuthorStyle.Read( [] ) );
                Check( inspected.Problems.SequenceEqual( [ ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 1, "kraj" ) ] ) && PrintSettingRegistry.Find( "pageMap" ) is { Printed: true, Kind: PrintSettingKind.LongText },
                    "The inspector does not list the statements the page map leaves out under its field, or the map is still marked as not applied" );
                return Task.CompletedTask;
            } );

        // Issue #590 ("first/odd/even and per-section variants", "recto/verso blank pages with #453", "historical/logical/
        // physical label distinctions"): a page takes the most specific variant that applies to it, blank before first
        // page of a section before numbered section before odd or even; a blank page carries nothing without a blank
        // variant but keeps its label; {physical} is the position, {historical} the source page, {pages} the last decimal label.
        await Test( "A page takes the most specific header and footer variant, a blank page carries nothing but its label unless a blank variant says otherwise, and the three kinds of labels stay apart",
            () =>
            {
                var settings = RunningSettings( ( "header", "book-title" ), ( "footer", "custom" ), ( "footerText", "{page} / {pages} · {physical} · {historical}" ),
                    ( "pageMap", "1 = i; 2-5 = 1; 6 = A-1; odd header = {section}; even header = {title}; first header =; section 2 header = Друго: {section}" ) );
                PrintRunningPageFacts[] facts =
                [
                    new( "Uvod", 1, true, false, "" ),
                    new( "Uvod", 1, false, false, "12" ),
                    new( "Uvod", 1, false, true, "12" ),
                    new( "Глава", 2, true, false, "13" ),
                    new( "Глава", 2, false, false, "xiv" ),
                    new( "Глава", 2, false, false, "15" )
                ];
                Check( RunningCarried( PrintRunningMatter.Pages( settings, "Наслов", "Autor", facts ) )
                       == "i:  ~ i / 4 · 1 | 1: Наслов ~ 1 / 4 · 2 · 12 | 2:  ~  | 3:  ~ 3 / 4 · 4 · 13 | 4: Друго: Глава ~ 4 / 4 · 5 · xiv | A-1: Друго: Глава ~ A-1 / 4 · 6 · 15",
                    "The variants did not apply in their order, or a blank page carried running text: " + RunningCarried( PrintRunningMatter.Pages( settings, "Наслов", "Autor", facts ) ) );
                var blankVariants = RunningSettings( ( "pageMap", "blank footer = {page}; blank header = {title}" ) );
                Check( PrintRunningMatter.Pages( settings, "N", "A", facts ).Select( page => page.Historical ).SequenceEqual( facts.Select( page => page.Historical ) )
                       && RunningCarried( PrintRunningMatter.Pages( blankVariants, "N", "A", facts ).Skip( 2 ).Take( 1 ) ) == "3: N ~ 3",
                    "The page model does not state the historical label, or a blank variant did not print on the blank page" );
                return Task.CompletedTask;
            } );

        var book = await PrintContentsBook( null, "<h1>Prva глава</h1><span epub:type='pagebreak' title='xii'/><p>Red 1.</p><p>Red 2.</p>",
            "<h1 style='break-before: right'>Druga glava</h1><span role='doc-pagebreak' aria-label='Стр. 7'></span><p>Kraj.</p>" );
        const string title = "Štampa i „korice“";

        // Issue #590 ("recto/verso blank pages with #453", "Test Unicode, blank pages ... exact PDF labels"; #459 "Use real
        // pagination"): a section that starts on a right-hand page leaves the page before it blank in the real layout;
        // that page keeps its label and its place in the numbering but carries no header or footer, the PDF page labels
        // are the labels of the map, and each page names the source page of the book's page-break markers.
        await Test( "A blank page before a right-hand start keeps its label but carries no running text, the PDF page labels follow the page map and each page names its source page",
            async () =>
            {
                var before = ResourceBytes( book );
                var plain = await PrintOnA6( book, PrintProfileStating( ( "sourceCss", true ) ) );
                var blank = plain.Layout.Pages.Where( page => page.TextRuns.IsEmpty ).Select( page => page.Index ).ToArray();
                Check( blank.Length == 1 && blank[ 0 ] % 2 == 1 && plain.Layout.Pages[ blank[ 0 ] ].Running is { Label.Length: > 0, Header: "", Footer: "" }
                       && plain.Layout.Pages[ blank[ 0 ] + 1 ].Running.Footer == ( blank[ 0 ] + 2 ).ToString( CultureInfo.InvariantCulture )
                       && RunningPdfPages( plain )[ blank[ 0 ] ].Trim().Length == 0,
                    "The page the right-hand start leaves blank is missing or carries running text: " + RunningCarried( plain.Layout.Pages.Select( page => page.Running ) ) + " in " + string.Join( " || ", RunningPdfPages( plain ) ) );

                var count = plain.Layout.PageCount;
                var mapped = await PrintOnA6( book, PrintProfileStating( ( "sourceCss", true ), ( "footer", "custom" ), ( "footerText", "{page} · {historical}" ),
                    ( "pageMap", $"1 = none; 2-{count - 1} = Прилог-1; {count} = IV; blank footer = {{physical}}" ) ) );
                string[] labels = [ "", .. Enumerable.Range( 1, count - 2 ).Select( number => $"Прилог-{number}" ), "IV" ];
                Check( PdfPageSource.Open( [ .. mapped.Pdf ] ).GetPageLabels().SequenceEqual( labels ) && mapped.Layout.Pages.Select( page => page.Running.Label ).SequenceEqual( labels ),
                    "The PDF page labels are not the labels of the page map: " + string.Join( ", ", PdfPageSource.Open( [ .. mapped.Pdf ] ).GetPageLabels() ) );
                Check( mapped.Layout.Pages[ blank[ 0 ] ].Running.Footer == ( blank[ 0 ] + 1 ).ToString( CultureInfo.InvariantCulture )
                       && mapped.Layout.Pages[ 0 ].Running is { Label: "", Historical: "xii", Footer: "" } && mapped.Layout.Pages[ 1 ].Running is { Label: "Прилог-1", Historical: "xii" }
                       && mapped.Layout.Pages[ ^ 1 ].Running is { Historical: "Стр. 7", Footer: "IV · Стр. 7" }
                       && RunningPdfPages( mapped )[ ^ 1 ].EndsWith( "IV · Стр. 7", StringComparison.Ordinal ) && PrintPagesText( mapped.Layout ) == PrintPagesText( plain.Layout ),
                    "The blank variant, the historical labels or the pagination of the book differ from what the map states: " + RunningCarried( mapped.Layout.Pages.Select( page => page.Running ) ) );
                Check( mapped.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "sourceCss", true ), ( "footer", "custom" ), ( "footerText", "{page} · {historical}" ),
                    ( "pageMap", $"1 = none; 2-{count - 1} = Прилог-1; {count} = IV; blank footer = {{physical}}" ) ) ) ).Pdf )
                       && mapped.Layout.Findings.IsEmpty && PrintLeftBook( book, before ),
                    "The same page map did not give the same PDF, was reported as a problem, or changed the book" );
            } );

        // Issue #590 ("mirrored positions", "Test ... overflow, offsets"; #459 "ensure no overflow"): outside alignment
        // sets the running text at the outer edge of each page, which changes sides on facing pages and with a binding on
        // the right; inside alignment mirrors it; a variant header too wide for the text area is reported as overflow.
        await Test( "Outside and inside alignment mirror the running text on facing pages and with the binding, and an overflowing variant is reported",
            async () =>
            {
                var flowing = await PrintContentsBook( null, "<h1>Prva глава</h1>" + string.Concat( Enumerable.Range( 1, 30 ).Select( number => $"<p>Red {number}.</p>" ) ), "<h1>Druga glava</h1><p>Kraj.</p>" );
                var centered = await PrintOnA6( flowing, PrintProfileStating() );
                var outside = await PrintOnA6( flowing, PrintProfileStating( ( "pageMap", "align = outside" ) ) );
                var inside = await PrintOnA6( flowing, PrintProfileStating( ( "pageMap", "align = inside" ) ) );
                var boundRight = await PrintOnA6( flowing, PrintProfileStating( ( "pageMap", "align = outside" ), ( "binding", "right" ) ) );
                var width = centered.Layout.Pages[ 0 ].WidthPoints;
                var ( _, _, centerLeft, centerRight ) = RunningLine( centered, title );
                Check( Math.Abs( centerLeft - ( width - centerRight ) ) < width / 4, $"The default running text is not centered: {centerLeft}–{centerRight} of {width}" );
                Check( RunningLine( outside, title ).Left > centerLeft && RunningLine( outside, title ).Right >= centerRight - PrintMeasureTolerance
                       && RunningLine( outside, title, 1 ).Left < RunningLine( centered, title, 1 ).Left && RunningLine( inside, title ).Left < centerLeft
                       && RunningLine( boundRight, title ).Left < centerLeft && PrintPagesText( outside.Layout ) == PrintPagesText( centered.Layout ),
                    $"The running text is not at the outer edge of each page: right-hand {RunningLine( outside, title )}, left-hand {RunningLine( outside, title, 1 )}, inside {RunningLine( inside, title )}" );
                Check( outside.Layout.Findings.IsEmpty && inside.Layout.Findings.IsEmpty, "Mirrored running text was reported as a problem" );

                var wide = await PrintOnA6( flowing, PrintProfileStating( ( "header", "none" ),
                    ( "pageMap", "odd header = " + string.Concat( Enumerable.Repeat( "Предугачко zaglavlje ", 8 ) ) ) ) );
                Check( wide.Layout.Findings.Select( finding => finding.Kind ).SequenceEqual( [ PrintFindingKind.RunningTextDoesNotFit ] ),
                    "A variant wider than the text area was not reported: " + string.Join( "; ", wide.Layout.Findings.Select( finding => finding.Kind ) ) );
            } );

        // Issue #590 ("Coordinate printed TOC labels with TOC follow-up" #589, and the printed index #595): the printed
        // contents print the labels the page map gives the pages their entries landed on, as the running matter does.
        await Test( "The printed contents name the pages by the labels of the page map",
            async () =>
            {
                var output = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ), ( "pageMap", "1 = none; 2- = Б-1" ) ) );
                Check( output.Layout.Contents.Length == 2 && output.Layout.Contents.All( line => line.PageIndex is { } page && line.PageLabel == output.Layout.Pages[ page ].Running.Label && line.PageLabel.StartsWith( "Б-", StringComparison.Ordinal ) )
                       && RunningPdfPages( output )[ 0 ].Contains( output.Layout.Contents[ 1 ].PageLabel, StringComparison.Ordinal ) && output.Layout.Findings.IsEmpty,
                    "The printed contents do not print the labels of the page map: " + string.Join( " | ", output.Layout.Contents.Select( line => $"{line.PageIndex} {line.PageLabel}" ) ) + " / " + RunningPdfPages( output )[ 0 ] );
            } );
    }
}

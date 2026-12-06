using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The running matter of a print (#459): headers, footers and page numbering from declarative settings.
internal sealed partial class CoreSuite
{
    private async Task PrintRunningChecks()
    {
        var filler = string.Concat( Enumerable.Range( 1, 30 ).Select( number => $"<p>Red {number}.</p>" ) );
        var book = await PrintContentsBook( null, "<h1>Prva глава</h1>" + filler, "<h1>Druga glava</h1><p>Kraj.</p>" ).ConfigureAwait( false );

        var title = "Štampa i „korice“";

        // Issue #459 ("header/footer presets/templates", "page/pages/title/author/section tokens", "skip/start numbering,
        // Roman front matter", "Distinguish historical labels, logical labels, physical sheet index", "no arbitrary JS";
        // mockup fields header, footer, headerText, footerText, numberStart, skipNumber, frontRoman): the presets are
        // templates of plain tokens; a page's label is the number the profile gives its physical position; leading
        // pages outside the numbering carry nothing unless they are numbered in Roman numerals; a name that is no token
        // stays as written and is listed.
        await Test( "The running matter settings give every physical page its label, header and footer from plain token templates, with skipped, late-starting and Roman-numbered pages",
            () =>
            {
                Check( Settings() is { HeaderTemplate: "{title}", FooterTemplate: "{page}", NumberStart: 1, UnnumberedPages: 0, RomanFrontMatter: false, NumbersDifferFromPages: false, UsesSections: false }
                       && PrintSettingsAreKnown( PrintRunningSettings.SettingKeys ),
                    "An unstated profile does not read the registry's running matter defaults" );
                Check( Settings( ( "header", "chapter-title" ), ( "footer", "custom" ) ) is { HeaderTemplate: "{section}", FooterTemplate: "{page} / {pages}", UsesSections: true }
                       && Settings( ( "header", "none" ), ( "footer", "none" ) ) is { HasRunningText: false } && Settings( ( "header", "custom" ) ).HeaderTemplate == "{title} · {section}",
                    "The header and footer presets are not their templates" );

                string[] sections = [ "", "Uvod", "Uvod", "Глава" ];
                Check( Carried( PrintRunningMatter.Pages( Settings( ( "header", "custom" ), ( "footer", "custom" ) ), "Наслов", "Autor", sections, 4 ) )
                       == "1: Наслов ~ 1 / 4 | 2: Наслов · Uvod ~ 2 / 4 | 3: Наслов · Uvod ~ 3 / 4 | 4: Наслов · Глава ~ 4 / 4", "The tokens were not filled in, or a separator was left without its part" );
                Check( Carried( PrintRunningMatter.Pages( Settings( ( "skipNumber", 2m ), ( "numberStart", 7m ), ( "footer", "custom" ) ), "N", "A", sections, 4 ) ) == ":  ~  | :  ~  | 7: N ~ 7 / 8 | 8: N ~ 8 / 8",
                    "Skipped pages were numbered, or the numbering did not start at the stated number after them" );
                Check( PrintRunningMatter.Labels( Settings( ( "skipNumber", 4m ), ( "frontRoman", true ) ), 6 ).SequenceEqual( [ "i", "ii", "iii", "iv", "1", "2" ] )
                       && PrintRunningMatter.Labels( Settings( ( "numberStart", 0m ) ), 2 ).SequenceEqual( [ "0", "1" ] ),
                    "Roman front matter or a numbering from zero was not labelled as stated" );
                Check( Carried( PrintRunningMatter.Pages( Settings( ( "header", "custom" ), ( "headerText", "{author}: {title} <b>{script}</b> {Page}" ), ( "footer", "none" ) ), "{page}", "A & B", [], 1 ) )
                    == "1: A & B: {page} <b>{script}</b> {Page} ~ " && PrintRunningMatter.UnknownTokens( "{author}: {title} <b>{script}</b> {Page} {script}" ).SequenceEqual( [ "{script}", "{Page}" ] ),
                    "A template was read as more than plain text and tokens, or its unknown names were not listed" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #459 ("Use real pagination", "first/odd/even and section variants", "test section breaks ... Unicode and
        // same PDF layout"): every page of the real layout carries its header and footer in the PDF, read back as text,
        // with the section of the page from the contents of the output; the model states the same texts and labels; the
        // PDF page labels follow the numbering; the pagination of the book is the same with and without running matter.
        await Test( "Every page of a print carries its header and footer in the PDF as the page model states them, with the section of each page and the profile's page labels, without changing the pagination",
            async () =>
            {
                var before = ResourceBytes( book );
                var bare = await PrintOnA6( book, PrintProfileStating( ( "header", "none" ), ( "footer", "none" ) ) ).ConfigureAwait( false );
                var plain = await PrintOnA6( book, PrintProfileStating() ).ConfigureAwait( false );
                Check( plain.Layout.PageCount == 4 && PrintPagesText( plain.Layout ) == PrintPagesText( bare.Layout ) && bare.Layout.Pages.All( page => page.Running is { Label.Length: > 0, Header: "", Footer: "" } ),
                    "Running matter changed the pagination of the book, or a profile without it still carries some" );
                Check( Carried( plain.Layout.Pages.Select( page => page.Running ) ) == string.Join( " | ", Enumerable.Range( 1, 4 ).Select( number => $"{number}: {title} ~ {number}" ) )
                       && PdfPages( plain ).Select( ( text, index ) => text.EndsWith( $" / {title} / {index + 1}", StringComparison.Ordinal ) ).All( carried => carried )
                       && PdfPages( bare ).All( text => !text.Contains( title, StringComparison.Ordinal ) ),
                    "The default header and footer are not on every page of the PDF: " + string.Join( " || ", PdfPages( plain ) ) );

                var sectioned = await PrintOnA6( book, PrintProfileStating( ( "header", "chapter-title" ), ( "footer", "custom" ), ( "skipNumber", 1m ), ( "frontRoman", true ), ( "numberStart", 10m ) ) ).ConfigureAwait( false );
                Check( Carried( sectioned.Layout.Pages.Select( page => page.Running ) ) == "i: Prva глава ~ i / 12 | 10: Prva глава ~ 10 / 12 | 11: Prva глава ~ 11 / 12 | 12: Druga glava ~ 12 / 12",
                    "The pages do not carry their section and the profile's numbering: " + Carried( sectioned.Layout.Pages.Select( page => page.Running ) ) );
                Check( PdfPageSource.Open( [ .. sectioned.Pdf ] ).GetPageLabels().SequenceEqual( [ "i", "10", "11", "12" ] ) && PdfPages( sectioned )[ 3 ].EndsWith( "Druga glava / Kraj. / Druga glava / 12 / 12", StringComparison.Ordinal )
                    && PdfPages( sectioned )[ 0 ].EndsWith( " / Prva глава / i / 12", StringComparison.Ordinal ),
                    "The PDF does not hold the page labels or the running text of the numbering: " + string.Join( " || ", PdfPages( sectioned ) ) );

                var skipped = await PrintOnA6( book, PrintProfileStating( ( "skipNumber", 1m ) ) ).ConfigureAwait( false );
                Check( skipped.Layout.Pages[ 0 ].Running == new PrintRunningPage( "", "", "" ) && !PdfPages( skipped )[ 0 ].Contains( title, StringComparison.Ordinal )
                    && PdfPages( skipped )[ 1 ].EndsWith( $" / {title} / 1", StringComparison.Ordinal ),
                    "A skipped page carries running matter, or the numbering did not start after it" );
                Check( sectioned.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "header", "chapter-title" ), ( "footer", "custom" ), ( "skipNumber", 1m ), ( "frontRoman", true ), ( "numberStart", 10m ) ) ).ConfigureAwait( false ) ).Pdf )
                       && plain.Layout.Findings.IsEmpty && sectioned.Layout.Findings.IsEmpty && PrintLeftBook( book, before ),
                    "The same running matter did not give the same PDF, was reported as a problem, or changed the book" );
            } ).ConfigureAwait( false );

        // Issue #459 ("offsets", "ensure no overflow", "Safe visual header/footer templates"): the header stands above the
        // text area and the footer below it, each at its offset; a header or footer without room in its margin is left
        // out and reported instead of being printed over the text; one wider than the text area and an unknown token
        // are reported; a page-number map, which has no defined form, is reported as not applied.
        await Test( "Headers and footers stand in the margins at their offsets, and one that does not fit, an unknown token or a page-number map is reported rather than printed over the text",
            async () =>
            {
                var near = await PrintOnA6( book, PrintProfileStating( ( "headerOffset", 2m ), ( "footerOffset", 2m ) ) ).ConfigureAwait( false );
                var far = await PrintOnA6( book, PrintProfileStating( ( "headerOffset", 5m ), ( "footerOffset", 5m ) ) ).ConfigureAwait( false );
                var text = near.Layout.Pages[ 0 ].TextRuns;
                var ( top, bottom ) = ( text.Min( run => run.Bounds.Top ), text.Max( run => run.Bounds.Top + run.Bounds.Height ) );
                const double threeMillimeters = 3 * 72 / 25.4;
                Check( Line( near, title ).Bottom <= top && Line( far, title ).Top >= 0 && Math.Abs( Line( near, title ).Top - Line( far, title ).Top - threeMillimeters ) < PrintMeasureTolerance,
                    $"The header does not stand above the text at its offset: {Line( near, title )} and {Line( far, title )} above {top}" );
                Check( Line( near, "1" ).Top >= bottom && Line( far, "1" ).Bottom <= near.Layout.Pages[ 0 ].HeightPoints && Math.Abs( Line( far, "1" ).Top - Line( near, "1" ).Top - threeMillimeters ) < PrintMeasureTolerance,
                    $"The footer does not stand below the text at its offset: {Line( near, "1" )} and {Line( far, "1" )} below {bottom}" );

                var crowded = await PrintOnA6( book, PrintProfileStating( ( "headerOffset", 30m ) ) ).ConfigureAwait( false );
                Check( crowded.Layout.Pages.All( page => page.Running is { Header: "", Footer.Length: > 0 } ) && !PdfPages( crowded )[ 0 ].Contains( title, StringComparison.Ordinal )
                    && crowded.Layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [ ( PrintFindingKind.RunningTextDoesNotFit, ErrorText.PrintRunningTextDoesNotFit ) ] ),
                    "A header without room in the margin was printed, or not reported" );

                var wide = await PrintOnA6( book, PrintProfileStating( ( "header", "custom" ), ( "headerText", string.Concat( Enumerable.Repeat( "Предугачко zaglavlje ", 8 ) ) + "{glava}" ), ( "pageMap", "1=i" ) ) ).ConfigureAwait( false );
                Check( wide.Layout.Findings.Select( finding => finding.Kind ).SequenceEqual( [ PrintFindingKind.RunningTokenUnknown, PrintFindingKind.PageMapNotApplied, PrintFindingKind.RunningTextDoesNotFit ] )
                       && wide.Layout.Findings[ 0 ].Message == ErrorText.Format( ErrorText.PrintRunningTokenUnknown, "{glava}" ) && wide.Layout.Findings[ 1 ].Message == ErrorText.PrintPageMapNotApplied
                       && PrintPagesText( wide.Layout ) == PrintPagesText( near.Layout ),
                    "A header wider than the text area, an unknown token and a page-number map were not reported: "
                    + string.Join( "; ", wide.Layout.Findings.Select( finding => finding.Kind ) ) );
                return;

                static ( double Top, double Bottom ) Line( PrintOutput output, string text )
                {
                    var page = PdfPageSource.Open( [ .. output.Pdf ] ).GetText( 0 );
                    var bounds = page.GetBounds( page.Text.LastIndexOf( text, StringComparison.Ordinal ), text.Length );
                    return ( bounds.Min( rectangle => rectangle.Y ), bounds.Max( rectangle => rectangle.Y + rectangle.Height ) );
                }
            } ).ConfigureAwait( false );
        return;

        static PrintRunningSettings Settings( params ( string Key, object Value )[] settings ) => PrintRunningSettings.Read( PrintProfileStating( settings ) );

        static string Carried( IEnumerable<PrintRunningPage> pages ) => string.Join( " | ", pages.Select( page => $"{page.Label}: {page.Header} ~ {page.Footer}" ) );

        static string[] PdfPages( PrintOutput output ) => [ .. Enumerable.Range( 0, output.Layout.PageCount ).Select( page => PdfPageSource.Open( [ .. output.Pdf ] ).GetText( page ).Text.Replace( "\n", " / ", StringComparison.Ordinal ) ) ];
    }
}

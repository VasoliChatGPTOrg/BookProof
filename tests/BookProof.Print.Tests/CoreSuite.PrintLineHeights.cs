using System.Globalization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The paragraph and CSS feedback of the print settings (#587, the follow-up of #448/#450): the minimum line height for
// the book's own elements and classes, escaped property names and colour shorthands under the filters, and the computed
// effect the inspector shows at each field.
internal sealed partial class CoreSuite
{
    /// <summary>A heading above a block of the book's own class with a line height of one, at a 10pt font, so that one em is ten points.</summary>
    private const string PrintTightCss = "h1 { font-size: 14pt; margin: 0; line-height: 20pt } div.tight { font-size: 10pt; line-height: 1 !important; margin: 0 }";

    private async Task PrintLineHeightChecks()
    {
        // Issue #587 ("address element/class-specific minimum line height"; "preserve author overrides"; "reset, invalid
        // ranges"): only a stated minimum raises the book's own line heights; each one below it is written as the minimum in
        // its own unit with its importance kept, one at or above it and one that comes from the parent stay as written, and
        // a value that is not relative to the font size is counted instead of guessed. Descriptors, comments and every other
        // declaration keep their text.
        await Test( "A stated minimum line height raises the book's own lower line heights in their unit and importance, and counts those it cannot compare",
            () =>
            {
                Check( PrintLineHeightFloor.Read( Stating() ) is null && PrintLineHeightFloor.Read( Stating( ( "minLeading", 0 ) ) ) is null
                    && PrintLineHeightFloor.Read( Stating( ( "minLeading", 150 ) ) ) == new PrintLineHeightFloor( 1.5m ),
                    "The default or a zero minimum raises the book, or a stated one is not a factor" );
                var floor = new PrintLineHeightFloor( 1.5m );
                ( string Value, PrintLineHeightComparison Comparison, string Written )[] values =
                [
                    ( "1", PrintLineHeightComparison.Raised, "1.5" ),
                    ( "100%", PrintLineHeightComparison.Raised, "150%" ),
                    ( "1.2EM", PrintLineHeightComparison.Raised, "1.5em" ),
                    ( ".9", PrintLineHeightComparison.Raised, "1.5" ),
                    ( "1.5", PrintLineHeightComparison.Kept, "1.5" ),
                    ( "200%", PrintLineHeightComparison.Kept, "200%" ),
                    ( "inherit", PrintLineHeightComparison.Kept, "inherit" ),
                    ( "9pt", PrintLineHeightComparison.NotCompared, "9pt" ),
                    ( "1rem", PrintLineHeightComparison.NotCompared, "1rem" ),
                    ( "normal", PrintLineHeightComparison.NotCompared, "normal" ),
                    ( "initial", PrintLineHeightComparison.NotCompared, "initial" ),
                    ( "var(--lh)", PrintLineHeightComparison.NotCompared, "var(--lh)" ),
                    ( "calc(1em + 1px)", PrintLineHeightComparison.NotCompared, "calc(1em + 1px)" ),
                    ( "-1", PrintLineHeightComparison.NotCompared, "-1" )
                ];
                foreach ( var ( value, comparison, written ) in values )
                {
                    Check( floor.Compare( value ) == ( comparison, written ), $"The minimum did not treat line height {value} as {comparison} {written}: {floor.Compare( value )}" );
                }

                const string css = "/* knjiga */ .tight { line-height: 1 !important } h1 { line-height:120% } blockquote { LINE-HEIGHT: 1.1em; color: red } .wide { line-height: 2 } "
                    + ".abs { line-height: 9pt } .short { font: 10pt/1 serif } .esc { l\\69ne-height: .8 } @font-face { line-height: 1 }";
                const string raised = "/* knjiga */ .tight { line-height: 1.5 !important } h1 { line-height:150% } blockquote { LINE-HEIGHT: 1.5em; color: red } .wide { line-height: 2 } "
                    + ".abs { line-height: 9pt } .short { font: 10pt/1 serif } .esc { l\\69ne-height: 1.5 } @font-face { line-height: 1 }";
                var policy = PrintStylePolicy.Read( Stating( ( "minLeading", 150 ) ) );
                var rewritten = policy.Stylesheet( css );
                Check( rewritten is { Text: raised, Raised: 4, NotRaised: 2, Removed: 0, Changed: true },
                    $"The book's line heights were not raised as written: {rewritten.Text} ({rewritten.Raised}/{rewritten.NotRaised})" );
                Check( PrintStylePolicy.Read( Stating() ).Stylesheet( css ) is { Text: css, Changed: false } && PrintStylePolicy.Read( Stating( ( "leading", 2 ) ) ).Stylesheet( css ).Text == css,
                    "A stylesheet changed without a stated minimum" );
                Check( PrintStylePolicy.Read( Stating( ( "minLeading", 150 ), ( "sourceCss", true ) ) ).InlineStyle( "color: red; line-height: 80%" )?.Text == "color: red; line-height: 150%",
                    "A style attribute's line height was not raised to the minimum" );

                foreach ( var invalid in new[] { - 1m, 301m } )
                {
                    var refused = false;
                    try
                    {
                        PrintProfiles.Set( Stating(), "minLeading", PrintSettingValue.Of( invalid ) );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, "A minimum line height outside its range was accepted: " + invalid );
                }

                Check( PrintStylePolicy.Read( PrintProfiles.Reset( Stating( ( "minLeading", 150 ) ), "minLeading" ) ).LineHeightFloor is null, "A reset minimum still raises the book" );
                return Task.CompletedTask;
            } );

        // Issue #587 ("review unsupported shorthand/escaped properties without silent source edits"): a filter takes out a
        // property written with escapes as the engine reads it, and a shorthand that would keep a colour the colour filter
        // takes out is counted unless shorthands are expanded into longhands that can be filtered.
        await Test( "The style filters match escaped property names as the engine reads them and count the shorthands that keep a filtered colour",
            () =>
            {
                const string css = "p { m\\61rgin: 4pt; \\63olor: red; background: red url(x.png); border: 1px solid red; padding: 2pt }";
                var filtered = PrintStylePolicy.Read( Stating( ( "filterMargins", true ), ( "filterColors", true ) ) ).Stylesheet( css );
                Check( filtered is { Text: "p {   background: red url(x.png); border: 1px solid red; padding: 2pt }", Removed: 2, NotFiltered: 2 },
                    $"Escaped names were not filtered or colour shorthands not counted: {filtered.Text} ({filtered.NotFiltered})" );
                var expanded = PrintStylePolicy.Read( Stating( ( "filterColors", true ), ( "expandCss", true ) ) ).Stylesheet( css );
                Check( expanded is { NotFiltered: 1, Expanded: 3 } && expanded.Text.Contains( "border-top-width: 1px; border-top-style: solid;", StringComparison.Ordinal )
                    && !expanded.Text.Contains( "border-top-color", StringComparison.Ordinal ),
                    $"An expanded border kept its colour or the background was not counted: {expanded.Text} ({expanded.NotFiltered})" );
                Check( PrintStylePolicy.Read( Stating( ( "filterMargins", true ) ) ).Stylesheet( css ).NotFiltered == 0, "A shorthand was counted without the colour filter" );
                return Task.CompletedTask;
            } );

        var book = await PrintBodyBook( PrintTightCss + " .abs { font-size: 10pt; line-height: 9pt }", "",
            $"<h1>Prored</h1><div class='tight' style='line-height: 2'>{PrintLatinParagraph} {PrintLatinParagraph} {PrintLatinParagraph}</div>" );

        // Issue #587 ("effective computed preview"; "sourceCss default review"): the inspector's status of the line height,
        // spacing and style settings carries what the print makes of them, computed by the same paragraph style and style
        // policy the print uses, with the style attributes that the default leaves out counted; the book is only read.
        await Test( "The inspector's status computes the print's line height, paragraph spacing and effect on the book's own styles with the print's own rules",
            () =>
            {
                var before = ResourceBytes( book );
                var author = PrintAuthorStyle.Read( book );
                Check( author.StyleAttributes is [ "line-height: 2" ] && author.Stylesheets.Length == 2 && PrintAuthorStyle.Read( [ PrintTightCss ] ).StyleAttributes.IsEmpty,
                    "The author style did not keep the book's stylesheets and style attributes" );

                var stated = Stating( ( "minLeading", 150 ), ( "leading", 1.2m ), ( "blankLine", true ), ( "blankLineSize", 0.8m ), ( "filterColors", true ) );
                Check( SettingStatus( stated, "leading", author ).Paragraph is { LineHeightRule: PrintLineHeightRule.Minimum, LineHeightAmount: 1.5m }
                    && SettingStatus( Stating( ( "exactLine", 13 ) ), "minLeading", author ).Paragraph is { LineHeightRule: PrintLineHeightRule.Exact, LineHeightAmount: 13m }
                    && SettingStatus( Stating(), "exactLine", PrintAuthorStyle.Read( [ "body { line-height: 1.6 }" ] ) ).Paragraph is { LineHeightRule: PrintLineHeightRule.Book, LineHeightAmount: 1.6m },
                    "The status does not compute the print's line height and its rule" );
                Check( SettingStatus( stated, "spaceAfter", author ).Paragraph is { Spacing: PrintParagraphSpacing.BlankLine, SpacingModeKey: "blankLine", BlankLineSize: 0.8m }
                    && SettingStatus( Stating( ( "noParaSpace", true ) ), "blankLineSize", author ).Paragraph is { Spacing: PrintParagraphSpacing.None, SpacingModeKey: "noParaSpace" }
                    && SettingStatus( stated, "align", author ).Paragraph is null && SettingStatus( stated, "leading", author ).BookStyles is null,
                    "The status does not compute the print's paragraph spacing for exactly the spacing settings: " + SettingStatus( stated, "spaceAfter", author ).Paragraph );

                // The class rule is raised, the absolute line heights of the heading and the class are not compared, and the
                // style attribute that the default leaves out is counted as left out rather than compared.
                Check( SettingStatus( stated, "minLeading", author ).BookStyles == new PrintStyleReview( 1, 2, 0, 1 )
                    && SettingStatus( PrintProfiles.Set( stated, "sourceCss", PrintSettingValue.Of( true ) ), "sourceCss", author ).BookStyles == new PrintStyleReview( 1, 2, 0, 0 )
                    && SettingStatus( Stating(), "filterColors", author ).BookStyles == new PrintStyleReview( 0, 0, 0, 1 ),
                    "The status does not count what the style policy does to the book's own styles: " + SettingStatus( stated, "minLeading", author ).BookStyles );
                Check( PrintLeftBook( book, before ), "Computing the status changed the book" );
                return Task.CompletedTask;
            } );

        // Issue #587 ("element/class-specific minimum line height"; "test !important specificity, reset, preview/PDF
        // parity"): on the laid-out page a class rule's important line height of one wins over the element's style attribute
        // and stays without a stated minimum, even under a stated leading; a stated minimum raises it and keeps it important,
        // so the attribute still loses; print-only CSS overrides it only with an important declaration of its own, as a later
        // stylesheet; a reset gives the book's line height back. The preview shows the PDF of the same layout, so equal
        // settings give equal bytes and a raised line changes them. The book keeps its bytes.
        await Test( "The minimum line height raises a class's own lower line height on the page with its importance kept, and the PDF follows the page model",
            async () =>
            {
                var before = ResourceBytes( book );
                ( PrintProfile Profile, double Gap, string What )[] cases =
                [
                    ( Stating(), 10, "the class's own important line height over its style attribute" ),
                    ( Stating( ( "leading", 2 ) ), 10, "the class's own line height under a stated leading of the body text" ),
                    ( Stating( ( "minLeading", 150 ) ), 15, "the stated minimum, still important over the style attribute" ),
                    ( Stating( ( "minLeading", 150 ), ( "extraCss", "div.tight { line-height: 1.8 }" ) ), 15, "the raised important rule over normal print-only CSS" ),
                    ( Stating( ( "minLeading", 150 ), ( "extraCss", "div.tight { line-height: 1.8 !important }" ) ), 18, "important print-only CSS as the later stylesheet" ),
                    ( PrintProfiles.Reset( Stating( ( "minLeading", 150 ) ), "minLeading" ), 10, "the book's line height after a reset" )
                ];
                foreach ( var ( profile, gap, what ) in cases )
                {
                    var gaps = PrintParagraphGaps( ( await Print( profile ) ).Layout );
                    Check( gaps.Count >= 3 && gaps.All( measured => Math.Abs( measured - gap ) < PrintMeasureTolerance ),
                        $"The lines are not apart by {what} ({gap}pt): {string.Join( " ", gaps.Select( measured => measured.ToString( "0.##", CultureInfo.InvariantCulture ) ) )}" );
                }

                var raised = await Print( Stating( ( "minLeading", 150 ) ) );
                var again = await Print( Stating( ( "minLeading", 150 ) ) );
                var kept = await Print( Stating() );
                Check( raised.Pdf.SequenceEqual( again.Pdf ) && !raised.Pdf.SequenceEqual( kept.Pdf ) && PrintPagesText( raised.Layout ) == PrintPagesText( again.Layout ),
                    "The PDF did not follow the page model: equal minimums gave different bytes or a raised line height the same" );

                // An absolute line height is not compared and stays on the page as the book states it.
                var absolute = await PrintBodyBook( PrintTightCss + " .abs { font-size: 10pt; line-height: 9pt }", "", $"<h1>Prored</h1><div class='abs'>{PrintLatinParagraph} {PrintLatinParagraph}</div>" );
                var gapsAbsolute = PrintParagraphGaps( ( await Print( Stating( ( "minLeading", 150 ) ), absolute ) ).Layout );
                Check( gapsAbsolute.Count >= 2 && gapsAbsolute.All( measured => Math.Abs( measured - 9 ) < PrintMeasureTolerance ),
                    "An absolute line height was changed by the minimum: " + string.Join( " ", gapsAbsolute ) );
                Check( PrintLeftBook( book, before ), "Laying the book out with a minimum line height changed the book" );
            } );
        return;

        static PrintProfile Stating( params ( string Key, object Value )[] values ) => PrintProfileStating( values );

        Task<PrintOutput> Print( PrintProfile profile, Book? source = null ) => PrintOnA6( source ?? book, PrintProfiles.Set( profile, "sourceCss", PrintSettingValue.Of( true ) ) );
    }
}

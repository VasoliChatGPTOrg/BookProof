using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The paragraph settings of a print profile (#448): leading, minimum and exact line height, alignment, indent, the
// space before and after a paragraph and the two spacing modes, as CSS for the engine and as measured on the page.
internal sealed partial class CoreSuite
{
    /// <summary>The body text of the measured book is 10pt, so one em is ten points and a leading factor is a tenth of the line distance.</summary>
    private const string PrintParagraphBase = "p { font-size: 10pt } h1 { font-size: 14pt; margin: 0; line-height: 20pt }";

    private const double PrintMeasureTolerance = 0.05;

    private async Task PrintParagraphChecks()
    {
        // Issue #448 ("define exact/min/normal precedence"; "preserve source unless overridden"; "precise physical/relative
        // units"): the exact line height wins over the leading and the minimum; otherwise the leading applies, raised to the
        // minimum. A stated value is an important user declaration, the default a normal one on the root element that the
        // book wins over, and a line height the book states is left to the book unless the profile states a higher minimum.
        await Test( "The exact line height wins over the minimum and the leading, and a book's own line height stays unless the profile states otherwise",
            () =>
            {
                var book = PrintAuthorStyle.Read( [ "body { line-height: 1.1 } p { margin-bottom: 1em; text-align: justify }" ] );
                ( PrintProfile Profile, PrintAuthorStyle Author, PrintLineHeightRule Rule, string? LineHeight, string Declares )[] cases =
                [
                    ( Stating(), PrintAuthorStyle.None, PrintLineHeightRule.Normal, "1.45", "html { line-height: 1.45 }" ),
                    ( Stating(), book, PrintLineHeightRule.Book, null, "" ),
                    ( Stating( ( "leading", 2 ) ), book, PrintLineHeightRule.Normal, "2", "body, p { line-height: 2 !important }" ),
                    ( Stating( ( "leading", 1.05 ) ), PrintAuthorStyle.None, PrintLineHeightRule.Minimum, "1.2", "body, p { line-height: 1.2 !important }" ),
                    ( Stating( ( "leading", 1.05 ), ( "minLeading", 0 ) ), PrintAuthorStyle.None, PrintLineHeightRule.Normal, "1.05", "body, p { line-height: 1.05 !important }" ),
                    ( Stating( ( "minLeading", 150 ) ), book, PrintLineHeightRule.Minimum, "1.5", "body, p { line-height: 1.5 !important }" ),
                    ( Stating( ( "minLeading", 105 ) ), book, PrintLineHeightRule.Book, null, "" ),
                    ( Stating( ( "minLeading", 200 ) ), PrintAuthorStyle.None, PrintLineHeightRule.Minimum, "2", "body, p { line-height: 2 !important }" ),
                    ( Stating( ( "exactLine", 14.5 ), ( "leading", 3 ), ( "minLeading", 300 ) ), book, PrintLineHeightRule.Exact, "14.5pt", "body, p { line-height: 14.5pt !important }" ),
                    ( Stating( ( "exactLine", 0 ), ( "leading", 1.5 ) ), book, PrintLineHeightRule.Normal, "1.5", "body, p { line-height: 1.5 !important }" )
                ];
                foreach ( var ( profile, author, rule, lineHeight, declares ) in cases )
                {
                    var style = PrintParagraphStyle.Read( profile, author );
                    Check( style.LineHeightRule == rule && style.LineHeight == lineHeight && style.Css.Contains( "line-height" ) == ( declares.Length > 0 ) && style.Css.StartsWith( declares, StringComparison.Ordinal ),
                        $"The line height of [{string.Join( ", ", profile.Values.Select( value => value.Key + "=" + value.Value ) )}] is not {rule} {lineHeight}: {style.LineHeightRule} {style.LineHeight} / {style.Css}" );
                }

                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #448 ("native direct controls and accurate engine mapping"; "mutually exclusive no-space/blank-line modes";
        // "reset and invalid ranges"): alignment, indent and spacing override the paragraph only where the profile states
        // them, an explicit zero included; the defaults yield to the book; either spacing mode wins over the stated space and
        // both together apply neither. A value outside a setting's range never reaches the style, and a reset inherits again.
        await Test( "Paragraph alignment, indent and spacing override the book only where the profile states them, and the two spacing modes exclude each other",
            () =>
            {
                var book = PrintAuthorStyle.Read( [ "body { line-height: 1.1 } p { margin-bottom: 1em; text-align: justify; text-indent: 12px }" ] );
                Check( PrintParagraphStyle.Read( Stating(), PrintAuthorStyle.None ) is { Spacing: PrintParagraphSpacing.Stated, SpacingModesConflict: false, Css: "html { line-height: 1.45 } p { margin-top: 0 } p { margin-bottom: 0.55em }" }, "The defaults are not normal declarations the book wins over" );
                Check( PrintParagraphStyle.Read( Stating(), book ).Css == "p { margin-top: 0 }", "A value the book states was declared again" );

                var stated = Stating( ( "align", "right" ), ( "indent", 24 ), ( "spaceBefore", 0 ), ( "spaceAfter", 1.25 ) );
                const string overrides = "p { text-align: right !important } p { text-indent: 24px !important } p { margin-top: 0 !important } p { margin-bottom: 1.25em !important }";
                Check( PrintParagraphStyle.Read( stated, book ).Css == overrides, "The stated paragraph values do not override the paragraph: " + PrintParagraphStyle.Read( stated, book ).Css );

                var none = PrintParagraphStyle.Read( PrintProfiles.Set( stated, "noParaSpace", PrintSettingValue.Of( true ) ), book );
                var blank = PrintParagraphStyle.Read( Stating( ( "blankLine", true ), ( "blankLineSize", 1.5 ), ( "spaceAfter", 3 ) ), book );
                var both = PrintParagraphStyle.Read( Stating( ( "blankLine", true ), ( "noParaSpace", true ), ( "spaceAfter", 3 ) ), book );
                Check( none is { Spacing: PrintParagraphSpacing.None, SpacingModesConflict: false } && none.Css.EndsWith( "p { margin-top: 0 !important } p { margin-bottom: 0 !important }", StringComparison.Ordinal )
                    && !none.Css.Contains( "1.25em", StringComparison.Ordinal ),
                    "No paragraph spacing did not win over the stated space: " + none.Css );
                Check( blank is { Spacing: PrintParagraphSpacing.BlankLine, SpacingModesConflict: false, Css: "p { margin-top: 0 !important } p { margin-bottom: 1.5em !important }" },
                    "A blank line between paragraphs is not its stated size: " + blank.Css );
                Check( both is { Spacing: PrintParagraphSpacing.Stated, SpacingModesConflict: true, Css: "p { margin-top: 0 } p { margin-bottom: 3em !important }" },
                    "Both spacing modes together did not leave the stated space and report the conflict: " + both.Css );

                foreach ( var ( key, value ) in new ( string, decimal )[]
                         {
                             ( "leading", 0.9m ),
                             ( "leading", 3.05m ),
                             ( "exactLine", - 1 ),
                             ( "exactLine", 60.5m ),
                             ( "minLeading", 301 ),
                             ( "indent", 81 ),
                             ( "spaceAfter", 3.1m ),
                             ( "blankLineSize", - 0.1m )
                         } )
                {
                    var refused = false;
                    try
                    {
                        PrintProfiles.Set( stated, key, PrintSettingValue.Of( value ) );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, $"A value outside the range of {key} was accepted: {value}" );
                }

                var reset = PrintParagraphStyle.SettingKeys.Aggregate( PrintProfiles.Set( stated, "exactLine", PrintSettingValue.Of( 12m ) ), PrintProfiles.Reset );
                Check( PrintParagraphStyle.Read( reset, book ) == PrintParagraphStyle.Read( Stating(), book ) && PrintSettingsAreKnown( PrintParagraphStyle.SettingKeys ),
                    "Resetting the paragraph settings did not give the book its own paragraphs back" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        var plain = await PrintStyleBook( PrintParagraphBase, "", "" ).ConfigureAwait( false );
        var styled = await PrintStyleBook( PrintParagraphBase + " body { line-height: 3 } p { margin: 0; text-indent: 0 }", "p { line-height: 2.5 }", " style='line-height: 1.6'" ).ConfigureAwait( false );

        await Test( "The baselines of a long paragraph are apart by the line height that the exact, minimum and leading settings decide, and a book's own line height is preserved",
            async () =>
            {
                ( Book Book, PrintProfile Profile, double First, double Second, string What )[] cases =
                [
                    ( plain, Stating(), 14.5, 14.5, "the default leading where the book states none" ),
                    ( styled, Stating(), 16, 25, "the book's own line heights, the style attribute before the paragraph rule" ),
                    ( styled, Stating( ( "leading", 2 ) ), 20, 20, "the stated leading over the book's rule and style attribute" ),
                    ( styled, Stating( ( "leading", 1.1 ) ), 12, 12, "the default minimum over a lower stated leading" ),
                    ( styled, Stating( ( "leading", 2 ), ( "minLeading", 300 ), ( "exactLine", 13.5 ) ), 13.5, 13.5, "the exact line height over the leading and the minimum" )
                ];
                foreach ( var ( book, profile, first, second, what ) in cases )
                {
                    var gaps = PrintParagraphGaps( ( await Print( book, profile ).ConfigureAwait( false ) ).Layout );
                    Check( gaps.Count >= 6 && Math.Abs( gaps[ 0 ] - first ) < PrintMeasureTolerance && Math.Abs( gaps[ ^ 1 ] - second ) < PrintMeasureTolerance,
                        $"The lines are not apart by {what} ({first}pt, {second}pt): {string.Join( " ", gaps.Select( gap => gap.ToString( "0.##", System.Globalization.CultureInfo.InvariantCulture ) ) )}" );
                }
            } ).ConfigureAwait( false );

        // Issue #448 ("mutually exclusive no-space/blank-line modes"; "precise physical/relative units"; "preview and PDF
        // equality"): the space between two paragraphs on the page is the stated space, none, or one blank line of the
        // stated size in em of the 10pt text; the indent is its pixels in points; the page model and the PDF come from the
        // same layout, so equal settings give equal bytes and a changed setting changes both. The book keeps its bytes.
        await Test( "The space between paragraphs, the blank line and the indent measure as stated on the page, both spacing modes together are a finding, and the PDF follows the page model",
            async () =>
            {
                var before = ResourceBytes( styled );
                var exact = ( "exactLine", ( object ) 12 );
                ( Book Book, PrintProfile Profile, double Space, string What )[] cases =
                [
                    ( plain, Stating( exact ), 5.5, "the default space after a paragraph where the book states none" ),
                    ( styled, Stating( exact ), 0, "the book's own paragraph margins" ),
                    ( styled, Stating( exact, ( "spaceAfter", 1 ), ( "spaceBefore", 0.5 ) ), 10, "the stated space, with adjoining margins collapsed to the larger" ),
                    ( plain, Stating( exact, ( "spaceAfter", 2 ), ( "noParaSpace", true ) ), 0, "no paragraph spacing over the stated space" ),
                    ( styled, Stating( exact, ( "blankLine", true ), ( "blankLineSize", 1.2 ) ), 12, "one blank line of the stated size" )
                ];
                foreach ( var ( book, profile, space, what ) in cases )
                {
                    var gaps = PrintParagraphGaps( ( await Print( book, profile ).ConfigureAwait( false ) ).Layout );
                    Check( gaps.Count( gap => Math.Abs( gap - 12 ) < PrintMeasureTolerance ) == gaps.Count - ( space > 0 ? 1 : 0 ) && Math.Abs( gaps.Max() - 12 - space ) < PrintMeasureTolerance,
                        $"The paragraphs are not apart by {what} ({space}pt): {string.Join( " ", gaps.Select( gap => gap.ToString( "0.##", System.Globalization.CultureInfo.InvariantCulture ) ) )}" );
                }

                var both = await Print( styled, Stating( exact, ( "blankLine", true ), ( "noParaSpace", true ) ) ).ConfigureAwait( false );
                var neither = await Print( styled, Stating( exact ) ).ConfigureAwait( false );
                Check( both.Layout.Findings is [ { Kind: PrintFindingKind.ParagraphSpacingModesConflict } conflict ] && conflict.Message == ErrorText.PrintParagraphSpacingModesConflict
                    && PrintPagesText( both.Layout ) == PrintPagesText( neither.Layout ) && neither.Layout.Findings.IsEmpty,
                    "Both spacing modes together were not a finding that leaves the paragraphs as stated" );

                var indented = PrintParagraphLines( ( await Print( styled, Stating( exact, ( "indent", 30 ), ( "align", "left" ) ) ).ConfigureAwait( false ) ).Layout );
                Check( Math.Abs( indented[ 0 ].Left - indented[ 1 ].Left - 22.5 ) < PrintMeasureTolerance,
                    $"A first-line indent of 30px is not 22.5pt on the page: {indented[ 0 ].Left - indented[ 1 ].Left}" );
                var right = PrintParagraphLines( ( await Print( styled, Stating( exact, ( "align", "right" ) ) ).ConfigureAwait( false ) ).Layout );
                var left = PrintParagraphLines( neither.Layout );
                Check( right.Select( line => line.Right ).Distinct().Count() == 1 && left.Select( line => line.Left ).Distinct().Count() == 1 && right[ ^ 1 ].Left > left[ ^ 1 ].Left + 1,
                    "Right alignment did not set every line of the paragraphs against the right margin" );

                var again = await Print( styled, Stating( exact, ( "blankLine", true ), ( "noParaSpace", true ) ) ).ConfigureAwait( false );
                Check( again.Pdf.SequenceEqual( both.Pdf ) && !both.Pdf.SequenceEqual( ( await Print( styled, Stating( exact, ( "blankLine", true ) ) ).ConfigureAwait( false ) ).Pdf ),
                    "The PDF did not follow the page model: equal paragraph settings gave different bytes or a changed setting the same" );
                Check( SameResources( styled, before ) && styled.Documents.All( document => !document.Dirty ), "Laying the book out with paragraph settings changed the book" );
            } ).ConfigureAwait( false );
        return;

        static PrintProfile Stating( params ( string Key, object Value )[] values ) => PrintProfileStating( values );

        // Issue #448 ("test long paragraphs and measurements"; "accurate engine mapping"; "no loss of author block
        // structure, preserve source unless overridden"): the distances between the baselines of a long paragraph on the
        // laid-out page are the line height the settings decide, in points, against a book that states its own.
        static Task<PrintOutput> Print( Book source, PrintProfile profile ) => PrintOnA6( source, PrintProfiles.Set( profile, "sourceCss", PrintSettingValue.Of( true ) ) );
    }

    /// <summary>The print of a book on A6 paper with the profile's other settings.</summary>
    private static Task<PrintOutput> PrintOnA6( Book source, PrintProfile profile ) =>
        BookPrintService.RenderAsync( BookSnapshot.Capture( source ), PrintProfiles.Set( profile, "paper", PrintSettingValue.Of( "A6" ) ) );

    /// <summary>The print of a book on A6 paper with one stated line height and no space between paragraphs, so that lines can be counted and measured.</summary>
    private static Task<PrintOutput> PrintLinesOnA6( Book source, ( string Key, object Value ) lineHeight, ( string Key, object Value )[] settings ) =>
        PrintOnA6( source, PrintProfileStating( [ lineHeight, ( "noParaSpace", true ), .. settings ] ) );

    /// <summary>Whether the registry defines every one of the settings a style reads.</summary>
    private static bool PrintSettingsAreKnown( ImmutableArray<string> keys ) => keys.All( key => PrintSettingRegistry.Find( key ) is not null );

    /// <summary>A profile that states the given settings: a toggle for a flag, a choice or text for a string, a number otherwise.</summary>
    private static PrintProfile PrintProfileStating( params ( string Key, object Value )[] values ) => values.Aggregate( PrintProfiles.Create( "pasusi", "Pasusi" ),
        ( profile, entry ) => PrintProfiles.Set( profile,
            entry.Key,
            entry.Value switch
            {
                bool flag => PrintSettingValue.Of( flag ),
                string text => PrintSettingValue.Of( text ),
                _ => PrintSettingValue.Of( Convert.ToDecimal( entry.Value, System.Globalization.CultureInfo.InvariantCulture ) )
            } ) );

    /// <summary>The lines of the two paragraphs on the first page, below the one-line heading: baseline and the left and right edge of the text, in points.</summary>
    private static List<( double Baseline, double Left, double Right )> PrintParagraphLines( PrintLayout layout ) =>
    [
        .. layout.Pages[ 0 ].TextRuns
            .GroupBy( run => Math.Round( run.Baseline, 1 ) )
            .OrderBy( line => line.Key )
            .Skip( 1 )
            .Select( line => ( line.Key, Math.Round( line.Min( run => run.Bounds.Left ), 1 ), Math.Round( line.Max( run => run.Bounds.Left + run.Bounds.Width ), 1 ) ) )
    ];

    /// <summary>The distances between the baselines of consecutive paragraph lines on the first page, in points.</summary>
    private static List<double> PrintParagraphGaps( PrintLayout layout )
    {
        var lines = PrintParagraphLines( layout );
        return [ .. lines.Zip( lines.Skip( 1 ), ( upper, lower ) => lower.Baseline - upper.Baseline ) ];
    }
}

using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The print-only CSS cascade, filters and extra stylesheet of a print profile (#450): what the profile's CSS settings do
// to the book's own styles on the way to the page, without changing the book.
public sealed partial class CoreSuite
{
    private const string PrintStyleChapter = "OEBPS/glava.xhtml", PrintStyleSheet = "OEBPS/knjiga.css";
    // Issue #450 (mockup fields sourceCss, filterFonts/Margins/Padding/Floats/Colors, otherCss, expandCss; "explicit
    // scope"): a profile's CSS settings read as one policy that takes properties out by their name alone; a listed name
    // that is no property name takes no part and is reported.
    [ Fact( DisplayName = "A print profile's CSS settings read as one policy that filters properties by name and reports listed names that are no properties" ) ]
    public void ProfileCss()
    {
        var defaults = PrintStylePolicy.Read( PrintProfiles.Create( "p", "P" ) );
        Assert.True( defaults is { KeepsInlineStyles: false, Filters: PrintStyleFilters.None, ExpandsShorthands: false, ChangesDeclarations: false, OtherProperties.IsEmpty: true }, "A profile that states nothing does not read as the registry's defaults" );
        var profile = PrintStyleProfile( ( "sourceCss", true ),
            ( "filterFonts", true ),
            ( "filterMargins", true ),
            ( "filterPadding", true ),
            ( "filterFloats", true ),
            ( "filterColors", true ),
            ( "expandCss", true ) );
        profile = PrintProfiles.Set( profile, "otherCss", PrintSettingValue.Of( "Text-Indent, letter-spacing;--Accent  9px url(x)" ) );
        var policy = PrintStylePolicy.Read( profile );
        Assert.True( policy is { KeepsInlineStyles: true, ExpandsShorthands: true, ChangesDeclarations: true, Filters: ( PrintStyleFilters.Fonts | PrintStyleFilters.Margins | PrintStyleFilters.Padding | PrintStyleFilters.Floats | PrintStyleFilters.Colors ) }
            && policy.OtherProperties.SequenceEqual( [ "text-indent", "letter-spacing", "--Accent" ] )
            && policy.UnusableProperties.SequenceEqual( [ "9px", "url(x)" ] ),
            "The policy does not state the profile's settings: " + string.Join( ",", policy.OtherProperties ) + " / " + string.Join( ",", policy.UnusableProperties ) );
        string[] removed = [ "font", "FONT-SIZE", "font-family", "margin", "margin-left", "padding-top", "float", "clear", "color", "background-color", "border-top-color", "text-indent", "--Accent" ];
        string[] kept = [ "line-height", "fontsize", "border", "border-top-width", "background", "text-align", "--accent", "colorful", "display" ];
        Assert.True( removed.All( policy.Removes )
            && !kept.Any( policy.Removes ),
            "A property was filtered that no filter names, or one was kept: " + string.Join( ",", removed.Where( name => !policy.Removes( name ) ).Concat( kept.Where( policy.Removes ) ) ) );
        Assert.True( !PrintStylePolicy.KeepEverything.Removes( "color" )
            && PrintStylePolicy.KeepEverything.KeepsInlineStyles, "The policy that keeps everything filters something" );
    }

    // Issue #450 ("property filters ... without unrelated semantic changes; preserve ... byte identity"; "inline/external
    // CSS"): a filtered stylesheet is the book's text without exactly the filtered declarations. Comments, strings that
    // hold braces and semicolons, unknown properties, at-rules and spacing stay as written; the descriptors of
    // @font-face and @page are not element styles and are never filtered.
    [ Fact( DisplayName = "A filtered stylesheet loses exactly the filtered declarations and keeps every other character, including descriptors of @font-face and @page" ) ]
    public void FilteredStylesheet()
    {
        const string css = "@charset \"utf-8\";\n/* p { color: red } */\n@font-face { font-family: \"Knjiga\"; src: url(fonts/k.woff2) }\n" + "p, li::before { content: \"}; color: red\" ; COLOR : Red !important; text-indent: 1em;font-size:11pt }\n" + "@media print { h1 { margin: 0 auto; float: left; break-before: page } }\n@page :left { margin: 2cm; color: black }\nq { quotes: '«' '»'; background-color: #fff";
        var policy = new PrintStylePolicy( true, PrintStyleFilters.Fonts | PrintStyleFilters.Margins | PrintStyleFilters.Floats | PrintStyleFilters.Colors, "", false );
        var filtered = policy.Stylesheet( css );
        const string expected = "@charset \"utf-8\";\n/* p { color: red } */\n@font-face { font-family: \"Knjiga\"; src: url(fonts/k.woff2) }\n" + "p, li::before { content: \"}; color: red\" ;  text-indent: 1em; }\n" + "@media print { h1 {   break-before: page } }\n@page :left { margin: 2cm; color: black }\nq { quotes: '«' '»'; ";
        Assert.True( filtered is { Removed: 5, Expanded: 0, NotExpanded: 0, Changed: true, Text: expected }, "The filtered stylesheet is not the source without the filtered declarations: " + filtered.Text );
        var untouched = new PrintStylePolicy( true, PrintStyleFilters.Padding, "widows", false ).Stylesheet( css );
        Assert.True( untouched is { Changed: false }
            && !ReferenceEquals( untouched.Text, css )
            && untouched.Text == css, "A stylesheet no filter names was changed" );
        Assert.True( ReferenceEquals( PrintStylePolicy.KeepEverything.Stylesheet( css ).Text, css ), "A policy that changes nothing did not hand the stylesheet back as it is" );
    }

    // Issue #450 (mockup field sourceCss "Preserve source inline styles"; "inline/external CSS, filtering"): style
    // attributes take part only where the profile keeps them, then without the filtered declarations; an attribute
    // with nothing left is dropped.
    [ Fact( DisplayName = "Style attributes take part in a print only where the profile keeps them, without the filtered declarations" ) ]
    public void StyleAttributes()
    {
        const string style = "color: red; font: italic 12pt/1.2 'A; B', serif ;margin-left:2em;text-align:center";
        Assert.True( new PrintStylePolicy( false, PrintStyleFilters.None, "", false ).InlineStyle( style ) is null, "A profile that does not keep style attributes kept one" );
        Assert.True( PrintStylePolicy.KeepEverything.InlineStyle( style ) is { Changed: false, Text: style }, "A kept style attribute was rewritten" );
        var filtered = new PrintStylePolicy( true, PrintStyleFilters.Fonts | PrintStyleFilters.Colors, "", false ).InlineStyle( style );
        Assert.NotNull( filtered );
        Assert.True( filtered is { Removed: 2, Text: " margin-left:2em;text-align:center" }, "The filtered style attribute is not the source without the filtered declarations: " + filtered.Text );
        Assert.True( new PrintStylePolicy( true, PrintStyleFilters.Colors, "", false ).InlineStyle( " color : red ; " ) is null, "A style attribute with nothing left was kept" );
    }

    // Issue #417 ("SVG and MathML according to documented capabilities"; "never drop unsupported content silently") with #450 (mockup field sourceCss
    // "Preserve source inline styles"): drawing programs write every colour and line into style attributes, which the default leaves out, so their drawings
    // printed black; a size of the text is no size in the coordinates of a drawing.
    [ Theory( DisplayName = "A drawing keeps the styles it states itself whatever the profile makes of the styles of the text" ) ]
    [ InlineData( "<rect width='90' height='40' style='fill: #c00; stroke: #00c; stroke-width: 4'/><text x='5' y='30' style='font-size: 12px; fill: #fff'>Crtež</text>" ) ]
    [ InlineData( "<style>.st0 { fill: #c00; stroke: #00c; stroke-width: 4 } .st1 { font-size: 12px; fill: #fff }</style><rect class='st0' width='90' height='40'/><text class='st1' x='5' y='30'>Crtež</text>" ) ]
    public async Task StylesOfDrawings( string drawing )
    {
        var profile = PrintProfileStating( ( "size", 16 ), ( "filterColors", true ), ( "filterFonts", true ) );
        var ( attributes, _ ) = await Print( "stroke-linejoin='round'", "<rect width='90' height='40' fill='#c00' stroke='#00c' stroke-width='4'/><text x='5' y='30' font-size='12px' fill='#fff'>Crtež</text>" );
        var ( styles, drawn ) = await Print( "style='stroke-linejoin: round'", drawing );

        Assert.Equal( attributes.Pdf.AsSpan(), styles.Pdf.AsSpan() );
        Assert.Equal( [ "color: red" ], PrintAuthorStyle.Read( drawn, cancellationToken: TestContext.Current.CancellationToken ).StyleAttributes );
        return;

        async Task<( PrintOutput Output, Book Book )> Print( string root, string content )
        {
            var book = await PrintBodyBook( "", "", $"<p style='color: red'>Tekst</p><svg xmlns='http://www.w3.org/2000/svg' width='100' height='50' viewBox='0 0 100 50' {root}>{content}</svg>" );
            return ( await PrintOnA6( book, profile ), book );
        }
    }

    // Issue #450 (mockup field expandCss; "shorthand expansion without unrelated semantic changes ... exact errors and
    // unsupported rules"): with expansion a box shorthand is written as its longhands, with the initial value for a part
    // it leaves out and its importance on each, so a filter can take out one side or part. A value that cannot be split
    // with certainty is kept and counted; shorthands this reader does not know are kept as written.
    [ Fact( DisplayName = "Expanded box shorthands are written as their longhands so a filter takes out one part, and a value that cannot be split is kept and counted" ) ]
    public void BoxShorthands()
    {
        var expand = new PrintStylePolicy( true, PrintStyleFilters.None, "", true );
        Assert.True( expand.InlineStyle( "margin: 1em 2em 3em" )!.Text == "margin-top: 1em; margin-right: 2em; margin-bottom: 3em; margin-left: 2em"
            && expand.InlineStyle( "padding:0 calc( 1em + 2px )!important;" )!.Text == "padding-top: 0 !important; padding-right: calc( 1em + 2px ) !important; padding-bottom: 0 !important; padding-left: calc( 1em + 2px ) !important;", "A four-sided shorthand was not written as its four sides: " + expand.InlineStyle( "padding:0 calc( 1em + 2px )!important;" )!.Text );
        Assert.True( expand.InlineStyle( "border-bottom: solid" )!.Text == "border-bottom-width: medium; border-bottom-style: solid; border-bottom-color: currentcolor"
            && expand.InlineStyle( "outline: rgb(1, 2, 3) 2px dotted" )!.Text == "outline-width: 2px; outline-style: dotted; outline-color: rgb(1, 2, 3)", "A line shorthand was not written with the initial value of the parts it leaves out" );
        var colors = new PrintStylePolicy( true, PrintStyleFilters.Colors, "margin-left", true );
        var filtered = colors.Stylesheet( "p { border: 1px solid red; margin: 0 2em; color: blue }" );
        Assert.True( filtered is { Removed: 6, Expanded: 2, NotExpanded: 0, Text: "p { border-top-width: 1px; border-top-style: solid; border-right-width: 1px; border-right-style: solid; " + "border-bottom-width: 1px; border-bottom-style: solid; border-left-width: 1px; border-left-style: solid; margin-top: 0; margin-right: 2em; margin-bottom: 0;  }" }, "A filter did not take one part out of an expanded shorthand: " + filtered.Text );
        Assert.True( new PrintStylePolicy( true, PrintStyleFilters.Colors, "", false ).Stylesheet( "p { border: 1px solid red }" ) is { Changed: false }, "A shorthand was split although the profile does not expand shorthands" );
        var uncertain = expand.Stylesheet( "p { margin: var(--gap) 0; border: thin thick; padding: 1px 2px 3px 4px 5px; font: 12pt serif; background: red }" );
        Assert.True( uncertain is { Expanded: 0, NotExpanded: 3, Removed: 0, Changed: false }
            && uncertain.Text.Contains( "margin: var(--gap) 0; border: thin thick; padding: 1px 2px 3px 4px 5px; font: 12pt serif", StringComparison.Ordinal ), "A value that cannot be split with certainty was split or not counted: " + uncertain );
    }

    // Issue #450 (mockup field extraCss "No URL/import"; "no external fetch or script ... exact errors and unsupported
    // rules"): print-only CSS is used as written except for the parts that would load or run something or that it does
    // not take, each reported with its line; CSS that does not close is not used at all.
    [ Fact( DisplayName = "Print-only CSS is used as written without the parts that would load or run something, each reported with its line" ) ]
    public void PrintOnlyStyles()
    {
        const string safe = "/* naslovi */\nh1, h2 { break-after: avoid; content: \"url(x) \\201C\" }\n@media print { p { orphans: 3 } }\n@page :first { margin-top: 3cm; @top-center { content: none } }\n" + "@supports ( hyphens: auto ) { p { hyphens: auto } }";
        Assert.True( PrintExtraCss.Read( safe ) is { Problems.IsEmpty: true, Css: safe }
            && PrintExtraCss.Read( "  \n" ) is { Css: "", Problems.IsEmpty: true }, "Safe print-only CSS was changed or reported" );
        const string mixed = "@import url(\"http://example.com/a.css\");\np { color: red;\n  background: URL( 'http://example.com/a.png' ) no-repeat;\n  width: expression( alert(1) ); text-indent: 0 }\n" + "@font-face { font-family: X; src: url(x.woff) }\nh1 { behavior: none; b\\61 ckground: red; list-style: \\75rl(x); margin: 0 }\n@namespace svg url(http://www.w3.org/2000/svg);\n" + "@media print { @import 'b.css'; li { list-style-image: image-set( 'a.png' 1x ) } }";
        var read = PrintExtraCss.Read( mixed );
        Assert.True( read.Css == "\np { color: red;\n  \n   text-indent: 0 }\n\nh1 {    margin: 0 }\n\n@media print {  li {  } }", "The parts that load or run something were not exactly the parts taken out: " + read.Css );
        Assert.True( read.Problems.Select( problem => ( problem.Kind, problem.Line ) ).SequenceEqual( [ ( PrintStyleProblemKind.Import, 1 ),
            ( PrintStyleProblemKind.Resource, 3 ),
            ( PrintStyleProblemKind.Script, 4 ),
            ( PrintStyleProblemKind.UnsupportedRule, 5 ),
            ( PrintStyleProblemKind.Script, 6 ),
            ( PrintStyleProblemKind.Script, 6 ),
            ( PrintStyleProblemKind.Script, 6 ),
            ( PrintStyleProblemKind.UnsupportedRule, 7 ),
            ( PrintStyleProblemKind.Import, 8 ),
            ( PrintStyleProblemKind.Resource, 8 ) ] )
            && read.Problems[ 0 ].Message == ErrorText.Format( PrintModelText.PrintOnlyCssImportRefused, 1 )
            && read.Problems[ 1 ].Message == ErrorText.Format( PrintModelText.PrintOnlyCssResourceRefused, 3, "background" )
            && read.Problems[ 2 ].Message == ErrorText.Format( PrintModelText.PrintOnlyCssScriptRefused, 4, "width" )
            && read.Problems[ 3 ].Message == ErrorText.Format( PrintModelText.PrintOnlyCssRuleNotSupported, 5, "@font-face" ),
            "The refused parts were not each reported with their kind, line and reason: " + string.Join( " | ", read.Problems.Select( problem => problem.Kind + "@" + problem.Line ) ) );
        foreach ( var open in new[]
        {
            "p { color: red",
            "p { content: \"a }",
            "/* p { }",
            "p { width: calc( 1px }",
            "p { } }"
        }

        )
        {
            Assert.True( PrintExtraCss.Read( open ) is { Css: "", Problems: [ { Kind: PrintStyleProblemKind.NotClosed } problem ] }
                && problem.Message == PrintModelText.PrintOnlyCssNotClosed, "Print-only CSS that does not close was used: " + open );
        }

        var profile = PrintProfiles.Set( PrintProfiles.Create( "p", "P" ), "extraCss", PrintSettingValue.Of( "p { orphans: 2 }" ) );
        Assert.True( PrintExtraCss.Read( profile ).Css == "p { orphans: 2 }"
            && PrintExtraCss.Read( PrintProfiles.Create( "q", "Q" ) ) == PrintExtraCss.None, "The print-only CSS of a profile was not read from its setting" );
    }

    // #658, #446 and #591. Preview and output share the engine's PDFs, dimensions and page text without loading a window.
    [ Fact( DisplayName = "Print artifacts expose the rendered pages for preview and comparison" ) ]
    public async Task ArtifactStyles()
    {
        // Issue #450 ("Safe output-only CSS cascade/filters ... preserve EPUB resources"; "test cascade, specificity,
        // inline/external CSS, filtering and byte identity"): the print engine lays the book out as if its style
        // attributes, style elements and linked stylesheets were the filtered ones and the print-only CSS came last, while
        // the book itself keeps every byte. Each expectation is the layout of a book written that way by hand.
        var book = await PrintStyleBook( "p { font-size: 9pt; margin: 0 } h1 { color: #333 }", "h1 { margin-top: 40pt; font-size: 14pt }", " style='font-size: 22pt; margin-left: 30pt'" );
        var artifacts = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintStyleProfile(), CancellationToken.None );
        // #702. A new layout can find the source of the page currently in view.
        Assert.Equal( artifacts.PageCount, artifacts.PageSources.Length );
        var position = Assert.IsType<PrintPosition>( artifacts.PageSources.SelectMany( sources => sources ).FirstOrDefault() );
        Assert.Contains( position, artifacts.PageSources[ artifacts.PageFor( position )!.Value ] );
        var page = artifacts.UnitSize( PrintPreviewSurface.Pages );
        Assert.True( artifacts.PageCount > 0 && artifacts.PageTexts.Length == artifacts.PageCount, "Missing comparison pages" );
        Assert.True( page is { Width: > 0, Height: > 0 }, "Missing preview dimensions" );
        Assert.True( !artifacts.PagesPdf.IsEmpty
            && artifacts.Pdf( PrintPreviewSurface.Pages ) == artifacts.PagesPdf, "Preview did not use the rendered pages" );
        Assert.True( artifacts.Pdf( PrintPreviewSurface.Sheets ) == artifacts.SheetsPdf, "Preview did not use the imposed sheets" );
    }

    [ Fact( DisplayName = "A print lays the book out with the filtered style attributes, style elements and linked stylesheets, and leaves the book's bytes unchanged" ) ]
    public async Task BookLayout()
    {
        // Issue #450 ("Safe output-only CSS cascade/filters ... preserve EPUB resources"; "test cascade, specificity,
        // inline/external CSS, filtering and byte identity"): the print engine lays the book out as if its style
        // attributes, style elements and linked stylesheets were the filtered ones and the print-only CSS came last, while
        // the book itself keeps every byte. Each expectation is the layout of a book written that way by hand.
        var book = await PrintStyleBook( "p { font-size: 9pt; margin: 0 } h1 { color: #333 }", "h1 { margin-top: 40pt; font-size: 14pt }", " style='font-size: 22pt; margin-left: 30pt'" );
        var before = ResourceBytes( book );
        var keep = PrintStyleProfile( ( "sourceCss", true ) );
        var plain = await Pages( book, PrintStyleProfile() );
        var kept = await Pages( book, keep );
        Assert.True( plain == await Pages( await PrintStyleBook( "p { font-size: 9pt; margin: 0 } h1 { color: #333 }", "h1 { margin-top: 40pt; font-size: 14pt }", "" ), keep ), "A profile that does not keep style attributes did not lay the book out without them" );
        Assert.True( kept != plain, "Keeping style attributes laid the book out as without them" );
        var filtered = await Pages( book, PrintStyleProfile( ( "sourceCss", true ), ( "filterFonts", true ), ( "filterMargins", true ) ) );
        Assert.True( filtered == await Pages( await PrintStyleBook( "p {   } h1 { color: #333 }", "h1 {   }", " style=''" ), keep )
            && filtered != kept
            && filtered != plain, "The font and margin filters did not apply to the style attribute, the style element and the linked stylesheet alike" );
        Assert.True( SameResources( book, before )
            && book.Documents.All( document => !document.Dirty ), "Laying the book out with style filters changed the book" );
    }

    [ Fact( DisplayName = "Print-only CSS applies after the book's stylesheets, loads nothing, and each unused part and ignored filter name is a finding of the layout" ) ]
    public async Task PrintCssPrecedence()
    {
        // Issue #450 ("Safe output-only CSS cascade/filters ... preserve EPUB resources"; "test cascade, specificity,
        // inline/external CSS, filtering and byte identity"): the print engine lays the book out as if its style
        // attributes, style elements and linked stylesheets were the filtered ones and the print-only CSS came last, while
        // the book itself keeps every byte. Each expectation is the layout of a book written that way by hand.
        var book = await PrintStyleBook( "p { font-size: 9pt; margin: 0 } h1 { color: #333 }", "h1 { margin-top: 40pt; font-size: 14pt }", " style='font-size: 22pt; margin-left: 30pt'" );
        var extra = PrintProfiles.Set( PrintStyleProfile(), "extraCss", PrintSettingValue.Of( "p { font-size: 15pt }\n@import url('http://example.com/a.css');\nh1 { background: url(http://example.com/a.png) }" ) );
        extra = PrintProfiles.Set( extra, "otherCss", PrintSettingValue.Of( "widows, 12px" ) );
        var layout = ( await BookPrintService.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), extra, cancellationToken: TestContext.Current.CancellationToken ) ).Layout;
        var expected = await Pages( await PrintStyleBook( "p { font-size: 9pt; margin: 0 } h1 { color: #333 }", "h1 { margin-top: 40pt; font-size: 14pt } p { font-size: 15pt }", "" ), PrintStyleProfile( ( "sourceCss", true ) ) );
        Assert.True( PrintPagesText( layout ) == expected, "The print-only CSS did not win over the book's stylesheets as a later stylesheet does" );
        Assert.True( layout.Findings.Select( reported => ( reported.Kind, reported.Message ) ).SequenceEqual( [ ( PrintFindingKind.StyleFilterNameIgnored, ErrorText.Format( PrintModelText.PrintStylePropertyNameNotValid, "12px" ) ),
            ( PrintFindingKind.PrintOnlyCssNotUsed, ErrorText.Format( PrintModelText.PrintOnlyCssImportRefused, 2 ) ),
            ( PrintFindingKind.PrintOnlyCssNotUsed, ErrorText.Format( PrintModelText.PrintOnlyCssResourceRefused, 3, "background" ) ) ] ),
            "The unused parts were not the layout's only findings, so something was loaded or went unreported: " + string.Join( " | ", layout.Findings.Select( reported => reported.Kind + ": " + reported.Message ) ) );
        var uncertain = ( await BookPrintService.RenderAsync( BookSnapshot.Capture( await PrintStyleBook( "p { margin: var(--gap) 0 }", "", "" ), ct: TestContext.Current.CancellationToken ), PrintStyleProfile( ( "expandCss", true ) ), cancellationToken: TestContext.Current.CancellationToken ) ).Layout;
        Assert.True( uncertain.Findings is [ { Kind: PrintFindingKind.ShorthandNotExpanded, DocumentPath: PrintStyleSheet } finding ]
            && finding.Message == ErrorText.Format( PrintText.PrintShorthandsNotExpanded, 1, PrintStyleSheet ),
            "A shorthand that could not be expanded was not reported once with its stylesheet: " + string.Join( " | ", uncertain.Findings.Select( item => item.Kind + ": " + item.Message ) ) );
    }

    // Issue #417 (input device profile; V17 mockup field inputProfile "Legacy interpretation of device-relative units";
    // "physical units"; "no author EPUB changes"): a stated source device reads the pixel lengths of the book's stylesheets
    // and kept style attributes as its own pixels, so a 200px margin of a 200 ppi device is one inch, laid out as 96 CSS
    // pixels; quoted text and url() stay as written, and the reference device or no stated device keeps CSS pixels.
    [ Fact( DisplayName = "A stated input device reads the book's pixel lengths as its own pixels for the print, and the reference device keeps CSS pixels" ) ]
    public async Task InputDevice()
    {
        var device = PrintProfiles.Set( PrintStyleProfile( ( "sourceCss", true ) ), PrintSourcePixels.SettingKey, PrintSettingValue.Of( "hanlinv5" ) );
        var reference = PrintProfiles.Set( PrintStyleProfile(), PrintSourcePixels.SettingKey, PrintSettingValue.Of( PrintSourcePixels.ReferenceDeviceId ) );
        var policy = PrintStylePolicy.Read( device );
        Assert.True( policy is { SourcePixels.PixelsPerInch: 200, ChangesDeclarations: true }
            && PrintStylePolicy.Read( reference ).SourcePixels is null
            && PrintStylePolicy.Read( PrintStyleProfile() ).SourcePixels is null, "The input device was not read as the resolution of the book's pixels, or the reference device changed them" );
        Assert.True( policy.Stylesheet( "p { margin-left: 200PX; content: \"10px\"; background: url(a10px.png) 50px 0; text-indent: -.5px } h1 { font-size: 2em }" ) is { Reinterpreted: 3, Changed: true, Text: "p { margin-left: 96px; content: \"10px\"; background: url(a10px.png) 24px 0; text-indent: -0.24px } h1 { font-size: 2em }" }
            && policy.InlineStyle( "margin: 100px 0" ) is { Reinterpreted: 1, Text: "margin: 48px 0" }, "The pixel lengths were not written as the CSS pixels of the same length, or quoted text and url() changed" );
        var deviceBook = await PrintStyleBook( "p { margin: 0 0 0 200px }", "", " style='text-indent: 100px'" );
        var before = ResourceBytes( deviceBook );
        Assert.True( await Pages( deviceBook, device ) == await Pages( await PrintStyleBook( "p { margin: 0 0 0 96px }", "", " style='text-indent: 48px'" ), PrintStyleProfile( ( "sourceCss", true ) ) )
            && await Pages( deviceBook, reference ) == await Pages( deviceBook, PrintStyleProfile() )
            && SameResources( deviceBook, before ),
            "The print did not lay the device's pixels out as their physical length, the reference device changed the layout, or the book changed" );
    }

    private static async Task<string> Pages( Book source, PrintProfile profile ) => PrintPagesText( ( await BookPrintService.RenderAsync( BookSnapshot.Capture( source, ct: TestContext.Current.CancellationToken ), profile, cancellationToken: TestContext.Current.CancellationToken ) ).Layout );
    /// <summary>An A6 profile with the given CSS toggles.</summary>
    private static PrintProfile PrintStyleProfile( params ( string Key, bool On )[] toggles ) => toggles.Aggregate( PrintProfiles.Set( PrintProfiles.Create( "stilovi", "Stilovi" ), "paper", PrintSettingValue.Of( "A6" ) ),
        ( profile, toggle ) => PrintProfiles.Set( profile, toggle.Key, PrintSettingValue.Of( toggle.On ) ) );
    /// <summary>The pages of a layout as text, without its findings: sizes, lines and their places.</summary>
    private static string PrintPagesText( PrintLayout layout ) => string.Join( "\n",
        layout.Pages.SelectMany( page => page.TextRuns.Select( run => string.Create( CultureInfo.InvariantCulture, $"{page.Index} {run.Bounds} {run.Baseline} {run.Text}" ) ) ) );
    /// <summary>A one-chapter Serbian book with a linked stylesheet, a style element and a paragraph that carries the given style attribute.</summary>
    private static Task<Book> PrintStyleBook( string stylesheet, string styleElement, string paragraphAttribute ) => PrintBodyBook( stylesheet, styleElement, $"<h1>Štampa i stilovi</h1><p{paragraphAttribute}>{PrintLatinParagraph} {PrintLatinParagraph}</p><p>{PrintLatinParagraph}</p>" );
    /// <summary>A one-chapter book with a linked stylesheet, a style element and the given body; without a language the package states none.</summary>
    private static async Task<Book> PrintBodyBook( string stylesheet,
        string styleElement,
        string body,
        string? language = "sr-Latn",
        string rootAttributes = "",
        string bodyAttributes = "",
        ( string Path, string MediaType, byte[] Bytes )? font = null,
        string spineAttributes = "" )
    {
        var stated = language is null ? "" : $"<dc:language>{language}</dc:language>";
        var fontItem = font is { } face ? $"<item id='font' href='{face.Path}' media-type='{face.MediaType}'/>" : "";
        var package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>" + $"<dc:identifier id='id'>stilovi</dc:identifier><dc:title>Stilovi</dc:title>{stated}</metadata><manifest>" + fontItem + "<item id='glava' href='glava.xhtml' media-type='application/xhtml+xml'/><item id='css' href='knjiga.css' media-type='text/css'/></manifest>" + $"<spine{spineAttributes}><itemref idref='glava'/></spine></package>";
        var chapter = $"<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml'{rootAttributes}><head><title>Stilovi</title>" + $"<link rel='stylesheet' href='knjiga.css'/><style>{styleElement}</style></head><body{bodyAttributes}>{body}</body></html>";
        var files = new Dictionary<string, byte[]>
        {
            [ "OEBPS/content.opf" ] = Encoding.UTF8.GetBytes( package ),
            [ PrintStyleSheet ] = Encoding.UTF8.GetBytes( stylesheet ),
            [ PrintStyleChapter ] = Encoding.UTF8.GetBytes( chapter )
        };
        if ( font is { } resource )
        {
            files.Add( "OEBPS/" + resource.Path, resource.Bytes );
        }

        return await Book.LoadBytesAsync( "stilovi.epub", await EpubBytes( "OEBPS/content.opf", files ), ct: TestContext.Current.CancellationToken );
    }
}

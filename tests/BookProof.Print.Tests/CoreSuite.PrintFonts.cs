using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The font settings of a print profile (#447): the base size and the rescaling of the book's absolute sizes, the
// monospace size, the body font with its fallback, the families of the generic keywords, ligatures and embedding.
public sealed partial class CoreSuite
{
    // Issue #447 ("relative-size mapping vs source preservation"; mockup field sizeMap "Font size scale (pt)"): an
    // absolute size becomes a factor of the root size by its ratio to the book's body size, an absolute-size keyword
    // by the scale relative to its medium entry, and a relative size is left alone. A scale is one size per keyword.
    [ Fact( DisplayName = "An absolute font size is rescaled by its ratio to the book's body size, a size keyword by the profile's scale, and a relative size stays as written" ) ]
    public void AbsoluteFontSize()
    {
        var sizes = PrintFontScale.ParseScale( "8, 9, 10, 11, 14, 18, 24, 32" );
        Assert.True( sizes is { Length: 8 }
            && PrintFontScale.Keywords.Length == 8
            && PrintFontScale.ParseScale( "8 9;10,11 , 14 18 24 32.5" ) is { } spaced
            && spaced[ ^ 1 ] == 32.5m, "A scale of one size for each keyword was not read" );
        foreach ( var text in new[]
        {
            "",
            "8, 9, 10",
            "8, 9, 10, 11, 14, 18, 24, 32, 40",
            "8, 9, 10, 11, 14, 18, 24, x",
            "8, 9, 10, 9, 14, 18, 24, 32",
            "0, 9, 10, 11, 14, 18, 24, 32",
            "-8, 9, 10, 11, 14, 18, 24, 32"
        }

        )
        {
            Assert.True( PrintFontScale.ParseScale( text ) is null, "A scale that is not eight ascending sizes was read: " + text );
        }

        var scale = new PrintFontScale( 10, sizes.Value );
        ( string Written, string? Rescaled )[] cases = [ ( "10pt", "1rem" ),
            ( " 15pt ", "1.5rem" ),
            ( "16px", "1.2rem" ),
            ( "1pc", "1.2rem" ),
            ( "5mm", "1.4173rem" ),
            ( "0.25in", "1.8rem" ),
            ( "medium", "1rem" ),
            ( "LARGE", "1.2727rem" ),
            ( "xx-small", "0.7273rem" ),
            ( "xxx-large", "2.9091rem" ),
            ( "1.2em", null ),
            ( "120%", null ),
            ( "1rem", null ),
            ( "smaller", null ),
            ( "larger", null ),
            ( "inherit", null ),
            ( "calc( 10pt + 1em )", null ),
            ( "var(--size)", null ),
            ( "0", null ),
            ( "-4pt", null ),
            ( "12", null ) ];
        CheckRescaled( scale.Rescale, "size", cases );
    }

    // Issue #447 ("relative-size mapping vs source preservation"; #450 "byte identity"): with a scale the policy rewrites
    // only the values of absolute font-size declarations and keeps every other character, the importance included;
    // descriptors of @font-face and relative sizes stay, and without a scale nothing is rewritten. Issue #592 ("font-size
    // mapping including unsupported shorthand ... cases") supersedes the #447 decision to keep the font shorthand as
    // written: its absolute size is now rescaled like a font-size declaration, so it counts as a fifth rescaled size.
    [ Fact( DisplayName = "A stylesheet and a style attribute have only their absolute font sizes rewritten when the profile rescales, with every other character kept" ) ]
    public void AuthorStylePrecedence()
    {
        const string css = "@font-face { font-family: K; font-size: 12pt }\nbody { font-size: 10pt }\nh1 { FONT-SIZE : 20pt !important ; color: red }\n" + "p.rel { font-size: 1.5em; font: 12pt serif }\nsmall { font-size:x-small }\n@media print { td { font-size: 7.5pt} }";
        var scaled = PrintStylePolicy.KeepEverything.WithFontScale( new( 10, PrintFontScale.ParseScale( "8, 9, 10, 11, 14, 18, 24, 32" )!.Value ) );
        var rewritten = scaled.Stylesheet( css );
        Assert.True( rewritten is { Rescaled: 5, Removed: 0, Expanded: 0, Changed: true, Text: "@font-face { font-family: K; font-size: 12pt }\nbody { font-size: 1rem }\nh1 { FONT-SIZE : 2rem !important ; color: red }\n" + "p.rel { font-size: 1.5em; font: 1.2rem serif }\nsmall { font-size:0.8182rem }\n@media print { td { font-size: 0.75rem} }" }, "The absolute font sizes were not the only values rewritten: " + rewritten.Text );
        Assert.True( scaled.InlineStyle( "font-size: 15pt; margin: 0" ) is { Rescaled: 1, Text: "font-size: 1.5rem; margin: 0" }
            && scaled.InlineStyle( "font-size: 110%" ) is { Changed: false }, "A style attribute did not follow the scale" );
        Assert.True( scaled.ChangesDeclarations
            && !scaled.WithFontScale( null ).ChangesDeclarations
            && ReferenceEquals( PrintStylePolicy.KeepEverything.Stylesheet( css ).Text, css ), "A policy without a scale rewrote font sizes" );
        var filtering = new PrintStylePolicy( true, PrintStyleFilters.Colors, "widows, 9px", true ).WithFontScale( scaled.FontScale );
        Assert.True( filtering is { Filters: PrintStyleFilters.Colors, ExpandsShorthands: true, KeepsInlineStyles: true }
            && filtering.OtherProperties.SequenceEqual( [ "widows" ] )
            && filtering.UnusableProperties.SequenceEqual( [ "9px" ] )
            && filtering.Stylesheet( "p { color: red; font-size: 5pt; widows: 3 }" ).Text == "p {  font-size: 0.5rem;  }",
            "Adding a scale lost the filters of the policy" );
    }

    // Issue #447 ("generic families/fallback"; "separate Unicode ligature codepoints from shaping ligatures";
    // "embedding/subset rights"; "profile reset"): each font setting is a declaration, a family for the engine, a text
    // rule or a reported limit. A stated value overrides the book, a default yields to it, and a reset inherits again.
    [ Fact( DisplayName = "The font settings of a print profile declare the body font with its fallback, the sizes and ligatures, name the families to use and report embedding the engine cannot switch off" ) ]
    public void FontSettings()
    {
        var book = PrintAuthorStyle.Read( [ "body { font-family: Verdana, sans-serif; font-size: 9pt }" ], cancellationToken: TestContext.Current.CancellationToken );
        var defaults = PrintFontStyle.Read( PrintProfileStating(), PrintAuthorStyle.None );
        Assert.True( defaults is { Scale: null, DecomposesLigatures: false, SizeScaleNotValid: false, EmbeddingNotAdjustable: false, StatedFamilies.IsEmpty: true, Css: "html { font-family: \"Georgia\", serif } html { font-size: 11pt } :where(pre, code, kbd, samp, tt) { font-size: 10pt }" }
            && defaults.GenericFonts.SequenceEqual( [ new( "serif", "Georgia", false ), new( "sans-serif", "Arial", false ) ] ),
            "The defaults are not declarations the book wins over: " + defaults.Css );
        Assert.True( PrintFontStyle.Read( PrintProfileStating(), book ) is { Scale: null, Css: ":where(pre, code, kbd, samp, tt) { font-size: 10pt }" }, "A font or size the book states was declared again" );
        var stated = PrintFontStyle.Read( PrintProfileStating( ( "font", "Times New Roman" ),
            ( "fallback", "sans-serif" ),
            ( "size", 12.5 ),
            ( "monoSize", 8 ),
            ( "serif", "Times New Roman" ),
            ( "sans", "sans-serif" ),
            ( "mono", "Courier New" ),
            ( "fontLigatures", false ),
            ( "keepLigatures", false ),
            ( "embedFamily", " Moja Familija " ) ),
            book );
        Assert.True( stated.Css == "body, p { font-family: \"Times New Roman\", sans-serif !important } html { font-size: 12.5pt !important } pre, code, kbd, samp, tt { font-size: 8pt !important } " + "* { font-variant-ligatures: none !important }", "The stated font settings do not override the book: " + stated.Css );
        Assert.True( stated is { DecomposesLigatures: true, Scale.SourceBasePoints: 9, EmbeddingNotAdjustable: false }
            && stated.Scale.KeywordPoints.SequenceEqual( [ 8, 9, 10, 11, 14, 18, 24, 32 ] )
            && stated.GenericFonts.SequenceEqual( [ new( "serif", "Times New Roman", true ), new( "monospace", "Courier New", true ) ] )
            && stated.StatedFamilies.SequenceEqual( [ "Times New Roman", "Courier New", "Moja Familija" ] ),
            "The families and the scale of the stated settings are not those the profile names" );
        var generic = PrintFontStyle.Read( PrintProfileStating( ( "font", "serif" ), ( "size", 12 ), ( "preserveSize", true ), ( "sizeMap", "1, 2, 3" ), ( "subsetFonts", false ) ), PrintAuthorStyle.None );
        Assert.True( generic is { Scale: null, SizeScaleNotValid: true, EmbeddingNotAdjustable: true, StatedFamilies.IsEmpty: true }
            && generic.Css.StartsWith( "body, p { font-family: serif !important } html { font-size: 12pt !important }", StringComparison.Ordinal ), "A generic body font, preserved source sizes, an unreadable scale and subsetting switched off were not read as such: " + generic.Css );
        Assert.True( PrintFontStyle.Read( PrintProfileStating( ( "size", 12 ), ( "sizeMap", "6, 7, 8, 10, 12, 14, 16, 18" ) ), PrintAuthorStyle.None ) is { Scale: { SourceBasePoints: 12 } own }
            && own.KeywordPoints[ 3 ] == 10,
            "A book that states no size is not rescaled from the CSS initial size with the profile's own scale" );
        Assert.True( PrintFontStyle.DecomposeLigatures( "ﬁnansije, ﬂota, oﬃce, ﬀ ﬄ ﬅ ﬆ œ æ" ) == "finansije, flota, office, ff ffl st st œ æ", "The Unicode ligature characters were not replaced by their letters alone" );
        var reset = PrintFontStyle.SettingKeys.Aggregate( PrintProfileStating( ( "font", "Arial" ), ( "size", 14 ), ( "embedAll", false ), ( "keepLigatures", false ) ), PrintProfiles.Reset );
        Assert.True( PrintFontStyle.Read( reset, book ) is { Scale: null, DecomposesLigatures: false, EmbeddingNotAdjustable: false, StatedFamilies.IsEmpty: true } inherited
            && inherited.Css == PrintFontStyle.Read( PrintProfileStating(), book ).Css
            && PrintSettingsAreKnown( PrintFontStyle.SettingKeys ),
            "Resetting the font settings did not give the book its own fonts back" );
    }

    [ Fact( DisplayName = "A stated base size rescales the book's absolute, relative and keyword font sizes in proportion, preserved source sizes stay, and the monospace size applies" ) ]
    public async Task BaseSize()
    {
        const string sizedBody = "<p>a1<br/>a2</p><p class='big'>b1<br/>b2</p><p class='rel'>c1<br/>c2</p><p class='key'>d1<br/>d2</p><pre>m1\nm2</pre>";
        var sized = await PrintBodyBook( "body { font-size: 10pt } p.big { font-size: 15pt } p.rel { font-size: 1.5em } p.key { font-size: large } pre { margin: 0; line-height: 2 }", "", sizedBody );
        var unsized = await PrintBodyBook( "pre { margin: 0; line-height: 2 }", "", sizedBody );
        var before = ResourceBytes( sized );
        ( Book Book, ( string Key, object Value )[] Settings, double Body, double Big, double Relative, double? Keyword, double Mono, string What )[] cases = [ ( sized, [], 10, 15, 15, null, 10, "the book's own sizes with the default monospace size" ),
            ( unsized, [], 11, 11, 11, null, 10, "the default base size where the book states none" ),
            ( sized, [ ( "size", 12 ) ], 12, 18, 18, 12 * 14 / 11.0, 10, "the stated base size with every size in proportion" ),
            ( sized, [ ( "size", 12 ), ( "sizeMap", "5, 6, 7, 8, 16, 18, 24, 32" ), ( "monoSize", 7 ) ], 12, 18, 18, 24, 7, "the profile's own size scale and monospace size" ),
            ( sized, [ ( "size", 12 ), ( "preserveSize", true ) ], 10, 15, 15, null, 10, "the book's absolute sizes preserved under a stated base size" ),
            ( unsized, [ ( "size", 8 ), ( "preserveSize", true ) ], 8, 8, 8, null, 10, "the stated base size where the book states none, sizes preserved" ) ];
        foreach ( var ( book, settings, body, big, relative, keyword, mono, what ) in cases )
        {
            var layout = ( await PrintFontBook( book, settings ) ).Layout;
            double[] measured = [ SizeOf( layout, "a" ), SizeOf( layout, "b" ), SizeOf( layout, "c" ), SizeOf( layout, "d" ), SizeOf( layout, "m" ) ];
            Assert.True( Math.Abs( measured[ 0 ] - body ) < PrintMeasureTolerance
                && Math.Abs( measured[ 1 ] - big ) < PrintMeasureTolerance
                && Math.Abs( measured[ 2 ] - relative ) < PrintMeasureTolerance
                && ( keyword is null
                || Math.Abs( measured[ 3 ] - keyword.Value ) < PrintMeasureTolerance )
                && Math.Abs( measured[ 4 ] - mono ) < PrintMeasureTolerance,
                $"The font sizes on the page are not {what}: {string.Join( " ", measured.Select( size => size.ToString( "0.##", CultureInfo.InvariantCulture ) ) )}" );
        }

        var inline = await PrintBodyBook( "body { font-size: 10pt }", "", TwoLines( "a" ) + TwoLines( "b", " style='font-size: 20pt'" ) );
        var kept = ( await PrintFontBook( inline, ( "size", 12 ), ( "sourceCss", true ) ) ).Layout;
        Assert.True( Math.Abs( SizeOf( kept, "b" ) - 24 ) < PrintMeasureTolerance
            && Math.Abs( SizeOf( kept, "a" ) - 12 ) < PrintMeasureTolerance,
            $"A size in a style attribute did not follow the base size: {SizeOf( kept, "b" )}" );
        Assert.True( SameResources( sized, before ) && sized.Documents.All( document => !document.Dirty ), "Rescaling font sizes changed the book" );
    }

    // Issue #447 ("relative-size mapping vs source preservation"): the book's sizes stand unless the profile states one, and a keyword is such a size. Around an
    // unstated base size, and where the book states its own, the keywords have the proportions reading systems give them; they were two to four points
    // from eleven, so a title of xx-large was printed at fifteen points. The legacy size 7 is the keyword xxx-large (HTML Standard, 15.3.4), which was not read.
    [ Theory( DisplayName = "Font size keywords of the book keep the proportions a reading system gives them where the profile states no size" ) ]
    [ InlineData( "", 11 ) ]
    [ InlineData( "body { font-size: 10pt }", 12 ) ]
    [ InlineData( "html { font-size: 9pt }", 12 ) ]
    public async Task KeywordSizes( string css, double medium )
    {
        const string sizes = "p.b { font-size: xx-large } p.c { font-size: small } p.d { font-size: 20pt } p.d span { font-size: larger } p.e { font: x-large serif } font { display: block }";
        var book = await PrintBodyBook( css + sizes, "",
            TwoLines( "b", " class='b'" ) + TwoLines( "c", " class='c'" ) + "<p class='d'><span>d1<br/>d2</span></p>" + TwoLines( "e", " class='e'" ) + "<p><font size='7'>f1<br/>f2</font></p>" );
        var layout = ( await PrintFontBook( book ) ).Layout;

        Assert.Equal( medium * 2, SizeOf( layout, "b" ), PrintMeasureTolerance );
        Assert.Equal( medium * 0.8125, SizeOf( layout, "c" ), PrintMeasureTolerance );
        Assert.Equal( 24, SizeOf( layout, "d" ), PrintMeasureTolerance );
        Assert.Equal( medium * 1.5, SizeOf( layout, "e" ), PrintMeasureTolerance );
        Assert.Equal( medium * 3, SizeOf( layout, "f" ), PrintMeasureTolerance );
    }

    // Issue #447 ("test ... inline emphasis, relative sizes"; the default monospace size is a default the book wins over): code in a heading was printed smaller than body text,
    // and a size the book gives pre did not reach the code in it, the usual way of writing a listing. A stated size still applies to all of them.
    [ Theory( DisplayName = "Code within a line follows the size of the text around it, and a listing the size the book gives it, until the profile states the monospace size" ) ]
    [ InlineData( false, 20, 8, 10 ) ]
    [ InlineData( true, 7, 7, 7 ) ]
    public async Task InlineMonospaceSize( bool stated, double heading, double listing, double text )
    {
        var book = await PrintBodyBook( "h1 { font-size: 22pt } pre { font-size: 8pt; margin: 0; line-height: 2 } code, kbd { display: block; line-height: 2 }", "",
            "<h1><code>h1<br/>h2</code></h1><pre><code>l1\nl2</code></pre><p><code><kbd>t1<br/>t2</kbd></code></p>" );
        var layout = ( await PrintFontBook( book, stated ? [ ( "monoSize", 7 ) ] : [] ) ).Layout;

        Assert.Equal( heading, SizeOf( layout, "h" ), PrintMeasureTolerance );
        Assert.Equal( listing, SizeOf( layout, "l" ), PrintMeasureTolerance );
        Assert.Equal( text, SizeOf( layout, "t" ), PrintMeasureTolerance );
    }

    // Issue #447 ("generic families/fallback"; "missing font warning"; "test mixed scripts, inline emphasis ... fallback
    // ... profile reset"; "separate Unicode ligature codepoints"): a stated body font overrides the book's, also for
    // mixed scripts and emphasis; a family that is not installed is a finding and the print still holds every letter;
    // Unicode ligature characters print as their letters only when the profile does not keep them; limits the engine
    // has are findings; equal settings give equal PDF bytes and the book keeps its bytes.
    [ Fact( DisplayName = "A stated body font overrides the book's, a family that is not installed and embedding switched off are findings, and Unicode ligatures print as letters only on request" ) ]
    public async Task BodyFont()
    {
        const string mixed = "<p>Štampa <em>kurzivom</em> i <strong>masno</strong>, Друго поглавље, ﬁnansije i ﬂota.</p><p>" + PrintLatinParagraph + "</p>";
        var plain = await PrintBodyBook( "", "", mixed );
        var monospaced = await PrintBodyBook( "body { font-family: monospace }", "", mixed );
        var before = ResourceBytes( monospaced );
        var own = ( await PrintFontBook( monospaced ) ).Layout;
        var overridden = ( await PrintFontBook( monospaced, ( "font", "serif" ) ) ).Layout;
        var serif = ( await PrintFontBook( plain, ( "font", "serif" ) ) ).Layout;
        var mono = ( await PrintFontBook( plain, ( "font", "monospace" ) ) ).Layout;
        Assert.True( PrintPagesText( overridden ) == PrintPagesText( serif )
            && PrintPagesText( own ) == PrintPagesText( mono )
            && PrintPagesText( serif ) != PrintPagesText( mono ), "A stated body font did not override the book's font, or the book's own font did not stand without one" );
        const string source = "Štampakurzivomimasno,Другопоглавље,ﬁnansijeiﬂota.";
        Assert.True( CompactPageText( own ).StartsWith( source, StringComparison.Ordinal )
            && CompactPageText( serif ).StartsWith( source, StringComparison.Ordinal )
            && OnlyGlyphFindings( own )
            && OnlyGlyphFindings( serif ),
            "Mixed scripts, emphasis or the ligature characters did not reach the page as the source holds them: " + CompactPageText( serif ) );
        var letters = ( await PrintFontBook( plain, ( "keepLigatures", false ) ) ).Layout;
        Assert.True( CompactPageText( letters ).StartsWith( "Štampakurzivomimasno,Другопоглавље,finansijeiflota.", StringComparison.Ordinal )
            && letters.Findings.IsEmpty, "The Unicode ligatures were not printed as their letters: " + CompactPageText( letters ) );
        var limited = await PrintFontBook( plain, ( "embedFamily", "Nepostojeća Familija 447" ), ( "sizeMap", "1, 2" ), ( "embedAll", false ), ( "keepLigatures", false ) );
        Assert.True( limited.Layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [ ( PrintFindingKind.FontNotAvailable, ErrorText.Format( PrintModelText.PrintFontFamilyNotAvailable, "Nepostojeća Familija 447" ) ),
            ( PrintFindingKind.FontSizeScaleNotValid, ErrorText.Format( PrintText.PrintFontSizeScaleNotValid, 8 ) ),
            ( PrintFindingKind.FontEmbeddingNotAdjustable, PrintText.PrintFontEmbeddingNotAdjustable ) ] )
            && PrintPagesText( limited.Layout ) == PrintPagesText( letters ),
            "A family that is not installed, an unreadable scale and embedding switched off were not findings that leave the print as it is: " + string.Join( " | ", limited.Layout.Findings.Select( finding => finding.Kind + ": " + finding.Message ) ) );
        var again = await PrintFontBook( plain, ( "embedFamily", "Nepostojeća Familija 447" ), ( "sizeMap", "1, 2" ), ( "embedAll", false ), ( "keepLigatures", false ) );
        Assert.True( again.Pdf.SequenceEqual( limited.Pdf )
            && !limited.Pdf.SequenceEqual( ( await PrintFontBook( plain, ( "font", "monospace" ) ) ).Pdf ), "Equal font settings did not give equal PDF bytes, or a different font the same" );
        Assert.True( SameResources( monospaced, before )
            && monospaced.Documents.All( document => !document.Dirty ), "Printing with font settings changed the book" );
        return;
        static string CompactPageText( PrintLayout layout ) => string.Concat( layout.Pages.SelectMany( page => page.TextRuns ).SelectMany( run => run.Text ).Where( character => !char.IsWhiteSpace( character ) ) );
        static bool OnlyGlyphFindings( PrintLayout layout ) => layout.Findings.All( finding => finding.Kind == PrintFindingKind.MissingGlyph );
    }

    // Issue #447 ("test ... relative sizes"; "deterministic glyph metrics same preview/output"): with a leading of two
    // the distance between two lines of a paragraph is twice its font size, so the sizes on the page can be measured.
    // A stated base size rescales absolute, relative and keyword sizes in proportion; preserving source sizes keeps
    // the book's absolute sizes; unstated, the book's sizes stand, and a book without sizes gets the default.
    private static string TwoLines( string name, string attributes = "" ) => $"<p{attributes}>{name}1<br/>{name}2</p>";

    private static double SizeOf( PrintLayout layout, string name ) => PrintFontSizeOf( layout, name );

    private static Task<PrintOutput> PrintFontBook( Book source, params ( string Key, object Value )[] values ) => PrintLinesOnA6( source, ( "leading", 2 ), values );
    /// <summary>
    /// Issue #447 ("test ... relative sizes"), shared with #592's legacy and shorthand sizes: with a leading of two the distance
    /// between the lines <c>name1</c> and <c>name2</c> is twice their font size, so the size on the page can be measured.
    /// </summary>
    private static double PrintFontSizeOf( PrintLayout layout, string name )
    {
        var runs = layout.Pages.SelectMany( page => page.TextRuns ).ToArray();
        return ( runs.First( run => run.Text.Contains( name + "2", StringComparison.Ordinal ) ).Baseline - runs.First( run => run.Text.Contains( name + "1", StringComparison.Ordinal ) ).Baseline ) / 2;
    }

    /// <summary>Checks that each written value is rescaled to its expected text, or stays as written where none is expected (#447, #592).</summary>
    private static void CheckRescaled( Func<string, string?> rescale, string what, IEnumerable<( string Written, string? Rescaled )> cases )
    {
        foreach ( var ( written, rescaled ) in cases )
        {
            Assert.True( rescale( written ) == rescaled, $"The {what} {written} was not rescaled to {rescaled ?? "itself"}: {rescale( written )}" );
        }
    }
}

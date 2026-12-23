using Xunit;
using static Vipl.BookProof.PrintModel.PrintSettingValue;

namespace Vipl.BookProof.PrintModel.Tests;

public sealed partial class PrintModelSuite
{
    // Issue #444 (deterministic field-level precedence): a field's effective value is the device or the default, then
    // the book's author CSS including its @page rule, then the profile. An explicit zero or empty value in the profile is
    // a real override and a missing one inherits. Each row of that table is checked with CSS read from a stylesheet.
    [ Fact( DisplayName = "A print setting takes the profile's value, an explicit zero or empty one included, and inherits a missing one from the book's CSS and @page rule, then the device, then the default" ) ]
    public void ResolvesProfileValues()
    {
        var author = PrintAuthorStyle.Read( [ "@page { size: A4 landscape } body { font-size: 12pt; text-indent: 16px; line-height: 1.2; hyphens: auto }" ], cancellationToken: TestContext.Current.CancellationToken );
        var empty = PrintProfiles.Create( "novel", "Novel" );
        var stated = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( empty, "indent", Of( 0m ) ), "tocTitle", Of( "" ) ), "size", Of( 10m ) );
        Assert.True( Resolved( empty, "gutter" ) == From( Of( 4m ), PrintSettingOrigin.Default )
            && Resolved( empty, "tocTitle" ) == From( Of( "Contents" ), PrintSettingOrigin.Default )
            && PrintSettingResolver.Resolve( empty, PrintSettingRegistry.Find( "size" )!, PrintAuthorStyle.None ) == From( Of( 11m ), PrintSettingOrigin.Default ),
            "A setting nothing states did not take its default" );
        Assert.True( Resolved( empty, "size" ) == From( Of( 12m ), PrintSettingOrigin.Document )
            && Resolved( empty, "hyphenation" ) == From( Of( true ), PrintSettingOrigin.Document )
            && Resolved( empty, "leading", Of( 1.3m ) ) == From( Of( 1.2m ), PrintSettingOrigin.Document )
            && Resolved( empty, "widows", Of( 3m ) ) == From( Of( 3m ), PrintSettingOrigin.Device ),
            "A missing setting did not inherit the book's CSS before the device, or the device before the default" );
        Assert.True( Resolved( empty, "paper" ) == From( Of( "A4" ), PrintSettingOrigin.Document )
            && Resolved( empty, "orientation" ) == From( Of( "landscape" ), PrintSettingOrigin.Document )
            && PrintPageSizes.Trim( empty, author ) is { WidthMicrometers: 297_000, HeightMicrometers: 210_000, Origin: PrintSettingOrigin.Document },
            "The @page rule did not give an unstated trim its paper and orientation" );
        Assert.True( Resolved( stated, "indent" ) == From( Of( 0m ), PrintSettingOrigin.Profile )
            && Resolved( stated, "tocTitle" ) == From( Of( "" ), PrintSettingOrigin.Profile )
            && Resolved( stated, "size" ) == From( Of( 10m ), PrintSettingOrigin.Profile ),
            "An explicit zero, an explicit empty text or a stated value did not override the book and the default" );
        Assert.True( Resolved( stated, "leading" ) == From( Of( 1.2m ), PrintSettingOrigin.Document )
            && Resolved( PrintProfiles.Reset( stated, "indent" ), "indent" ) == From( Of( 16m ), PrintSettingOrigin.Document ),
            "A setting the profile does not state, or no longer states, did not inherit" );
        // Field by field: a stated paper keeps the orientation of the @page rule, and a profile that hands the page to its device lets the device decide.
        var paper = PrintProfiles.Set( empty, "paper", Of( "B5" ) );
        var sized = PrintProfiles.Set( PrintProfiles.Set( paper, "outputProfile", Of( "kindle_pw" ) ), "profileSize", Of( true ) );
        Assert.True( PrintPageSizes.Trim( paper, author ) is { Format.Id: "B5", WidthMicrometers: 250_000, HeightMicrometers: 176_000, Origin: PrintSettingOrigin.Profile }
            && PrintPageSizes.Trim( sized, author ) is { Origin: PrintSettingOrigin.Device, Format.IsCustom: true },
            "A stated paper did not keep the book's orientation, or a hand-over to the device did not win over the @page rule" );
        Assert.True( PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( stated, definition, author ) ).SequenceEqual( PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( stated, definition, PrintAuthorStyle.Read( [ "@page { size: A4 landscape } body { font-size: 12pt; text-indent: 16px; line-height: 1.2; hyphens: auto }" ], cancellationToken: TestContext.Current.CancellationToken ) ) ) ),
            "The same profile and CSS resolved differently" );
        return;
        ResolvedPrintSetting Resolved( PrintProfile profile, string key, PrintSettingValue? device = null ) => PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( key )!, author, device );
        static ResolvedPrintSetting From( PrintSettingValue value, PrintSettingOrigin origin ) => new( value, origin );
    }

    // Issue #444 (author CSS and @page in the precedence): the author CSS step reads the book's own stylesheets
    // deterministically: the rules a print uses, the cascade between the root element and the body, the @page rule for
    // every page, and only values that convert exactly, so that a relative or unsupported value inherits instead of
    // being guessed. Issue #444 (author CSS widened to p): the rule a print does not use is now a descendant or a
    // classed paragraph, since an exact p rule states the paragraph settings (covered by the paragraph test below).
    [ Fact( DisplayName = "The book's CSS states print settings from the root, body and @page rules a print uses, by the cascade, and only where a value converts exactly" ) ]
    public void ResolvesPageCss()
    {
        Assert.True( PrintAuthorStyle.SettingKeys.All( key => PrintSettingRegistry.Find( key ) is { DocumentCanSupply: true } )
            && PrintAuthorStyle.Read( [], cancellationToken: TestContext.Current.CancellationToken ).Values.IsEmpty
            && PrintAuthorStyle.None.Values.IsEmpty
            && CssPagedMedia.PageSizes.All( size => PaperCatalog.Find( size ) is not null ),
            "The reader names a setting the book cannot supply, an empty book states something, or a CSS page size has no catalog format" );
        // Ten points are 13.333… pixels: decimal rounding must not make a conversion that never ends look exact.
        Assert.True( CssLengths.ToExact( "9pt", "px" ) == 12m
            && CssLengths.ToExact( "13px", "pt" ) == 9.75m
            && CssLengths.ToExact( "0", "mm" ) == 0m
            && CssLengths.ToExact( "10pt", "px" ) is null
            && CssLengths.ToExact( "12pt", "mm" ) is null
            && CssLengths.ToExact( "1.5em", "pt" ) is null
            && CssLengths.ToExact( "2000000mm", "mm" ) is null
            && CssLengths.ToMicrometers( "6in" ) == 152_400
            && CssLengths.ToMicrometers( "auto" ) is null,
            "An absolute length did not convert exactly, or one that needs rounding, a relative one or an oversized one was taken" );
        var cascade = PrintAuthorStyle.Read( [ "html { font-size: 9pt; line-height: 1.6 } :root { font-size: 10pt } body { font-size: 12pt !important; text-align: JUSTIFY } body { font-size: 14pt; widows: 3 }", "body { widows: 4; orphans: 3 } html { orphans: 5 } body { -webkit-hyphens: auto } :root { text-indent: 12pt } body { text-indent: inherit }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( cascade.Value( "size" ) == Of( 12m )
            && cascade.Value( "leading" ) == Of( 1.6m )
            && cascade.Value( "align" ) == Of( "justify" )
            && cascade.Value( "widows" ) == Of( 4m )
            && cascade.Value( "orphans" ) == Of( 3m )
            && cascade.Value( "hyphenation" ) == Of( true )
            && cascade.Value( "indent" ) == Of( 16m )
            && cascade.Find( "size" ) == new AuthorPrintValue( Of( 12m ), PrintAuthorSource.StyleRule ),
            "The body over the root element, :root over html, importance, order, later sheets or inherit were not followed" );
        var converted = PrintAuthorStyle.Read( [ "@media print { body { font: italic 10pt/1.4 georgia, serif } } @media only screen, print { body { column-count: 2; column-gap: 5mm } }" + " @media all { html { text-indent: 9pt } } body { widows: 9; orphans: 1 }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( converted.Value( "font" ) == Of( "Georgia" )
            && converted.Value( "size" ) == Of( 10m )
            && converted.Value( "leading" ) == Of( 1.4m )
            && converted.Value( "columns" ) == Of( 2m )
            && converted.Value( "columnGap" ) == Of( 5m )
            && converted.Value( "indent" ) == Of( 12m )
            && converted.Value( "widows" ) is null
            && converted.Value( "orphans" ) == Of( 1m ),
            "A value for print did not convert exactly into the setting's unit or choice, or a value the setting refuses was taken" );
        // A rule a print does not use states nothing, and a winning value that cannot convert exactly hides the weaker ones.
        var excluded = PrintAuthorStyle.Read( [ "@media screen { body { font-size: 8pt } } @media print and (min-width: 10cm) { body { widows: 5 } } @supports (hyphens: auto) { body { hyphens: auto } }" + " div p { text-align: center } p.first { widows: 3 } body.calibre { orphans: 4 } * p { line-height: 2 } html body { column-count: 2 } html { font-size: 12pt; line-height: 1.5 }" + " body { font-size: 1.2em; text-indent: 10pt; column-gap: 12pt; font-family: 'Palatino Linotype', Georgia } :root { text-align: start; line-height: 140% }" ], cancellationToken: TestContext.Current.CancellationToken );
        var shorthand = PrintAuthorStyle.Read( [ "html { line-height: 1.5 } body { line-height: 1.3; font: 10px serif }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( excluded.Values.IsEmpty
            && shorthand.Value( "size" ) == Of( 7.5m )
            && shorthand.Value( "font" ) == Of( "serif" )
            && shorthand.Value( "leading" ) is null,
            "A rule a print does not use or a value that does not convert exactly stated a setting, or the font shorthand did not reset the line height: " + string.Join( ", ", excluded.Values.Keys.Concat( shorthand.Values.Keys ) ) );
        Assert.True( Page( "@page { size: 6in 9in } @page :first { size: A3 } @page cover { size: letter } @page { size: sideways }" ) == ( "Trade-6x9", "portrait" )
            && Page( "@page { size: 210mm 148mm }" ) == ( "A5", "landscape" )
            && Page( "@page { size: 100mm 120mm }" ) == ( "custom:100000x120000", "portrait" )
            && Page( "@page { size: landscape LEDGER }" ) == ( "Tabloid", "landscape" )
            && Page( "@page { size: landscape }" ) == ( null, "landscape" )
            && Page( "@page { size: A4 !important } @page { size: A5 }", "@page { size: auto }" ) == ( "A4", "portrait" )
            && Page( "@page { size: A4 } @page { size: auto }" ) == ( null, null )
            && Page( "@media print { @page { size: B5 } } @media screen { @page { size: A3 } } @page { size: 1mm 2mm }" ) == ( "B5", "portrait" )
            && PrintAuthorStyle.Read( [ "@page { size: JIS-B5 }" ], cancellationToken: TestContext.Current.CancellationToken ).Find( "paper" ) == new AuthorPrintValue( Of( "JIS-B5" ), PrintAuthorSource.PageRule ),
            "Page-size keywords, lengths, orientations, page selectors, importance or auto were not read as CSS defines them" );
        return;
        static ( string? Paper, string? Orientation ) Page( params string[] stylesheets )
        {
            var read = PrintAuthorStyle.Read( stylesheets, cancellationToken: TestContext.Current.CancellationToken );
            return ( read.Value( "paper" )?.Text, read.Value( "orientation" )?.Text );
        }
    }

    // Issue #444 (author CSS in the precedence, beyond the root, body and @page rules): the registry lets the document
    // supply paragraph settings, and the paragraph spacing exists only on paragraphs, so an exact p rule is read. The
    // inherited paragraph settings take p first, then the body, then the root element; the spacing, which CSS does not
    // inherit, comes from p alone; the font and size stay the body's. Descendant, classed and compound selectors are
    // not read, and every setting the registry lets the document supply has a reader except the page margins.
    [ Fact( DisplayName = "The book's CSS states the paragraph settings from exact p rules before the body and the root element, and its spacing from p alone" ) ]
    public void ResolvesParagraphCss()
    {
        Assert.True( PrintSettingRegistry.All.Where( definition => definition.DocumentCanSupply ).Select( definition => definition.Key ).Except( PrintAuthorStyle.SettingKeys ).SequenceEqual( [ PrintMargins.SettingKey ] ), "A setting the book's CSS may supply has no reader, or the page margins are read" );
        var paragraph = PrintAuthorStyle.Read( [ "html { line-height: 1.5; widows: 5 } body { text-align: left; text-indent: 12pt; font-size: 12pt; orphans: 4 }" + " p { text-align: justify; text-indent: 0; margin: 0 0 0.5em; hyphens: auto; font-size: 9pt; orphans: inherit }" + " h1, p { line-height: 1.25 } P { margin-top: 0.25em !important } p { margin-top: 1em }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( States( "align", Of( "justify" ) )
            && States( "indent", Of( 0m ) )
            && States( "leading", Of( 1.25m ) )
            && States( "hyphenation", Of( true ) )
            && States( "spaceAfter", Of( 0.5m ) )
            && States( "spaceBefore", Of( 0.25m ) )
            && States( "size", Of( 12m ), PrintAuthorSource.StyleRule )
            && States( "widows", Of( 5m ), PrintAuthorSource.StyleRule )
            && States( "orphans", Of( 4m ), PrintAuthorSource.StyleRule ),
            "An exact p rule did not win over the body and the root element, its importance was ignored, or it took the body's font size" );
        // A paragraph value that does not convert hides the body's; the spacing never comes from the body or a classed paragraph.
        var unconverted = PrintAuthorStyle.Read( [ "body { text-indent: 16px; margin-bottom: 2em; line-height: 1.4 } p { text-indent: 1.5em; margin-bottom: 12pt; line-height: normal; margin-top: 1rem }" + " p.first, div p, body > p, p:first-child { margin-top: 1em; text-align: center } p { margin-bottom: -1em }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( unconverted.Value( "indent" ) is null
            && unconverted.Value( "spaceAfter" ) is null
            && unconverted.Value( "spaceBefore" ) is null
            && unconverted.Value( "leading" ) is null
            && unconverted.Value( "align" ) is null
            && PrintAuthorStyle.Read( [ "body { margin: 0 0 1em }" ], cancellationToken: TestContext.Current.CancellationToken ).Value( "spaceAfter" ) is null,
            "A relative, negative or classed paragraph value, or the body's margin, stated a paragraph setting: " + string.Join( ", ", unconverted.Values.Keys ) );
        // The paragraph's value takes its place in the precedence: the profile still wins, and without it the book's p rule decides.
        var empty = PrintProfiles.Create( "novel", "Novel" );
        Assert.True( PrintSettingResolver.Resolve( empty, PrintSettingRegistry.Find( "spaceAfter" )!, paragraph ) == new ResolvedPrintSetting( Of( 0.5m ), PrintSettingOrigin.Document )
            && PrintSettingResolver.Resolve( PrintProfiles.Set( empty, "spaceAfter", Of( 0m ) ), PrintSettingRegistry.Find( "spaceAfter" )!, paragraph ) == new ResolvedPrintSetting( Of( 0m ), PrintSettingOrigin.Profile )
            && PrintSettingStatuses.Of( empty, PrintSettingRegistry.Find( "align" )!, paragraph ) is { Kind: PrintSettingStatusKind.BookCss, BookCss.Source: PrintAuthorSource.ParagraphRule },
            "A paragraph value did not resolve between the profile and the default" );
        return;
        bool States( string key, PrintSettingValue value, PrintAuthorSource source = PrintAuthorSource.ParagraphRule ) => paragraph.Find( key ) == new AuthorPrintValue( value, source );
    }

    // Issues #444 (author CSS in the precedence) and #427 ("applied/default/inherited status"), found by the acceptance audit of #427: a rule
    // for all elements (* { margin: 0 }), which many books start with, decides the print as a rule for the paragraph, the body or the root
    // element does, so it states their settings, with the least specificity. The test of the exact selectors listed such a rule among those a
    // print does not use, although the print always applied it; the inspector then showed a default that did not hold. A value relative to the
    // size of the text states none, because the print's default size is what it is relative to.
    [ Fact( DisplayName = "A rule of the book for all elements states the settings of the text, and any rule for an element of its own wins over it" ) ]
    public void ResolvesRulesForAllElements()
    {
        var reset = PrintAuthorStyle.Read( [ "* { margin: 0; padding: 0; line-height: 1.3; font-size: 12pt }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( [ ( "leading", Of( 1.3m ) ), ( "size", Of( 12m ) ), ( "spaceAfter", Of( 0m ) ), ( "spaceBefore", Of( 0m ) ) ],
            reset.Values.Select( value => ( value.Key, value.Value.Value ) ).OrderBy( value => value.Key, StringComparer.Ordinal ) );
        var empty = PrintProfiles.Create( "novel", "Novel" );
        Assert.Equal( new( Of( 0m ), PrintSettingOrigin.Document ), PrintSettingResolver.Resolve( empty, PrintSettingRegistry.Find( "spaceAfter" )!, reset ) );
        Assert.Equal( PrintSettingStatusKind.BookCss, PrintSettingStatuses.Of( empty, PrintSettingRegistry.Find( "spaceAfter" )!, reset ).Kind );

        var weaker = PrintAuthorStyle.Read( [ "p { margin-bottom: 1em } body { font-size: 10pt } h1, * { margin: 0; font-size: 12pt; line-height: 2 } html { line-height: 1.5 }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( ( Of( 1m ), Of( 0m ), Of( 10m ), Of( 2m ) ),
            ( weaker.Value( "spaceAfter" ), weaker.Value( "spaceBefore" ), weaker.Value( "size" ), weaker.Value( "leading" ) ) );
        Assert.Empty( PrintAuthorStyle.Read( [ "* { font-size: 100%; font-family: inherit; line-height: inherit } *.x { margin: 0 } *::before { margin: 0 }" ], cancellationToken: TestContext.Current.CancellationToken ).Values );
    }

    // Issue #444 (author CSS in the precedence; deterministic): the reader takes whatever a book holds. Malformed CSS is
    // read the way CSS error recovery reads it, so a broken rule states nothing and never stops the rules after it or a
    // later sheet; a sheet beyond the named length limit takes no part, is counted for the inspector, and never stops
    // the other sheets. Reading checks for cancellation between sheets.
    [ Fact( DisplayName = "The book's CSS for print reads malformed stylesheets by CSS error recovery and skips and counts an oversized one" ) ]
    public void HandlesMalformedPrintCss()
    {
        var malformed = PrintAuthorStyle.Read( [ "}}} {{{ body { widows: 3 } ;;; p { orphans: 2 }", "body { font-size: 12pt; text-indent: ; widows: x } \0 @media print { body { orphans: 3 } ", "@page { size: A4 landscape", "p { text-align: justify; margin-bottom: 2 em; line-height: 1..5 }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( malformed.Value( "size" ) == Of( 12m )
            && malformed.Value( "orphans" ) == Of( 3m )
            && malformed.Value( "widows" ) is null
            && malformed.Value( "indent" ) is null
            && malformed.Value( "paper" ) == Of( "A4" )
            && malformed.Value( "orientation" ) == Of( "landscape" )
            && malformed.Value( "align" ) == Of( "justify" )
            && malformed.Value( "spaceAfter" ) is null
            && malformed.Value( "leading" ) is null
            && malformed.TooLargeStylesheets == 0,
            "Malformed CSS was not read by error recovery: " + string.Join( ", ", malformed.Values.Select( entry => entry.Key + "=" + entry.Value.Value ) ) );
        var oversized = "body { font-size: 10pt } p { margin-bottom: 1em } " + new string( ' ', PrintAuthorStyle.MaximumStylesheetLength );
        var largest = "body { widows: 4 }" + new string( ' ', PrintAuthorStyle.MaximumStylesheetLength - "body { widows: 4 }".Length );
        var limited = PrintAuthorStyle.Read( [ oversized, "body { font-size: 12pt }", largest, oversized ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( limited.TooLargeStylesheets == 2
            && limited.Value( "size" ) == Of( 12m )
            && limited.Value( "spaceAfter" ) is null
            && limited.Value( "widows" ) == Of( 4m )
            && PrintAuthorStyle.None.TooLargeStylesheets == 0,
            "An oversized stylesheet took part, was not counted, or stopped the others" );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.True( Cancelled( () => PrintAuthorStyle.Read( [ "body { font-size: 12pt }" ], cancelled.Token ) ), "Reading the book's CSS did not stop when cancelled" );
    }

    // Issue #444 (source EPUB untouched): reading the book's CSS for print and stating, resolving, resetting or exporting
    // a profile work on the profile alone, so the book keeps the bytes and resources it was opened with.
    [ Fact( DisplayName = "Reading the book's CSS for print and editing, resolving, resetting or exporting a profile leave the source EPUB and its resources unchanged" ) ]
    public async Task ReadsSettingsSafely()
    {
        const string stylesheet = "@page { size: B5 } body { font-size: 12pt; text-indent: 16px }";
        var bytes = await EpubBytes( "package.opf", new Dictionary<string, string>
        {
            [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='css' href='style.css' media-type='text/css'/></manifest><spine><itemref idref='a'/></spine></package>",
            [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' type='text/css' href='style.css'/></head><body><p>Text</p></body></html>",
            [ "style.css" ] = stylesheet
        } );
        var ( original, book, resources ) = await LoadStyleBookAsync( "styled.epub", bytes );
        var author = PrintAuthorStyle.Read( book.StylesheetPaths.Select( path => Book.Decode( book.Resources[ path ] ) ), cancellationToken: TestContext.Current.CancellationToken );
        var profile = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "indent", Of( 0m ) ), "gutter", Of( 6m ) );
        var resolved = PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( profile, definition, author ) ).ToArray();
        var reset = Enum.GetValues<PrintSettingGroup>().Aggregate( PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) ), PrintProfiles.Reset );
        Assert.True( resolved.Count( setting => setting.Origin == PrintSettingOrigin.Document ) == 3
            && PrintPageSizes.Trim( profile, author ) is { Format.Id: "B5", Origin: PrintSettingOrigin.Document }
            && PrintProfileFile.Serialize( reset ).Length > 0
            && reset.Values.IsEmpty,
            "The book's CSS was not read for print, or the profile was not reset" );
        Assert.True( bytes.SequenceEqual( original )
            && book.OriginalContent.SequenceEqual( original )
            && ReferenceEquals( book.Resources.Snapshot(), resources )
            && Book.Decode( book.Resources[ "style.css" ] ) == stylesheet,
            "Reading the book for print or changing a profile changed the source EPUB or its resources" );
    }
}

using static Vipl.BookProof.Core.PrintSettingValue;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PrintPrecedenceChecks()
    {
        // Issue #444 (deterministic field-level precedence): a field's effective value is the device or the default, then
        // the book's author CSS including its @page rule, then the profile. An explicit zero or empty value in the profile is
        // a real override and a missing one inherits. Each row of that table is checked with CSS read from a stylesheet.
        await Test( "A print setting takes the profile's value, an explicit zero or empty one included, and inherits a missing one from the book's CSS and @page rule, then the device, then the default",
            () =>
        {
            var author = PrintAuthorStyle.Read( [ "@page { size: A4 landscape } body { font-size: 12pt; text-indent: 16px; line-height: 1.2; hyphens: auto }" ] );
            var empty = PrintProfiles.Create( "novel", "Novel" );
            var stated = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Set( empty, "indent", Of( 0m ) ), "tocTitle", Of( "" ) ), "size", Of( 10m ) );
            ResolvedPrintSetting Resolved( PrintProfile profile, string key, PrintSettingValue? device = null ) => PrintSettingResolver.Resolve( profile, PrintSettingRegistry.Find( key )!, author, device );
            static ResolvedPrintSetting From( PrintSettingValue value, PrintSettingOrigin origin ) => new( value, origin );

            Check( Resolved( empty, "gutter" ) == From( Of( 4m ), PrintSettingOrigin.Default ) && Resolved( empty, "tocTitle" ) == From( Of( "Contents" ), PrintSettingOrigin.Default )
                && PrintSettingResolver.Resolve( empty, PrintSettingRegistry.Find( "size" )!, PrintAuthorStyle.None ) == From( Of( 11m ), PrintSettingOrigin.Default ),
                "A setting nothing states did not take its default" );
            Check( Resolved( empty, "size" ) == From( Of( 12m ), PrintSettingOrigin.Document ) && Resolved( empty, "hyphenation" ) == From( Of( true ), PrintSettingOrigin.Document )
                && Resolved( empty, "leading", Of( 1.3m ) ) == From( Of( 1.2m ), PrintSettingOrigin.Document ) && Resolved( empty, "widows", Of( 3m ) ) == From( Of( 3m ), PrintSettingOrigin.Device ),
                "A missing setting did not inherit the book's CSS before the device, or the device before the default" );
            Check( Resolved( empty, "paper" ) == From( Of( "A4" ), PrintSettingOrigin.Document ) && Resolved( empty, "orientation" ) == From( Of( "landscape" ), PrintSettingOrigin.Document )
                && PrintPageSizes.Trim( empty, author ) is { WidthMicrometers: 297_000, HeightMicrometers: 210_000, Origin: PrintSettingOrigin.Document },
                "The @page rule did not give an unstated trim its paper and orientation" );
            Check( Resolved( stated, "indent" ) == From( Of( 0m ), PrintSettingOrigin.Profile ) && Resolved( stated, "tocTitle" ) == From( Of( "" ), PrintSettingOrigin.Profile )
                && Resolved( stated, "size" ) == From( Of( 10m ), PrintSettingOrigin.Profile ),
                "An explicit zero, an explicit empty text or a stated value did not override the book and the default" );
            Check( Resolved( stated, "leading" ) == From( Of( 1.2m ), PrintSettingOrigin.Document ) && Resolved( PrintProfiles.Reset( stated, "indent" ), "indent" ) == From( Of( 16m ), PrintSettingOrigin.Document ),
                "A setting the profile does not state, or no longer states, did not inherit" );

            // Field by field: a stated paper keeps the orientation of the @page rule, and a profile that hands the page to its device lets the device decide.
            var paper = PrintProfiles.Set( empty, "paper", Of( "B5" ) );
            var sized = PrintProfiles.Set( PrintProfiles.Set( paper, "outputProfile", Of( "kindle_pw" ) ), "profileSize", Of( true ) );
            Check( PrintPageSizes.Trim( paper, author ) is { Format.Id: "B5", WidthMicrometers: 250_000, HeightMicrometers: 176_000, Origin: PrintSettingOrigin.Profile }
                && PrintPageSizes.Trim( sized, author ) is { Origin: PrintSettingOrigin.Device, Format.IsCustom: true },
                "A stated paper did not keep the book's orientation, or a hand-over to the device did not win over the @page rule" );
            Check( PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( stated, definition, author ) )
                .SequenceEqual( PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( stated, definition, PrintAuthorStyle.Read( [ "@page { size: A4 landscape } body { font-size: 12pt; text-indent: 16px; line-height: 1.2; hyphens: auto }" ] ) ) ) ),
                "The same profile and CSS resolved differently" );
            return Task.CompletedTask;
        } );

        // Issue #444 (author CSS and @page in the precedence): the author CSS step reads the book's own stylesheets
        // deterministically: the rules a print uses, the cascade between the root element and the body, the @page rule for
        // every page, and only values that convert exactly, so that a relative or unsupported value inherits instead of
        // being guessed.
        await Test( "The book's CSS states print settings from the root, body and @page rules a print uses, by the cascade, and only where a value converts exactly",
            () =>
        {
            Check( PrintAuthorStyle.SettingKeys.All( key => PrintSettingRegistry.Find( key ) is { DocumentCanSupply: true } ) && PrintAuthorStyle.Read( [] ).Values.IsEmpty
                && PrintAuthorStyle.None.Values.IsEmpty && CssPagedMedia.PageSizes.All( size => PaperCatalog.Find( size ) is not null ),
                "The reader names a setting the book cannot supply, an empty book states something, or a CSS page size has no catalog format" );
            // Ten points are 13.333… pixels: decimal rounding must not make a conversion that never ends look exact.
            Check( CssLengths.ToExact( "9pt", "px" ) == 12m && CssLengths.ToExact( "13px", "pt" ) == 9.75m && CssLengths.ToExact( "0", "mm" ) == 0m
                && CssLengths.ToExact( "10pt", "px" ) is null && CssLengths.ToExact( "12pt", "mm" ) is null && CssLengths.ToExact( "1.5em", "pt" ) is null
                && CssLengths.ToExact( "2000000mm", "mm" ) is null && CssLengths.ToMicrometers( "6in" ) == 152_400 && CssLengths.ToMicrometers( "auto" ) is null,
                "An absolute length did not convert exactly, or one that needs rounding, a relative one or an oversized one was taken" );

            var cascade = PrintAuthorStyle.Read( [
                "html { font-size: 9pt; line-height: 1.6 } :root { font-size: 10pt } body { font-size: 12pt !important; text-align: JUSTIFY } body { font-size: 14pt; widows: 3 }",
                "body { widows: 4; orphans: 3 } html { orphans: 5 } body { -webkit-hyphens: auto } :root { text-indent: 12pt } body { text-indent: inherit }" ] );
            Check( cascade.Value( "size" ) == Of( 12m ) && cascade.Value( "leading" ) == Of( 1.6m ) && cascade.Value( "align" ) == Of( "justify" ) && cascade.Value( "widows" ) == Of( 4m )
                && cascade.Value( "orphans" ) == Of( 3m ) && cascade.Value( "hyphenation" ) == Of( true ) && cascade.Value( "indent" ) == Of( 16m )
                && cascade.Find( "size" ) == new AuthorPrintValue( Of( 12m ), PrintAuthorSource.StyleRule ),
                "The body over the root element, :root over html, importance, order, later sheets or inherit were not followed" );

            var converted = PrintAuthorStyle.Read( [
                "@media print { body { font: italic 10pt/1.4 georgia, serif } } @media only screen, print { body { column-count: 2; column-gap: 5mm } }"
                + " @media all { html { text-indent: 9pt } } body { widows: 9; orphans: 1 }" ] );
            Check( converted.Value( "font" ) == Of( "Georgia" ) && converted.Value( "size" ) == Of( 10m ) && converted.Value( "leading" ) == Of( 1.4m ) && converted.Value( "columns" ) == Of( 2m )
                && converted.Value( "columnGap" ) == Of( 5m ) && converted.Value( "indent" ) == Of( 12m ) && converted.Value( "widows" ) is null && converted.Value( "orphans" ) == Of( 1m ),
                "A value for print did not convert exactly into the setting's unit or choice, or a value the setting refuses was taken" );

            // A rule a print does not use states nothing, and a winning value that cannot convert exactly hides the weaker ones.
            var excluded = PrintAuthorStyle.Read( [
                "@media screen { body { font-size: 8pt } } @media print and (min-width: 10cm) { body { widows: 5 } } @supports (hyphens: auto) { body { hyphens: auto } }"
                + " p { text-align: center } body.calibre { orphans: 4 } * { line-height: 2 } html body { column-count: 2 } html { font-size: 12pt; line-height: 1.5 }"
                + " body { font-size: 1.2em; text-indent: 10pt; column-gap: 12pt; font-family: 'Palatino Linotype', Georgia } :root { text-align: start; line-height: 140% }" ] );
            var shorthand = PrintAuthorStyle.Read( [ "html { line-height: 1.5 } body { line-height: 1.3; font: 10px serif }" ] );
            Check( excluded.Values.IsEmpty && shorthand.Value( "size" ) == Of( 7.5m ) && shorthand.Value( "font" ) == Of( "serif" ) && shorthand.Value( "leading" ) is null,
                "A rule a print does not use or a value that does not convert exactly stated a setting, or the font shorthand did not reset the line height: "
                + string.Join( ", ", excluded.Values.Keys.Concat( shorthand.Values.Keys ) ) );

            static ( string? Paper, string? Orientation ) Page( params string[] stylesheets )
            {
                var read = PrintAuthorStyle.Read( stylesheets );
                return ( read.Value( "paper" )?.Text, read.Value( "orientation" )?.Text );
            }
            Check( Page( "@page { size: 6in 9in } @page :first { size: A3 } @page cover { size: letter } @page { size: sideways }" ) == ( "Trade-6x9", "portrait" )
                && Page( "@page { size: 210mm 148mm }" ) == ( "A5", "landscape" ) && Page( "@page { size: 100mm 120mm }" ) == ( "custom:100000x120000", "portrait" )
                && Page( "@page { size: landscape LEDGER }" ) == ( "Tabloid", "landscape" ) && Page( "@page { size: landscape }" ) == ( null, "landscape" )
                && Page( "@page { size: A4 !important } @page { size: A5 }", "@page { size: auto }" ) == ( "A4", "portrait" ) && Page( "@page { size: A4 } @page { size: auto }" ) == ( null, null )
                && Page( "@media print { @page { size: B5 } } @media screen { @page { size: A3 } } @page { size: 1mm 2mm }" ) == ( "B5", "portrait" )
                && PrintAuthorStyle.Read( [ "@page { size: JIS-B5 }" ] ).Find( "paper" ) == new AuthorPrintValue( Of( "JIS-B5" ), PrintAuthorSource.PageRule ),
                "Page-size keywords, lengths, orientations, page selectors, importance or auto were not read as CSS defines them" );
            return Task.CompletedTask;
        } );

        // Issue #444 (source EPUB untouched): reading the book's CSS for print and stating, resolving, resetting or exporting
        // a profile work on the profile alone, so the book keeps the bytes and resources it was opened with.
        await Test( "Reading the book's CSS for print and editing, resolving, resetting or exporting a profile leave the source EPUB and its resources unchanged",
            async () =>
        {
            const string stylesheet = "@page { size: B5 } body { font-size: 12pt; text-indent: 16px }";
            var bytes = await EpubBytes( "package.opf", new Dictionary<string, string>
            {
                [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='css' href='style.css' media-type='text/css'/></manifest><spine><itemref idref='a'/></spine></package>",
                [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' type='text/css' href='style.css'/></head><body><p>Text</p></body></html>",
                [ "style.css" ] = stylesheet
            } );
            var original = bytes.ToArray();
            var book = await Book.LoadBytesAsync( "styled.epub", bytes );
            var resources = book.Resources.Snapshot();
            var author = PrintAuthorStyle.Read( book.StylesheetPaths.Select( path => Book.Decode( book.Resources[ path ] ) ) );
            var profile = PrintProfiles.Set( PrintProfiles.Set( PrintProfiles.Create( "novel", "Novel" ), "indent", Of( 0m ) ), "gutter", Of( 6m ) );
            var resolved = PrintSettingRegistry.All.Select( definition => PrintSettingResolver.Resolve( profile, definition, author ) ).ToArray();
            var reset = Enum.GetValues<PrintSettingGroup>().Aggregate( PrintProfileFile.Parse( PrintProfileFile.Serialize( profile ) ), PrintProfiles.Reset );
            Check( resolved.Count( setting => setting.Origin == PrintSettingOrigin.Document ) == 3 && PrintPageSizes.Trim( profile, author ) is { Format.Id: "B5", Origin: PrintSettingOrigin.Document }
                && PrintProfileFile.Serialize( reset ).Length > 0 && reset.Values.IsEmpty,
                "The book's CSS was not read for print, or the profile was not reset" );
            Check( bytes.SequenceEqual( original ) && book.OriginalContent.SequenceEqual( original ) && ReferenceEquals( book.Resources.Snapshot(), resources )
                && Book.Decode( book.Resources[ "style.css" ] ) == stylesheet,
                "Reading the book for print or changing a profile changed the source EPUB or its resources" );
        } );
    }
}

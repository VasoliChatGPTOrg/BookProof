using Xunit;

namespace Vipl.BookProof.DocumentModel.Contracts;

public sealed partial class DocumentContractSuite
{
    // Issue #42 (EPUB-06): CSS inspection distinguishes specified and inherited values with their selector and source rule
    // location. Issue #498 (TD-51): a rule whose selector does not parse is skipped instead of failing the inspection.
    [ Fact( DisplayName = "CSS inspection shows the applied and overridden declarations with their selectors and lines, inline styles first, and inherited values with their ancestor, skipping a rule whose selector does not parse" ) ]
    public async Task CssInspectionRules()
    {
        const string css = "body { font-family: serif; line-height: 1.5 }\np { font-size: 1em; margin-left: 0 }\np.first { font-size: 1.2em }\np:unknown(x) { font-size: 9em }";
        var book = await ContentsBook( ContentsNavigation );
        book.Resources[ "style.css" ] = [ .. Encoding.UTF8.GetBytes( css ) ];
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><link rel='stylesheet' href='style.css'/></head><body><p class='first' style='font-size: 2em'>Text</p></body></html>";
        using var model = new DesignDocument( source, book, "a.xhtml" );
        var paragraph = model.Blocks.Single();
        var properties = CssInspection.Inspect( model, paragraph, "a.xhtml" ).ToDictionary( property => property.Property );
        var size = properties[ "font-size" ];
        Assert.True( size is { Specified: "2em", InheritedFrom: null, Computed.Length: > 0 }
            && size.Declarations.Select( declaration => ( declaration.Selector, declaration.Applied, declaration.Origin ) ).SequenceEqual( new[]
            {
                ( "style", true, "a.xhtml" ), ( "p.first", false, "style.css" ), ( "p", false, "style.css" )
            } )
            && size.Declarations[ 1 ].Line == 3
            && size.Declarations[ 1 ].Offset == css.IndexOf( "p.first", StringComparison.Ordinal )
            && size.Declarations[ 2 ].Line == 2,
            "The font size cascade was not explained: " + string.Join( "; ", size.Declarations ) );
        Assert.True( properties[ "margin-left" ].Declarations.Single() is { Selector: "p", Applied: true, Line: 2 }, "A declaration from one rule was not shown as applied" );
        Assert.True( properties[ "font-family" ] is { InheritedFrom: "body" } family
            && family.Declarations.All( declaration => declaration is { InheritedFrom: "body", Line: 1 } )
            && properties[ "line-height" ].InheritedFrom == "body",
            "Inherited values did not name their ancestor" );
    }

    // Issue #213: relative CSS lengths terminated Design and the Style inspector; this protects their computation
    // against the nominal reading viewport in Design formatting, CSS inspection, paragraph values and the text
    // projection.
    [ Fact( DisplayName = "Viewport, font-relative and percentage lengths compute against the nominal reading viewport in Design formatting, CSS inspection, paragraph values and the text projection" ) ]
    public async Task RelativeUnits()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Units</title><style>h1 { min-height: 90vh; font-size: 2em; width: 50vw; margin-left: 1rem } p { margin-left: 5vw; text-indent: 2em; width: 50% }</style></head><body><h1>Title</h1><p>Body text</p></body></html>";
        var book = await ContentsBook( ContentsNavigation );
        await book.ReplaceDocumentSourceAsync( "a.xhtml", source, ct: TestContext.Current.CancellationToken );
        using var model = new DesignDocument( source, book, "a.xhtml" );
        var heading = model.Blocks.Single( block => block.LocalName == "h1" );
        var formatting = DesignDocument.Formatting( heading );
        Assert.True( formatting.GetValueOrDefault( "min-height" ) == "921.6px"
            && formatting.GetValueOrDefault( "font-size" ) == "32px"
            && formatting.GetValueOrDefault( "width" ) == "640px"
            && formatting.GetValueOrDefault( "margin-left" ) == "16px",
            "Relative heading lengths were not computed: " + string.Join( "; ", formatting.Where( pair => pair.Key is "min-height" or "font-size" or "width" or "margin-left" ) ) );
        var inspection = CssInspection.Inspect( model, heading, "a.xhtml" ).ToDictionary( property => property.Property );
        Assert.True( inspection[ "min-height" ] is { Specified: "90vh", Computed: "921.6px" }, "CSS inspection did not compute the viewport height" );
        // #677. The selection summary moved to Formatting; Core still computes the values it reads for one paragraph.
        var paragraph = DesignDocument.Formatting( model.Blocks[ ^ 1 ] );
        Assert.True( paragraph.GetValueOrDefault( CssProperties.MarginLeft ) == "64px"
            && paragraph.GetValueOrDefault( CssProperties.TextIndent ) == "32px", "Paragraph values did not compute viewport and font-relative indents" );
        var projection = DefaultProjection( book );
        Assert.True( projection.Text.Contains( "Title", StringComparison.Ordinal )
            && projection.Text.Contains( "Body text", StringComparison.Ordinal ), "The projection lost text styled with relative lengths" );
    }
}

using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #677 (step 2 of the extraction map in docs/design/MODULE-INVENTORY-644.md). The selection summary that the paragraph
    // dialogs show moved from Core to Formatting, and these checks moved with it from CoreSuite.ParagraphFormatting.
    // Issue #15 (EDIT-04): paragraph settings show the actual values of the selection; this protects linked CSS
    // inheritance and paragraph overrides without values taken from inline children.
    [ Fact( DisplayName = "Paragraph values read linked CSS inheritance and paragraph overrides without using inline-child values" ) ]
    public async Task ParagraphValues()
    {
        // The book only carries the linked stylesheet; the document under test is the source below.
        var book = await ChapterBook( ( "book.xhtml", "<p>Carrier</p>" ) );
        book.Resources[ "layout.css" ] = [ .. "body { text-align: right; line-height: 1.75; } p { margin-left: 12px; margin-right: 20px; text-indent: 8px; margin-top: 4px; margin-bottom: 9px; } span { line-height: 3; }"u8 ];
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><link rel='stylesheet' href='layout.css'/></head><body><p id='a'>First <span>inline</span> paragraph</p></body></html>";
        using var model = new DesignDocument( source, book, "book.xhtml" );
        var values = ParagraphFormatting.Read( model, null, 0 );
        var expected = new Dictionary<string, string>
        {
            [ CssProperties.TextAlign ] = "right",
            [ CssProperties.LineHeight ] = "1.75",
            [ CssProperties.MarginLeft ] = "12px",
            [ CssProperties.MarginRight ] = "20px",
            [ CssProperties.TextIndent ] = "8px",
            [ CssProperties.MarginTop ] = "4px",
            [ CssProperties.MarginBottom ] = "9px"
        };
        Assert.Equal( 1, values.Count );
        foreach ( var ( property, value ) in expected )
        {
            Assert.True( values.Values[ property ] == new SelectedCssValue( value, false ), "Unexpected paragraph value for " + property );
        }

        Assert.True( model.Source == source );
    }

    // Issue #15 (EDIT-04): paragraph settings show the actual values of the selection; this protects mixed values
    // in both selection directions and the values the paragraphs share.
    [ Fact( DisplayName = "Paragraph formatting reports mixed values in both selection directions and retains common values" ) ]
    public void RefusedFormatting()
    {
        using var model = new DesignDocument( ParagraphFormattingSource );
        var first = ParagraphFormattingLocation( model, "Alpha" );
        var last = ParagraphFormattingLocation( model, "Beta", "Beta".Length );
        foreach ( var selection in new[]
        {
            new DocumentSelection( first, last ),
            new DocumentSelection( last, first )
        }

        )
        {
            var formatting = ParagraphFormatting.Read( model, selection );
            Assert.Equal( 2, formatting.Count );
            Assert.True( formatting.Values[ CssProperties.MarginLeft ] == new SelectedCssValue( null, true ) );
            Assert.True( formatting.Values[ CssProperties.LineHeight ] == new SelectedCssValue( null, true ) );
            Assert.True( formatting.Values[ CssProperties.TextAlign ] == new SelectedCssValue( "center", false ) );
            Assert.True( formatting.Values[ CssProperties.MarginTop ] == new SelectedCssValue( "5px", false ) );
            Assert.True( formatting.Values[ CssProperties.MarginBottom ] == new SelectedCssValue( "6px", false ) );
        }

        Assert.True( model.Source == ParagraphFormattingSource );
    }

    // Issue #15 (EDIT-04): paragraph settings apply to the selected paragraphs; this protects excluding an empty
    // final endpoint and resolving whole-body and caret selections.
    [ Fact( DisplayName = "Paragraph ranges exclude empty final endpoints and resolve whole-body and caret selections safely" ) ]
    public void ParagraphRanges()
    {
        using var model = new DesignDocument( ParagraphFormattingSource );
        var first = ParagraphFormattingLocation( model, "Alpha" );
        var nextStart = ParagraphFormattingLocation( model, "Beta" );
        foreach ( var selection in new[]
        {
            new DocumentSelection( first, nextStart ),
            new DocumentSelection( nextStart, first )
        }

        )
        {
            Assert.True( model.SelectedBlockIndices( selection ).SequenceEqual( new[] { 0 } ) );
            Assert.Equal( "4px", ParagraphFormatting.Read( model, selection ).Values[ CssProperties.MarginLeft ].Value );
        }

        var body = new DocumentSelection( new( BookSide.Revision, "book.xhtml" )
        {
            SourceOffset = ParagraphFormattingSource.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length
        },
            new( BookSide.Revision, "book.xhtml" )
            {
                SourceOffset = ParagraphFormattingSource.IndexOf( "</body>", StringComparison.Ordinal )
            } );
        Assert.Equal( 2, ParagraphFormatting.Read( model, body ).Count );
        Assert.Equal( 1, ParagraphFormatting.Read( model, new( first, first ), 0 ).Count );
        Assert.Equal( 0, ParagraphFormatting.Read( model, new( first, first with
        {
            Path = "other.xhtml"
        } ) ).Count );
    }

    private const string ParagraphFormattingSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><style>p { text-align: center; margin-top: 5px; margin-bottom: 6px; line-height: 1.5; } #a { margin-left: 4px; } #b { margin-left: 12px; line-height: 2; }</style></head><body><p id='a'>Alpha</p><p id='b'>Beta</p></body></html>";
    // The location in ParagraphFormattingSource of the first occurrence of text, moved by after characters.
    private static DocumentLocation ParagraphFormattingLocation( DesignDocument model, string text, int after = 0 ) => model.LocationAtSource( BookSide.Revision, "book.xhtml", ParagraphFormattingSource.IndexOf( text, StringComparison.Ordinal ) + after );
}

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ParagraphFormattingChecks()
    {
        await Test( "Paragraph values read linked CSS inheritance and paragraph overrides without using inline-child values",
            async () =>
        {
            var book = await Sample( "revision.epub" );
            book.Resources[ "layout.css" ] = [ .. Encoding.UTF8.GetBytes( "body { text-align: right; line-height: 1.75; } p { margin-left: 12px; margin-right: 20px; text-indent: 8px; margin-top: 4px; margin-bottom: 9px; } span { line-height: 3; }" ) ];
            var source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><link rel='stylesheet' href='layout.css'/></head><body><p id='a'>First <span>inline</span> paragraph</p></body></html>";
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
            Check( values.Count == 1 );
            foreach ( var ( property, value ) in expected )
            {
                Check( values.Values[ property ] == new SelectedCssValue( value, false ), "Unexpected paragraph value for " + property );
            }
            Check( model.Source == source );
        } );

        await Test( "Paragraph formatting reports mixed values in both selection directions and retains common values",
            () =>
        {
            var source = ParagraphFormattingSource;
            using var model = new DesignDocument( source );
            var first = model.LocationAtSource( BookSide.Revision, "book.xhtml", source.IndexOf( "Alpha", StringComparison.Ordinal ) );
            var last = model.LocationAtSource( BookSide.Revision, "book.xhtml", source.IndexOf( "Beta", StringComparison.Ordinal ) + 4 );
            foreach ( var selection in new[]
            {
                new DocumentSelection( first, last ), new DocumentSelection( last, first )
            } )
            {
                var formatting = ParagraphFormatting.Read( model, selection );
                Check( formatting.Count == 2 );
                Check( formatting.Values[ CssProperties.MarginLeft ] == new SelectedCssValue( null, true ) );
                Check( formatting.Values[ CssProperties.LineHeight ] == new SelectedCssValue( null, true ) );
                Check( formatting.Values[ CssProperties.TextAlign ] == new SelectedCssValue( "center", false ) );
                Check( formatting.Values[ CssProperties.MarginTop ] == new SelectedCssValue( "5px", false ) );
                Check( formatting.Values[ CssProperties.MarginBottom ] == new SelectedCssValue( "6px", false ) );
            }
            Check( model.Source == source );
            return Task.CompletedTask;
        } );

        await Test( "Paragraph ranges exclude empty final endpoints and resolve whole-body and caret selections safely",
            () =>
        {
            var source = ParagraphFormattingSource;
            using var model = new DesignDocument( source );
            var first = model.LocationAtSource( BookSide.Revision, "book.xhtml", source.IndexOf( "Alpha", StringComparison.Ordinal ) );
            var nextStart = model.LocationAtSource( BookSide.Revision, "book.xhtml", source.IndexOf( "Beta", StringComparison.Ordinal ) );
            foreach ( var selection in new[]
            {
                new DocumentSelection( first, nextStart ), new DocumentSelection( nextStart, first )
            } )
            {
                Check( model.SelectedBlockIndices( selection ).SequenceEqual( new[] { 0 } ) );
                Check( ParagraphFormatting.Read( model, selection ).Values[ CssProperties.MarginLeft ].Value == "4px" );
            }
            var body = new DocumentSelection( new( BookSide.Revision, "book.xhtml" )
            {
                SourceOffset = source.IndexOf( "<body>", StringComparison.Ordinal ) + "<body>".Length
            },
                new( BookSide.Revision, "book.xhtml" )
                {
                    SourceOffset = source.IndexOf( "</body>", StringComparison.Ordinal )
                } );
            Check( ParagraphFormatting.Read( model, body ).Count == 2 );
            Check( ParagraphFormatting.Read( model, new( first, first ), 0 ).Count == 1 );
            Check( ParagraphFormatting.Read( model, new( first, first with
            {
                Path = "other.xhtml"
            } ) ).Count == 0 );
            return Task.CompletedTask;
        } );
    }

    private const string ParagraphFormattingSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Layout</title><style>p { text-align: center; margin-top: 5px; margin-bottom: 6px; line-height: 1.5; } #a { margin-left: 4px; } #b { margin-left: 12px; line-height: 2; }</style></head><body><p id='a'>Alpha</p><p id='b'>Beta</p></body></html>";
}

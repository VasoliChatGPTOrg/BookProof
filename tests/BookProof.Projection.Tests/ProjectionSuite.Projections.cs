using Xunit;

namespace Vipl.BookProof.Projection.Tests;

public sealed partial class ProjectionSuite
{

    // #675. Review compares declared owners by kind and declaring depth, skipping inert wrappers.
    [ Fact ]
    public async Task DeclarationIdentity()
    {
        var original = DefaultProjection( await Html( "<p class='outer'><span class='inner' lang='en'>word</span></p>" ) );
        var inert = DefaultProjection( await Html( "<p class='outer'><span><span class='inner' lang='en'>word</span></span></p>" ) );
        var swapped = DefaultProjection( await Html( "<p class='inner'><span class='outer' role='en'>word</span></p>" ) );
        var token = original.Tokens.First( item => item.Value == "word" );
        Assert.True( original.SameDeclaredStyles( token, inert, token ) );
        Assert.True( original.SameSemantics( token, inert, token ) );
        Assert.False( original.SameDeclaredStyles( token, swapped, token ) );
        Assert.False( original.SameSemantics( token, swapped, token ) );
    }

    // Introduced by d76ec3f5 "Freeze resource snapshots and split text projection into focused phases" (no issue
    // cited): every phase keeps the text offsets, styles, page markers and referenced-first note order for each
    // comparison option. Issue #501 (TD-54) removed the inline annotation list, which nothing has read since the
    // MainWindow that drew it was retired (502a5459); page markers and note references stay covered by
    // Pages and ReferencePositions below. Issue #611 removed ReferencePages, which only this check read: the page of a note
    // reference is the page at its position, and the notes section repeats that page where the note starts.
    [ Fact( DisplayName = "Projection phases preserve offsets styles pages and referenced-first note order across every option" ) ]
    public async Task ProjectionPhases()
    {
        var book = await Html( "<p><strong>A\u0301</strong>😀<span id='pg' role='doc-pagebreak' aria-label='7'></span>B<a id='r2' epub:type='noteref' href='#n2'>[2]</a>C<a id='r1' epub:type='noteref' href='#n1'>[1]</a></p>" + "<p class='gone'>Hidden</p>" + "<aside id='n1' epub:type='footnote'><a href='#r1'>back</a><p>First hy\u00adphen</p></aside>" + "<aside id='n2' epub:type='footnote'><a href='#r2'>back</a><p>Second <em>note</em>😀</p><aside id='nested' epub:type='footnote'><p>Nested</p></aside></aside>" + "<aside id='orphan' epub:type='footnote'><p>Orphan</p></aside>", "<style>.gone { display:none }</style>" );
        const string notes = "Second note😀\nFirst hy\u00adphen\nNested\nOrphan\n";
        var variants =
            from scope in Enum.GetValues<TextScope>()
            from includeHidden in new[] { false, true }

            from ignoreWhitespace in new[] { false, true }

            from ignoreSoftHyphens in new[] { false, true }

            select new CompareOptions( ignoreWhitespace, ignoreSoftHyphens, includeHidden, scope );
        foreach ( var options in variants )
        {
            var scope = options.Scope;
            var projection = TextProjection.Build( book, options, cancellationToken: TestContext.Current.CancellationToken );
            var main = "A\u0301😀BC\n" + ( options.IncludeHidden ? "Hidden\n" : "" );
            var expected = scope switch
            {
                TextScope.MainText => main,
                TextScope.Footnotes => notes,
                _ => main + notes
            };
            Assert.True( projection.Text == expected, options + ": " + projection.Text );
            Assert.True( projection.Tokens.All( token => projection.Text.Substring( token.Start, token.Length ) == token.Value ) );
            var scalars = projection.Tokens.Where( token => token.Value == "😀" ).ToArray();
            Assert.True( scalars.Length == ( scope == TextScope.All ? 2 : 1 ) && scalars.All( token => token.Length == 2 ) );
            Assert.Equal( ( scope == TextScope.Footnotes ? 0 : 1 ) + ( scope == TextScope.MainText ? 0 : 2 ), projection.Pages.Count );
            Assert.All( projection.Pages, page => Assert.Equal( "7", page.Label ) );
            if ( scope != TextScope.Footnotes )
            {
                Assert.Contains( projection.Segments, segment => segment.Node.Data == "A\u0301"
                    && segment.Style.Bold
                    && segment is { Start: 0, Length: 2 } );
                Assert.True( projection.ReferencePositions.Values.Order().SequenceEqual( new[] { 5, 6 } ) );
                Assert.All( projection.ReferencePositions.Values, position => Assert.True( projection.PageAt( position ) is { Label: "7", Position: 4 } ) );
            }

            if ( scope == TextScope.MainText )
                continue;

            Assert.True( projection.Blocks.Where( block => block.Label.Length > 0 ).Select( block => block.Label ).Distinct().SequenceEqual( new[]
            {
                "Footnote [2]", "Footnote [1]", "Footnote Unreferenced note nested", "Footnote Unreferenced note orphan"
            } ) );
            Assert.Equal( projection.Blocks.Where( block => block.Label is "Footnote [2]" or "Footnote [1]" ).Select( block => block.Start ),
                projection.Pages.TakeLast( 2 ).Select( page => page.Position ) );
        }
    }

    // #724. Unsupported lengths must not lose readable text or negate the explicit hidden attribute.
    [ Fact( DisplayName = "Projection retains text with invalid CSS and respects explicit hiding" ) ]
    public async Task InvalidStyleVisibility()
    {
        var book = await Html( "<p>Keep</p><p hidden='hidden'>Omit</p>", "<style>p { margin: 1zz }</style>" );
        var text = DefaultProjection( book ).Text;
        Assert.Contains( "Keep", text );
        Assert.DoesNotContain( "Omit", text );
    }

    [ Fact( DisplayName = "CSS-hidden content can be explicitly included" ) ]
    public async Task HiddenContent()
    {
        var a = await Html( "<p>Vidljivo</p><p class='gone'>Sakriveno</p>", "<style>.gone{display:none}</style>" );
        Assert.DoesNotContain( "Sakriveno", DefaultProjection( a ).Text );
        Assert.Contains( "Sakriveno", TextProjection.Build( a, new CompareOptions( IncludeHidden: true ), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }

    [ Fact( DisplayName = "Script content is excluded and flagged" ) ]
    public async Task ScriptContent()
    {
        var a = await Html( "<p>Text</p><script>alert('junk')</script>" );
        Assert.DoesNotContain( "alert", DefaultProjection( a ).Text );
    }

    [ Fact( DisplayName = "PDF mapping supports offsets, repeated labels and piecewise anchors" ) ]
    public void PdfMapping()
    {
        var pages = new List<PageMarker>
        {
            new( "a#p1", "1", "a", 0, 0 ),
            new( "b#p1", "1", "b", 10, 1 ),
            new( "b#p2", "2", "b", 20, 2 ),
            new( "b#p3", "3", "b", 30, 3 )
        };
        var map = new PageMapping
        {
            Offset = 4
        };
        Assert.Equal( 6, map.Resolve( pages[ 2 ], pages ) );
        map.Calibrate( pages[ 1 ], 10 );
        Assert.Equal( 11, map.Resolve( pages[ 2 ], pages ) );
        map.Calibrate( pages[ 3 ], 15 );
        Assert.Equal( 15, map.Resolve( pages[ 3 ], pages ) );
        Assert.Equal( 5, map.Resolve( pages[ 0 ], pages ) );
    }
}

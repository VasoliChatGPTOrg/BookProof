using Xunit;

namespace Vipl.BookProof.DocumentNavigation.Tests;

public sealed partial class DocumentNavigationSuite
{
    // Introduced by commit 7f799be3 ("Add downloadable desktop builds and tabbed EPUB source workspace"); no issue
    // is recorded for it. It protects outline offsets that point at their own tags with duplicate headings and CRLF
    // line ends.
    [ Fact( DisplayName = "Source outline offsets target tags, including duplicate headings and CRLF" ) ]
    public void TargetsDuplicateHeadings()
    {
        const string source = "<!-- <h1>Fake</h1> -->\r\n<html><body><h1>Ćirilica</h1>\r\n<h1>Ćirilica</h1><p id='p2' title='a > b'>Text</p></body></html>";
        var outline = SourceOutline.Read( source );
        Assert.True( outline.Count == 3 );
        Assert.True( outline[ 0 ].Offset == source.IndexOf( "<h1>Ćirilica", StringComparison.Ordinal ) );
        Assert.True( outline[ 1 ].Offset == source.LastIndexOf( "<h1>Ćirilica", StringComparison.Ordinal ) );
        Assert.StartsWith( "<p id='p2'", source[ outline[ 2 ].Offset .. ], StringComparison.Ordinal );
        Assert.True( outline[ 2 ].Id == "p2" );
    }

    // Issue #125 (FLOW-07): printed EPUB page labels stay distinct from editor pages; this protects the source
    // outline entries for printed pages, including labels without IDs.
    [ Fact( DisplayName = "Source outline explicitly identifies printed EPUB pages including labels without IDs" ) ]
    public void ResolvesPageLabels()
    {
        const string source = "<html><head><title>Outline</title></head><body><h1>Heading</h1><p><span role='doc-pagebreak' aria-label='vii'></span>Text <span id='numbered' role='doc-pagebreak' aria-label='42'></span>tail.</p></body></html>";
        var outline = SourceOutline.Read( source );
        var pages = outline.Where( m => m.Kind == SourceLandmarkKind.PrintedPage ).ToArray();
        Assert.True( pages is [ { Id: null, PrintedLabel: "vii", Label: "EPUB page vii" }, _ ] );
        Assert.True( pages[ 1 ].Label == "EPUB page 42 · #numbered" && source[ pages[ 0 ].Offset .. ].StartsWith( "<span role=", StringComparison.Ordinal ) );
        Assert.StartsWith( "h1", outline.Single( m => m.Kind == SourceLandmarkKind.Heading ).Label, StringComparison.Ordinal );
    }
}

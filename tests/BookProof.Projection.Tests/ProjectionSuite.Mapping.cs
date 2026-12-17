using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.Projection.Tests;

public sealed partial class ProjectionSuite
{
    [ Fact( DisplayName = "PDF mapping never clamps invalid or overflowing indices into a plausible page" ) ]
    public void PdfMappingSafety()
    {
        var first = new PageMarker( "a#one", "1", "a", 0, 0 );
        var second = new PageMarker( "a#two", "2", "a", 10, 1 );
        var pages = new[] { first, second };
        var map = new PageMapping
        {
            Offset = - 4
        };
        Assert.True( map.Resolve( first, pages ) is null );
        map.Offset = int.MaxValue;
        Assert.True( map.Resolve( second, pages ) is null );
        map.Calibrate( first, int.MaxValue );
        Assert.True( map.Resolve( second, pages ) is null );
    }
}

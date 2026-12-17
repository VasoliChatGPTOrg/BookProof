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

    // #643. Project history should record a removal only if the requested calibration existed.
    [ Fact ]
    public void RemoveOnlyMatchingCalibration()
    {
        var first = new PageMarker( "a#one", "1", "a", 0, 0 );
        var second = new PageMarker( "a#two", "2", "a", 10, 1 );
        var map = new PageMapping();
        map.Calibrate( first, 3 );
        map.Calibrate( second, 8 );
        Assert.True( map.RemoveAnchors( first.Key ) );
        Assert.False( map.RemoveAnchors( first.Key ) );
        Assert.Equal( second.Key, Assert.Single( map.Anchors ).MarkerKey );
    }
}

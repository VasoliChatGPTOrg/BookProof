using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;
using static Vipl.BookProof.Build.Tests.Repository;

namespace Vipl.BookProof.Build.Tests;

// #518. The packages of both mobile heads had no icon, which the App Store refuses and the Android launcher replaces by its own.
public sealed class MobileIconTests
{
    private static readonly XElement Brand = XDocument.Load( Path.Combine( Root, "src/BookProof.App/Assets/Brand/bookproof.svg" ) ).Root!;

    [ Fact ]
    public void AndroidDrawsTheBrandMarkInsideTheCircleOfTheLauncher()
    {
        XNamespace android = "http://schemas.android.com/apk/res/android";
        var resources = Path.Combine( Root, "src/BookProof.Android/Resources" );
        var vector = XDocument.Load( Path.Combine( resources, "drawable/brand_mark.xml" ) ).Root!;
        var group = vector.Element( "group" )!;
        var mark = Brand.Elements().Single( element => ( string? ) element.Attribute( "id" ) == "mark" );
        Assert.Equal( ( string? ) mark.Attribute( "d" ), ( string? ) group.Element( "path" )!.Attribute( android + "pathData" ) );

        // Launchers show the middle 66 of the 108 units; the mark covers 6 to 18.7 and 4 to 20 of its own 24.
        var scale = Number( group, "scaleX" );
        var offset = Number( group, "translateX" );
        ( double X, double Y )[] corners = [ ( 6, 4 ), ( 18.7, 4 ), ( 6, 20 ), ( 18.7, 20 ) ];
        Assert.All( corners, corner => Assert.InRange( double.Hypot( corner.X * scale + offset - 54, corner.Y * scale + offset - 54 ), 0, 33 ) );

        var color = XDocument.Load( Path.Combine( resources, "values/colors.xml" ) ).Root!.Element( "color" )!.Value;
        Assert.Equal( Brand.Elements().Single( element => element.Name.LocalName == "rect" ).Attribute( "fill" )!.Value, color );
        Assert.Contains( "Icon = \"@mipmap/ic_launcher\"", File.ReadAllText( Path.Combine( Root, "src/BookProof.Android/MainActivity.cs" ) ), StringComparison.Ordinal );
        Assert.True( File.Exists( Path.Combine( resources, "mipmap-anydpi/ic_launcher.xml" ) ) );
        return;

        double Number( XElement element, string name ) => double.Parse( element.Attribute( android + name )!.Value, CultureInfo.InvariantCulture );
    }

    // The App Store takes one opaque picture of 1024 pixels from the asset catalog that the project names.
    [ Fact ]
    public void AppStoreIconIsOpaqueAndNamedByTheProject()
    {
        const int edge = 1024;
        const int opaqueColor = 2;
        var name = XDocument.Load( Path.Combine( Root, "src/BookProof.iOS/BookProof.iOS.csproj" ) ).Descendants( "AppIcon" ).Single().Value;
        var folder = Path.Combine( Root, "src/BookProof.iOS/Assets.xcassets", name + ".appiconset" );
        using var contents = JsonDocument.Parse( File.ReadAllText( Path.Combine( folder, "Contents.json" ) ) );
        var picture = File.ReadAllBytes( Path.Combine( folder, contents.RootElement.GetProperty( "images" )[ 0 ].GetProperty( "filename" ).GetString()! ) ).AsSpan();
        Assert.Equal( ( edge, edge, opaqueColor ),
            ( BinaryPrimitives.ReadInt32BigEndian( picture[ 16 .. ] ), BinaryPrimitives.ReadInt32BigEndian( picture[ 20 .. ] ), picture[ 25 ] ) );
    }
}

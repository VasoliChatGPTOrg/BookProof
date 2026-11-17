using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace BookProof.App;

/// <summary>The application mark is a separate vector asset, never an action-icon mask or font glyph.</summary>
internal static class BrandMark
{
    private static readonly StreamGeometry Geometry = ReadGeometry( );
    internal static Border Create( )
    {
        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry,
            Classes =
            {
                "studio-brand-mark"
            }
        };
        var logo = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius( 4 ),
            Classes =
            {
                "studio-logo"
            },
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = new Canvas
                {
                    Width = 24,
                    Height = 24,
                    Children =
                    {
                        mark
                    }
                }
            }
        };
        // Adjacent BookProof text is the accessible application name; the mark is decorative.
        AutomationProperties.SetAccessibilityView( logo, AccessibilityView.Raw );
        return logo;
    }
    private static StreamGeometry ReadGeometry( )
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Brand/bookproof.svg" ) );
        var svg = XDocument.Load( stream );
        XNamespace ns = "http://www.w3.org/2000/svg";
        if ( ( string? ) svg.Root?.Attribute( "viewBox" ) != "0 0 24 24" )
        {
            throw new InvalidDataException( "The BookProof mark must use its canonical 24-unit view box." );
        }

        var path = svg.Descendants( ns + "path" ).Single( element=>( string? ) element.Attribute( "id" ) == "mark" );
        return StreamGeometry.Parse( "F0 " + ( ( string? ) path.Attribute( "d" ) ?? throw new InvalidDataException( "The BookProof mark has no vector path." ) ) );
    }
}

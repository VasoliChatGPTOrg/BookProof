using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.Platform;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Shell;

/// <summary>The application mark is a separate vector asset, never an action-icon mask or font glyph.</summary>
internal static class BrandMark
{
    /// <summary>The brand SVG is drawn on this canonical square grid.</summary>
    private const double CanonicalGridSize = 24;
    private static readonly string CanonicalViewBox = $"0 0 {CanonicalGridSize} {CanonicalGridSize}";
    private static readonly StreamGeometry Geometry = ReadGeometry();

    internal static Border Create()
    {
        var mark = new Path
        {
            Data = Geometry,
            Classes = { StudioClasses.BrandMark }
        };
        var logo = new Border
        {
            Classes = { StudioClasses.Logo },
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = new Canvas
                {
                    Width = CanonicalGridSize,
                    Height = CanonicalGridSize,
                    Children = { mark }
                }
            }
        };
        // Adjacent BookProof text is the accessible application name; the mark is decorative.
        AutomationProperties.SetAccessibilityView( logo, AccessibilityView.Raw );
        return logo;
    }

    private static StreamGeometry ReadGeometry()
    {
        using var stream = AssetLoader.Open( new Uri( "avares://BookProof/Assets/Brand/bookproof.svg" ) );
        var svg = XDocument.Load( stream );
        XNamespace ns = "http://www.w3.org/2000/svg";
        if ( ( string? ) svg.Root?.Attribute( "viewBox" ) != CanonicalViewBox )
        {
            throw new InvalidDataException( UiText.TheBookProofMarkMustUseItsCanonical24Unit );
        }

        var path = svg.Descendants( ns + "path" ).Single( element => ( string? ) element.Attribute( "id" ) == "mark" );
        return StreamGeometry.Parse( "F0 " + ( ( string? ) path.Attribute( "d" ) ?? throw new InvalidDataException( UiText.TheBookProofMarkHasNoVectorPath ) ) );
    }
}

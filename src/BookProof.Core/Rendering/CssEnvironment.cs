using AngleSharp;
using AngleSharp.Css;
using AngleSharp.Css.Dom;
using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

/// <summary>
/// The CSS environment for parsed book documents. AngleSharp resolves viewport-relative and other relative lengths
/// against a render device and throws without one, so every document gets a nominal reading viewport and base font size.
/// Design lays out text by its own width; these values only make lengths such as <c>90vh</c> or <c>5vw</c> computable.
/// </summary>
internal static class CssEnvironment
{
    private const int ViewportWidth = 1280;
    private const int ViewportHeight = 1024;
    private const int BaseFontSize = 16;

    internal static readonly IConfiguration Configuration = AngleSharp.Configuration.Default.WithCss().WithRenderDevice( new DefaultRenderDevice
    {
        ViewPortWidth = ViewportWidth,
        ViewPortHeight = ViewportHeight,
        DeviceWidth = ViewportWidth,
        DeviceHeight = ViewportHeight,
        FontSize = BaseFontSize
    } );

    /// <summary>
    /// The element's computed style, or null when it cannot be computed. AngleSharp computes eagerly and rejects lengths it
    /// cannot resolve with <see cref="ArgumentException"/>; formatting views then show specified values without computed ones.
    /// </summary>
    internal static ICssStyleDeclaration? ComputedStyle( IElement element )
    {
        try
        {
            return element.Owner?.DefaultView?.GetComputedStyle( element );
        }
        catch ( ArgumentException )
        {
            return null;
        }
    }
}

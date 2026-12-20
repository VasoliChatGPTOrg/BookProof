using static Vipl.BookProof.SourceEditing.XmlVocabulary;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The SVG and MathML elements an EPUB content document or image commonly uses.</summary>
internal static class GraphicsVocabulary
{
    private static readonly XmlAttributeRule[] Box = Attributes( "x", "y", "width", "height" );
    private static readonly XmlAttributeRule AspectRatio = Attribute( "preserveAspectRatio", "none", "xMidYMid meet", "xMidYMid slice", "xMinYMin meet", "xMaxYMax meet" );
    private static readonly XmlAttributeRule[] Reference = [ From( "href", XmlValueSource.ResourceTargets ), From( "xlink:href", XmlValueSource.ResourceTargets ) ];
    private static readonly XmlAttributeRule[] Gradient = [ Attribute( "gradientUnits", "userSpaceOnUse", "objectBoundingBox" ), Attribute( "gradientTransform" ), Attribute( "spreadMethod", "pad", "reflect", "repeat" ) ];
    private static readonly XmlAttributeRule[] Truth = [ Attribute( "stretchy", "true", "false" ), Attribute( "fence", "true", "false" ), Attribute( "separator", "true", "false" ), Attribute( "largeop", "true", "false" ) ];
    private static readonly XmlAttributeRule[] Alignment = [ Attribute( "columnalign", "left", "center", "right" ), Attribute( "rowalign", "top", "bottom", "center", "baseline", "axis" ) ];

    private static readonly string[] SvgContainers =
        [ "g", "defs", "symbol", "a", "switch", "clipPath", "mask", "marker", "pattern", "filter", "title", "desc", "metadata", "style", "tspan", "textPath", "feMerge" ];

    private static readonly string[] MathLayout =
    [
        "mrow",
        "mi",
        "mn",
        "mtext",
        "mspace",
        "ms",
        "msqrt",
        "mroot",
        "mstyle",
        "merror",
        "mpadded",
        "mphantom",
        "msub",
        "msup",
        "msubsup",
        "munder",
        "mover",
        "munderover",
        "mmultiscripts",
        "mprescripts",
        "mtr",
        "semantics",
        "annotation",
        "annotation-xml"
    ];

    internal static readonly XmlVocabulary Svg = new( XmlNamespaces.Svg,
        "svg",
        new Dictionary<string, XmlElementRule>( SvgContainers.Select( name => KeyValuePair.Create( name, Leaf ) ), StringComparer.Ordinal )
        {
            [ "svg" ] = new( [], [ .. Box, Attribute( "viewBox" ), AspectRatio, Attribute( "version", "1.1" ) ] ),
            [ "use" ] = new( [], [ .. Box, .. Reference ] ),
            [ "image" ] = new( [], [ .. Box, .. Reference, AspectRatio ] ),
            [ "foreignObject" ] = new( [], Box ),
            [ "rect" ] = new( [], [ .. Box, .. Attributes( "rx", "ry" ) ] ),
            [ "circle" ] = new( [], Attributes( "cx", "cy", "r" ) ),
            [ "ellipse" ] = new( [], Attributes( "cx", "cy", "rx", "ry" ) ),
            [ "line" ] = new( [], Attributes( "x1", "y1", "x2", "y2" ) ),
            [ "polyline" ] = new( [], Attributes( "points" ) ),
            [ "polygon" ] = new( [], Attributes( "points" ) ),
            [ "path" ] = new( [], Attributes( "d", "pathLength" ) ),
            [ "text" ] = new( [],
                [ .. Attributes( "x", "y", "dx", "dy", "font-family", "font-size", "font-weight" ), Attribute( "text-anchor", "start", "middle", "end" ) ] ),
            [ "linearGradient" ] = new( [], [ .. Attributes( "x1", "y1", "x2", "y2" ), .. Gradient ] ),
            [ "radialGradient" ] = new( [], [ .. Attributes( "cx", "cy", "r", "fx", "fy" ), .. Gradient ] ),
            [ "stop" ] = new( [], Attributes( "offset", "stop-color", "stop-opacity" ) ),
            [ "feGaussianBlur" ] = new( [], Attributes( "in", "stdDeviation", "result" ) ),
            [ "feOffset" ] = new( [], Attributes( "in", "dx", "dy", "result" ) ),
            [ "feMergeNode" ] = new( [], Attributes( "in" ) )
        },
        [
            .. Attributes( "id", "class", "style", "transform", "fill", "stroke", "stroke-width", "stroke-dasharray", "opacity", "fill-opacity", "stroke-opacity", "clip-path", "mask", "filter" ),
            Attribute( "fill-rule", "nonzero", "evenodd" ),
            Attribute( "stroke-linecap", "butt", "round", "square" ),
            Attribute( "stroke-linejoin", "miter", "round", "bevel" ),
            Attribute( "visibility", "visible", "hidden", "collapse" ),
            Attribute( "xml:lang" )
        ],
        true );

    internal static readonly XmlVocabulary MathMl = new( XmlNamespaces.MathMl,
        "math",
        new Dictionary<string, XmlElementRule>( MathLayout.Select( name => KeyValuePair.Create( name, Leaf ) ), StringComparer.Ordinal )
        {
            [ "math" ] = new( [], [ Attribute( "display", "block", "inline" ), Attribute( "alttext" ) ] ),
            [ "mo" ] = new( [], [ Attribute( "form", "prefix", "infix", "postfix" ), .. Truth, .. Attributes( "lspace", "rspace", "minsize", "maxsize" ) ] ),
            [ "mfrac" ] = new( [], Attributes( "linethickness" ) ),
            [ "mtable" ] = new( [], Alignment ),
            [ "mtd" ] = new( [], [ .. Alignment, .. Attributes( "columnspan", "rowspan" ) ] )
        },
        [
            .. Attributes( "id", "class", "style", "mathcolor", "mathbackground", "mathsize", "href" ),
            Attribute( "dir", "ltr", "rtl" ),
            Attribute( "displaystyle", "true", "false" ),
            Attribute( "mathvariant", "normal", "bold", "italic", "bold-italic", "double-struck", "script", "fraktur", "sans-serif", "monospace" )
        ],
        true );
}

namespace BookProof.Core;

/// <summary>Reading geometry in view pixels; never serialized into book markup or CSS.</summary>
public sealed class DocumentPresentation
{
    public double Width
    {
        get; set;
    } = 740;
    public double Height
    {
        get; set;
    } = 740 * 1.4142;
    public double Top
    {
        get; set;
    } = 25;
    public double Bottom
    {
        get; set;
    } = 25;
    public double Left
    {
        get; set;
    } = 25;
    public double Right
    {
        get; set;
    } = 25;
    public bool FitToPane
    {
        get; set;
    } = true;
    public static DocumentPresentation Normalize( DocumentPresentation? value )
    {
        static double Number( double? value, double min, double max, double fallback )=>value is { } n && double.IsFinite( n ) ? Math.Clamp( n, min, max ):fallback;
        var width = Number( value?.Width, 240, 2400, 740 );
        var height = Number( value?.Height, 240, 3600, 740 * 1.4142 );
        return new( )
        {
            Width = width,
            Height = height,
            FitToPane = value?.FitToPane ?? true,
            Top = Number( value?.Top, 0, height * .3, 25 ),
            Bottom = Number( value?.Bottom, 0, height * .3, 25 ),
            Left = Number( value?.Left, 0, width * .3, 25 ),
            Right = Number( value?.Right, 0, width * .3, 25 )
        };
    }
}

namespace BookProof.Core;

public enum DocumentTypography
{
    Book, Proofing
}

public enum ReadingFont
{
    Book, Serif, SansSerif, Monospace
}

/// <summary>Reading geometry in view pixels; never serialized into book markup or CSS.</summary>
public sealed class DocumentPresentation
{
    public const double MaximumMarginFraction = .3;
    public const int MinimumDimension = 240;
    public const int MaximumWidth = 2400;
    public const int MaximumHeight = 3600;
    private const int DefaultWidth = 740;
    private const double DefaultHeight = DefaultWidth * 1.4142;
    private const int DefaultMargin = 25;

    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    public double Top { get; set; } = DefaultMargin;
    public double Bottom { get; set; } = DefaultMargin;
    public double Left { get; set; } = DefaultMargin;
    public double Right { get; set; } = DefaultMargin;
    public bool FitToPane { get; set; } = true;
    public DocumentTypography Typography { get; set; }
    public ReadingFont Font { get; set; }

    public static DocumentPresentation Normalize( DocumentPresentation? value )
    {
        static double Number( double? value, double min, double max, double fallback ) => value is { } n && double.IsFinite( n ) ? Math.Clamp( n, min, max ) : fallback;
        var width = Number( value?.Width, MinimumDimension, MaximumWidth, DefaultWidth );
        var height = Number( value?.Height, MinimumDimension, MaximumHeight, DefaultHeight );
        return new()
        {
            Width = width,
            Height = height,
            FitToPane = value?.FitToPane ?? true,
            Typography = value is not null && Enum.IsDefined( value.Typography ) ? value.Typography : DocumentTypography.Book,
            Font = value is not null && Enum.IsDefined( value.Font ) ? value.Font : ReadingFont.Book,
            Top = Number( value?.Top, 0, height * MaximumMarginFraction, DefaultMargin ),
            Bottom = Number( value?.Bottom, 0, height * MaximumMarginFraction, DefaultMargin ),
            Left = Number( value?.Left, 0, width * MaximumMarginFraction, DefaultMargin ),
            Right = Number( value?.Right, 0, width * MaximumMarginFraction, DefaultMargin )
        };
    }
}

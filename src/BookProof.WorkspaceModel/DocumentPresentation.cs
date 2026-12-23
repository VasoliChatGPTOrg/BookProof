namespace Vipl.BookProof.WorkspaceModel;

public enum DocumentTypography
{
    Book, Proofing
}

public enum ReadingFont
{
    Book, Serif, SansSerif, Monospace
}

/// <summary>Shared Design geometry for the two text sources in a comparison.</summary>
public sealed record UniformComparison
{
    public const int MinimumPointSize = 8;
    public const int MaximumPointSize = 32;
    public const int MinimumColumnWidth = DocumentPresentation.MinimumDimension;
    public const int MaximumColumnWidth = 1000;
    private const double PixelsPerPoint = 96.0 / 72;

    public bool Enabled { get; init; }
    public ReadingFont Font { get; init; } = ReadingFont.Serif;
    public int PointSize { get; init; } = 12;
    public int ColumnWidth { get; init; } = 520;
    public double Zoom { get; init; } = DocumentViewState.DefaultZoom;

    public double FontPixels() => PointSize * PixelsPerPoint * Zoom;

    internal static UniformComparison Normalize( UniformComparison? value )
    {
        var settings = value ?? new();
        return settings with
        {
            Font = settings.Font is ReadingFont.SansSerif or ReadingFont.Monospace ? settings.Font : ReadingFont.Serif,
            PointSize = Math.Clamp( settings.PointSize, MinimumPointSize, MaximumPointSize ),
            ColumnWidth = Math.Clamp( settings.ColumnWidth, MinimumColumnWidth, MaximumColumnWidth ),
            Zoom = DocumentViewState.NormalizeZoom( settings.Zoom )
        };
    }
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

    /// <summary>A column count that lets the reading view choose as many columns as the pane's width holds.</summary>
    public const int AutomaticColumns = 0;

    /// <summary>The most text columns the continuous reading flow sets side by side.</summary>
    public const int MaximumColumns = 6;

    public double Width { get; set; } = DefaultWidth;
    public double Height { get; init; } = DefaultHeight;
    public double Top { get; set; } = DefaultMargin;
    public double Bottom { get; set; } = DefaultMargin;
    public double Left { get; set; } = DefaultMargin;
    public double Right { get; set; } = DefaultMargin;
    public bool FitToPane { get; set; } = true;
    public DocumentTypography Typography { get; set; }
    public ReadingFont Font { get; set; }

    /// <summary>Text columns of the continuous reading flow: one, a fixed count, or <see cref="AutomaticColumns"/>.</summary>
    public int Columns { get; set; } = 1;

    /// <summary>Whether text that begins a printed page of the source also begins a column, when there is more than one (#434).</summary>
    public bool ColumnsBreakAtPages { get; set; }

    public static DocumentPresentation Normalize( DocumentPresentation? value )
    {
        var width = Number( value?.Width, MinimumDimension, MaximumWidth, DefaultWidth );
        var height = Number( value?.Height, MinimumDimension, MaximumHeight, DefaultHeight );
        return new()
        {
            Width = width,
            Height = height,
            FitToPane = value?.FitToPane ?? true,
            Typography = value is not null && Enum.IsDefined( value.Typography ) ? value.Typography : DocumentTypography.Book,
            Font = value is not null && Enum.IsDefined( value.Font ) ? value.Font : ReadingFont.Book,
            Columns = Math.Clamp( value?.Columns ?? 1, AutomaticColumns, MaximumColumns ),
            ColumnsBreakAtPages = value?.ColumnsBreakAtPages ?? false,
            Top = Number( value?.Top, 0, height * MaximumMarginFraction, DefaultMargin ),
            Bottom = Number( value?.Bottom, 0, height * MaximumMarginFraction, DefaultMargin ),
            Left = Number( value?.Left, 0, width * MaximumMarginFraction, DefaultMargin ),
            Right = Number( value?.Right, 0, width * MaximumMarginFraction, DefaultMargin )
        };
        static double Number( double? value, double min, double max, double fallback ) => value is { } n && double.IsFinite( n ) ? Math.Clamp( n, min, max ) : fallback;
    }
}

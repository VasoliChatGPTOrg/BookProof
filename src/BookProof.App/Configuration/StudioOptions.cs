namespace Vipl.BookProof.App.Configuration;

/// <summary>
/// The options of the "Studio" section. The configuration binding generator assigns only public setters and skips an init
/// accessor without a diagnostic, so these properties stay settable; nothing changes them after the options factory has
/// bound and validated them.
/// </summary>
internal sealed class StudioOptions
{
    internal const string SectionName = "Studio";

    public StudioWindowOptions Window { get; set; } = new();
    public OperationTimingOptions Timing { get; set; } = new();
    public PdfCacheOptions Pdf { get; set; } = new();
    public DesignViewOptions Design { get; set; } = new();
    public PrintPreviewOptions Print { get; set; } = new();

    internal bool IsValid => Window.IsValid && Timing.IsValid && Pdf.IsValid && Design.IsValid && Print.IsValid;
}

/// <summary>
/// The print preview (#446): how long edits must pause before the print is laid out again, the bounded cache of page
/// images, the highest resolution a zoomed page is rendered at again (#591), and the display calibration of actual size.
/// </summary>
internal sealed class PrintPreviewOptions
{
    private const int MaximumRefreshMilliseconds = 60_000;
    private const double MinimumCalibrationPercent = 25, MaximumCalibrationPercent = 400, FullPercent = 100;

    public int RefreshMilliseconds { get; set; } = 400;
    public int CachedPages { get; set; } = 48;
    public long CacheBytes { get; set; } = 96L * 1024 * 1024;
    public int PreviewDpi { get; set; } = 110;

    /// <summary>The highest resolution a page zoomed beyond <see cref="PreviewDpi"/> is rendered at again, so that it stays sharp.</summary>
    public int MaximumZoomDpi { get; set; } = 440;
    public int ConcurrentRenders { get; set; } = 2;

    /// <summary>What the display really shows of a length it reports, in percent; 100 where a ruler agrees with actual size.</summary>
    public double DisplayCalibrationPercent { get; set; } = FullPercent;

    /// <summary>Device-independent pixels the display really shows for one it reports.</summary>
    internal double DisplayCalibration => DisplayCalibrationPercent / FullPercent;

    /// <summary>The page image cache of one print PDF, under the same limits as the scan's cache.</summary>
    internal PdfCacheOptions Cache => CacheAt( PreviewDpi );

    internal bool IsValid => RefreshMilliseconds is >= 0 and <= MaximumRefreshMilliseconds && Cache.IsValid && MaximumZoomDpi >= PreviewDpi && CacheAt( MaximumZoomDpi ).IsValid
        && DisplayCalibrationPercent is >= MinimumCalibrationPercent and <= MaximumCalibrationPercent;

    /// <summary>The page image cache of one print PDF at a resolution, under the same limits.</summary>
    internal PdfCacheOptions CacheAt( int dpi ) => new()
    {
        CachedPages = CachedPages,
        CacheBytes = CacheBytes,
        PreviewDpi = dpi,
        ConcurrentRenders = ConcurrentRenders,
        MaximumInputMiB = 1
    };
}

internal sealed class DesignViewOptions
{
    public int VirtualizationThreshold { get; set; } = 200;
    public double OverscanViewports { get; set; } = 1;

    internal bool IsValid => VirtualizationThreshold > 0 && double.IsFinite( OverscanViewports ) && OverscanViewports >= 0;
}

internal sealed class StudioWindowOptions
{
    public double Width { get; set; }
    public double Height { get; set; }
    public double MinimumWidth { get; set; }
    public double MinimumHeight { get; set; }
    public double CompactStatusBreakpoint { get; set; }
    public double CompactStatusWidth { get; set; }
    public double FullStatusWidth { get; set; }

    internal bool IsValid => new[]
    {
        Width, Height, MinimumWidth, MinimumHeight, CompactStatusBreakpoint, CompactStatusWidth, FullStatusWidth
    }
        .All( value => double.IsFinite( value ) && value > 0 ) && Width >= MinimumWidth && Height >= MinimumHeight && FullStatusWidth >= CompactStatusWidth;
}

internal sealed class OperationTimingOptions
{
    private const int MaximumDelayMilliseconds = 60_000;

    public int DraftPreviewMilliseconds { get; set; }
    public int StyleOptimizationMilliseconds { get; set; }
    public int FindMilliseconds { get; set; }
    public int PositionMilliseconds { get; set; }
    public int ChangeNavigationMilliseconds { get; set; }
    public int SynchronizationMilliseconds { get; set; }
    public int SourceAnalysisMilliseconds { get; set; }
    public int DockScreenPollMilliseconds { get; set; }

    /// <summary>How long edits must pause before a crash recovery version is written.</summary>
    public int RecoveryMilliseconds { get; set; }

    /// <summary>The longest pause between two Shift taps that still opens Search Everywhere.</summary>
    public int DoubleShiftMilliseconds { get; set; }

    internal bool IsValid => new[]
    {
        DraftPreviewMilliseconds, StyleOptimizationMilliseconds, FindMilliseconds, PositionMilliseconds, ChangeNavigationMilliseconds, SynchronizationMilliseconds, SourceAnalysisMilliseconds
    }
        .All( value => value is >= 0 and <= MaximumDelayMilliseconds ) && DockScreenPollMilliseconds is > 0 and <= MaximumDelayMilliseconds
        && RecoveryMilliseconds is > 0 and <= MaximumDelayMilliseconds && DoubleShiftMilliseconds is > 0 and <= MaximumDelayMilliseconds;
}

internal sealed class PdfCacheOptions
{
    private const int MaximumPreviewDpi = 600;
    private const int MaximumConcurrentRenders = 8;
    private const int MaximumPermittedInputMiB = 768;

    public int CachedPages { get; set; }
    public long CacheBytes { get; set; }
    public int PreviewDpi { get; set; }
    public int ConcurrentRenders { get; set; }
    public int MaximumInputMiB { get; set; }

    internal bool IsValid => CachedPages > 0 && CacheBytes > 0 && PreviewDpi is > 0 and <= MaximumPreviewDpi && ConcurrentRenders is > 0 and <= MaximumConcurrentRenders && MaximumInputMiB is > 0 and <= MaximumPermittedInputMiB;
}

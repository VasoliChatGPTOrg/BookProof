namespace Vipl.BookProof.App.Configuration;

internal sealed class StudioOptions
{
    internal const string SectionName = "Studio";

    public StudioWindowOptions Window { get; init; } = new();
    public OperationTimingOptions Timing { get; init; } = new();
    public PdfCacheOptions Pdf { get; init; } = new();
    public DesignViewOptions Design { get; init; } = new();

    internal bool IsValid => Window.IsValid && Timing.IsValid && Pdf.IsValid && Design.IsValid;
}

internal sealed class DesignViewOptions
{
    public int VirtualizationThreshold { get; init; } = 200;
    public double OverscanViewports { get; init; } = 1;

    internal bool IsValid => VirtualizationThreshold > 0 && double.IsFinite( OverscanViewports ) && OverscanViewports >= 0;
}

internal sealed class StudioWindowOptions
{
    public double Width { get; init; }
    public double Height { get; init; }
    public double MinimumWidth { get; init; }
    public double MinimumHeight { get; init; }
    public double CompactStatusBreakpoint { get; init; }
    public double CompactStatusWidth { get; init; }
    public double FullStatusWidth { get; init; }

    internal bool IsValid => new[]
    {
        Width, Height, MinimumWidth, MinimumHeight, CompactStatusBreakpoint, CompactStatusWidth, FullStatusWidth
    }
        .All( value => double.IsFinite( value ) && value > 0 ) && Width >= MinimumWidth && Height >= MinimumHeight && FullStatusWidth >= CompactStatusWidth;
}

internal sealed class OperationTimingOptions
{
    private const int MaximumDelayMilliseconds = 60_000;

    public int DraftPreviewMilliseconds { get; init; }
    public int StyleOptimizationMilliseconds { get; init; }
    public int FindMilliseconds { get; init; }
    public int PositionMilliseconds { get; init; }
    public int ChangeNavigationMilliseconds { get; init; }
    public int SynchronizationMilliseconds { get; init; }
    public int SourceAnalysisMilliseconds { get; init; }
    public int DockScreenPollMilliseconds { get; init; }

    /// <summary>How long edits must pause before a crash recovery version is written.</summary>
    public int RecoveryMilliseconds { get; init; }

    /// <summary>The longest pause between two Shift taps that still opens Search Everywhere.</summary>
    public int DoubleShiftMilliseconds { get; init; }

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

    public int CachedPages { get; init; }
    public long CacheBytes { get; init; }
    public int PreviewDpi { get; init; }
    public int ConcurrentRenders { get; init; }
    public int MaximumInputMiB { get; init; }

    internal bool IsValid => CachedPages > 0 && CacheBytes > 0 && PreviewDpi is > 0 and <= MaximumPreviewDpi && ConcurrentRenders is > 0 and <= MaximumConcurrentRenders && MaximumInputMiB is > 0 and <= MaximumPermittedInputMiB;
}

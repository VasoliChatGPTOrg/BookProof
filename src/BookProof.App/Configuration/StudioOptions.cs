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

    internal bool IsValid => Window.IsValid && Timing.IsValid && Pdf.IsValid && Design.IsValid;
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

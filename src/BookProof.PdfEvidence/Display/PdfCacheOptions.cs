namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The bounded cache of rendered PDF pages: how many pages and bytes it keeps, the resolution and the number of pages it
/// renders at once, and the largest PDF it accepts. The host binds it from configuration, so the properties stay settable.
/// </summary>
public sealed class PdfCacheOptions
{
    private const int MaximumPreviewDpi = 600;
    private const int MaximumConcurrentRenders = 8;
    private const int MaximumPermittedInputMiB = 768;

    public int CachedPages { get; set; }
    public long CacheBytes { get; set; }
    public int PreviewDpi { get; set; }
    public int ConcurrentRenders { get; set; }
    public int MaximumInputMiB { get; set; }

    public bool IsValid => CachedPages > 0 && CacheBytes > 0 && PreviewDpi is > 0 and <= MaximumPreviewDpi && ConcurrentRenders is > 0 and <= MaximumConcurrentRenders && MaximumInputMiB is > 0 and <= MaximumPermittedInputMiB;
}

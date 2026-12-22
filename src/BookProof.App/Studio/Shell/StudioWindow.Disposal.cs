using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow : IDisposable
{
    /// <summary>The owners that the features create for this window when they are first used; each ends with it.</summary>
    private readonly OwnedResources _owned = new();

    private bool _disposed;

    /// <summary>
    /// Releases the background work, PDF scan and services this window owns. Closing calls it once, after the close handlers
    /// have cleaned up the views. What a feature creates on first use it adds to <see cref="_owned"/>; CA2213 keeps the rest of
    /// the list complete as fields are added.
    /// </summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        StopObservingFileSession();
        _printing?.Dispose();
        _browserPrintFile?.Dispose();
        _inputReplacement.Dispose();
        _liveProofing.Dispose();
        _pdfDisplayOperation.Dispose();
        _reviewRefresh.Dispose();
        _sourceEdits.Dispose();
        _sourceCompletion.Dispose();
#if BOOKPROOF_ZOTERO
        _zoteroWorkflow?.Dispose();
#endif
        _sourceWork.Dispose();
        _owned.Dispose();
        _recovery?.Dispose();
        _pdfDisplayGate.Dispose();
        _scan.Dispose();
        Announcer.Dispose();
        if ( !_handedOver )
        {
            _runtime.Dispose();
        }
    }
}

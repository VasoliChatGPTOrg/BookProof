namespace Vipl.BookProof.App;

public sealed partial class StudioWindow : IDisposable
{
    private bool _disposed;

    /// <summary>
    /// Releases the background work, PDF scan and services this window owns. Closing calls it once, after the close handlers
    /// have cleaned up the views; CA2213 keeps the list complete as fields are added.
    /// </summary>
    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        StopObservingFileSession();
        _changeTypes?.Dispose();
        _changeNavigator?.Dispose();
        _printing?.Dispose();
        _browserPrintFile?.Dispose();
#if BOOKPROOF_PUBLISHING
        _publicationPanel?.Dispose();
#endif
        _inputReplacement.Dispose();
        _liveProofing.Dispose();
        _pdfDisplayOperation.Dispose();
        ScanText.Dispose();
        PositionIndicator.Dispose();
        _resourcePreview?.Dispose();
        _reviewWorkflow?.Dispose();
        _reviewRefresh.Dispose();
        _sourceEdits.Dispose();
        _sourceCompletion.Dispose();
#if BOOKPROOF_ZOTERO
        _zoteroWorkflow?.Dispose();
#endif
        _sourceWork.Dispose();
        _coordinator?.Dispose();
        _uniformLayout?.Dispose();
        _maps?.Dispose();
        _dockReading?.Dispose();
        _dockReading = null;
        _recovery?.Dispose();
        _pdfPages?.Dispose();
        _pdfDisplayGate.Dispose();
        _scan.Dispose();
        Announcer.Dispose();
        if ( !_handedOver )
        {
            _runtime.Dispose();
        }
    }
}

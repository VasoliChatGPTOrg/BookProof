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
        _changeTypesWork.Dispose();
        _changeWork.Dispose();
        _draftReviewRefresh.Dispose();
        _printPreviewRefresh.Dispose();
        _printOutput.Dispose();
        _printPreview?.Dispose();
        _findWork.Dispose();
        _inputReplacement.Dispose();
        _liveProofing.Dispose();
        _pdfDisplayOperation.Dispose();
        _pdfTextWork.Dispose();
        _positionWork.Dispose();
        _recoveryWork.Dispose();
        _resourcePreviewWork.Dispose();
        _reviewActions.Dispose();
        _reviewBatches.Dispose();
        _reviewRefresh.Dispose();
        _sourceEdits.Dispose();
        _sourceCompletion.Dispose();
#if BOOKPROOF_ZOTERO
        _zoteroWebWork.Dispose();
#endif
        _sourceWork.Dispose();
        _syncWork.Dispose();
        _uniformMatchWork.Dispose();
        RetireNavigationMap();
        _navigationMapWork.Dispose();
        _dockReading?.Dispose();
        _dockReading = null;
        _recovery?.Dispose();
        _livePdfContinuous?.Dispose();
        _pdfDisplayGate.Dispose();
        _scan.Dispose();
        Announcer.Dispose();
        if ( !_handedOver )
        {
            _runtime.Dispose();
        }
    }
}

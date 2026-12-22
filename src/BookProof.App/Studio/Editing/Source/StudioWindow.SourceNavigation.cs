namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelSourceWork.
    private readonly LatestOperation _sourceWork = new();

    private void CancelSourceWork() => _sourceWork.Cancel();

    internal SourceNavigator Navigator => field ??= new( SourceSelectionHost, _sourceWork );

    private async Task FindSourceAsync( bool replace )
    {
        await FocusToolAsync( WorkspaceDockingState.FindPane );
        _findPanel.FocusSource( replace );
    }
}

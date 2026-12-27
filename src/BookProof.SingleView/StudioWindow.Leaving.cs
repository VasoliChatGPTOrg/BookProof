namespace Vipl.BookProof.App;

// Issue #518: a phone takes the application off the screen, and Android can show it in a new activity afterwards.
public sealed partial class StudioWindow
{
    /// <summary>Work still outstanding when the packaged mobile workflow times out.</summary>
    internal IReadOnlyList<string> PendingWork => Activity.Pending;

    /// <summary>
    /// A phone may end an application in the background without a word, also before the pause after which a workspace writes its recovery version. The reading
    /// positions are read while the views still have their size.
    /// </summary>
    internal Task KeepWorkAsync()
    {
        CaptureWorkspaceReading();
        return WriteRecoveryVersionAsync();
    }

    /// <summary>Shows the open books again after the view was taken out of its activity, because Design and the pages of a scan end with the view they are in.</summary>
    internal Task ShowAgainAsync() => _closed ? Task.CompletedTask : RefreshWorkspaceAsync( captureLocations: false, ReviewActions.CaptureSelection() );
}

using System.Globalization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private bool _handedOver;

    /// <summary>The window that took over this workspace in another interface language, once one has.</summary>
    private readonly CultureInfo _interfaceCulture = CultureInfo.CurrentUICulture;

    internal StudioWindow? Successor { get; private set; }

    /// <summary>The successor's adoption of this window's workspace; tests wait for it.</summary>
    internal Task AdoptionTask { get; private set; } = Task.CompletedTask;

    /// <summary>Offers every interface language this edition has text for and shows the chosen one at once (#521).</summary>
    private async Task SelectInterfaceLanguageAsync()
    {
        if ( await Dialogs.InterfaceLanguageAsync( this, UiLanguage.Request ) is { } chosen )
        {
            ChooseInterfaceLanguage( chosen );
        }
    }

    /// <summary>
    /// Saves the interface language and shows the open workspace in it at once. A window built in the new language adopts this
    /// window's session, workspace, project path and PDF with their drafts, undo history, selections and reading positions;
    /// a window without a live workspace, such as a preview, or a language the interface already uses only saves the choice.
    /// </summary>
    private void ChooseInterfaceLanguage( InterfaceLanguage language )
    {
        UiLanguage.Choose( language );
        if ( !_actionsAttached || Equals( UiLanguage.SavedCulture, _interfaceCulture ) )
        {
            GlobalStatus.Text = UiText.Format( _actionsAttached ? UiText.InterfaceLanguageApplied : UiText.InterfaceLanguageAppliesAtNextStart, language );
            return;
        }

        CaptureWorkspaceReading();
        UiLanguage.Apply();
        var successor = new StudioWindow( _runtime )
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = Position,
            MinWidth = MinWidth,
            MinHeight = MinHeight,
            Width = Width,
            Height = Height,
            WindowState = WindowState
        };
        Successor = successor;
        _handedOver = true;
        _liveClosingApproved = true;
        App.ReplaceMainWindow( this, successor );
        successor.Show();
        successor.AdoptionTask = successor.AdoptWorkspaceAsync( this, language );
        Close();
    }

    /// <summary>
    /// Takes over a predecessor's workspace without saving, marking or reloading it: the same session and workspace state, the
    /// project path, and the PDF with its calibration, then a recovery version so a crash loses nothing the predecessor kept.
    /// </summary>
    private async Task AdoptWorkspaceAsync( StudioWindow predecessor, InterfaceLanguage language )
    {
        var project = predecessor.Session.Project;
        var pdfSource = predecessor.PdfPages.Scan.SourcePath;
        await PresentWorkspaceAsync( () =>
            {
                State = predecessor.State;
                Session = predecessor.Session;
                _liveProjectPath = predecessor._liveProjectPath;
                ObserveFileSession();
            },
            () => project.PdfContent.IsDefault
                ? RefreshAfterStructureChangeAsync()
                : PdfPages.RestoreAsync( pdfSource ),
            UpdateFileCommands );
        GlobalStatus.Text = UiText.Format( UiText.InterfaceLanguageApplied, language );
        await WriteRecoveryVersionAsync();
    }
}

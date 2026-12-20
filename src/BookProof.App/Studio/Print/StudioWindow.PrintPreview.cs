namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PrintWorkspace? _printing;

    private PrintWorkspace Printing => _printing ??= new( new PrintHost( this ) );

    internal PrintPreviewPanel PrintPreview => Printing.PrintPreview;

    internal Task PrintPreviewTask => Printing.PrintPreviewTask;

    private bool PrintPreviewOffered => ActiveWorkspace.Kind == WorkspaceKind.Print && State.Mode == WorkMode.Edit && Session.Project.After is not null;

    private void QueuePrintPreview() => Printing.QueuePrintPreview();

    /// <summary>The preview as a pane of the workspace. The panel outlives the rebuilds of the workspace, so its print, view and images stay.</summary>
    private Border PrintPreviewPane()
    {
        var panel = Printing.PreparePreviewPane();
        return Panes.Frame( SourcePaneKind.Pdf, UiText.PrintPreviewCaption, PrintSettings.Profile.Name, panel, role: ControlsText.ReadOnly );
    }

    private void ShowPrintPreviewState() =>
        Printing.RefreshPreviewCommands( PrintRibbon.Commands.Values,
            ( id, active ) => ShowCommandToggle( id, active ),
            command => UpdateCommandAvailability( [ command.Id ], id => CommandTip( id, command.Title ) ) );
}

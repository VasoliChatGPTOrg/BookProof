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
        var panel = PrintPreview;
        switch ( panel.Parent )
        {
            case Panel parent:
                parent.Children.Remove( panel );
                break;
            case Decorator decorator:
                decorator.Child = null;
                break;
            case ContentControl host:
                host.Content = null;
                break;
        }

        QueuePrintPreview();
        return Panes.Frame( SourcePaneKind.Pdf, UiText.PrintPreviewCaption, PrintSettings.Profile.Name, panel, role: ControlsText.ReadOnly );
    }

    /// <summary>Shows the view of the preview in the commands that state it.</summary>
    private void ShowPrintPreviewState()
    {
        foreach ( var command in _printCommands.Values.Where( command => command is { Checkable: true, Binding.Preview: not null } ) )
        {
            ShowCommandToggle( command.Id, Printing.PrintPreviewCommandState( command.Binding.Preview!.Value ) );
        }

        ShowPrintCompareAvailability();
    }

    /// <summary>Enables Before and after while there is something to compare with; otherwise its tooltip says what it needs.</summary>
    private void ShowPrintCompareAvailability()
    {
        const string command = "print-compare";
        var reason = CommandUnavailable( command );
        var tip = reason ?? CommandTip( command, PrintSetupText.PrintCommandCompare );
        foreach ( var control in Commands.GetValueOrDefault( command ) ?? [] )
        {
            control.IsEnabled = reason is null;
            ToolTip.SetTip( control, tip );
            ToolTip.SetShowOnDisabled( control, true );
        }
    }
}

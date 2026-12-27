namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private PrintWorkspace? _printing;
    private bool _showPrintEditor;

    private PrintWorkspace Printing => _printing ??= new( new PrintHost( this ) );

    internal PrintPreviewPanel PrintPreview => Printing.PrintPreview;

    internal Task PrintPreviewTask => Printing.PrintPreviewTask;

    private bool PrintPreviewOffered => ActiveWorkspace.Kind == WorkspaceKind.Print && State.Mode == WorkMode.Edit && Session.Project.After is not null;

    private void QueuePrintPreview() => Printing.QueuePrintPreview();

    /// <summary>The preview as a pane of the workspace. The panel outlives the rebuilds of the workspace, so its print, view and images stay.</summary>
    private Border PrintPreviewPane()
    {
        var panel = Printing.PreparePreviewPane();
        var editor = new CheckBox
        {
            Content = UiText.EpubEditor,
            IsChecked = _showPrintEditor
        };
        Describe( editor, UiText.EpubEditor );
        var pane = Panes.Frame( SourcePaneKind.Pdf, UiText.PrintPreviewCaption, PrintSettings.Profile.Name, panel, role: ControlsText.ReadOnly, accessory: editor );
        pane.AttachedToVisualTree += ( _, _ ) => ApplyEditorVisibility();
        editor.IsCheckedChanged += ( _, _ ) =>
        {
            _showPrintEditor = editor.IsChecked == true;
            ApplyEditorVisibility();
        };
        return pane;

        // Keep the live editor and the user's divider weights intact while the preview occupies the whole row.
        void ApplyEditorVisibility()
        {
            if ( pane.Parent is not Grid columns )
                return;

            var count = columns.ColumnDefinitions.Count;
            foreach ( var child in columns.Children )
            {
                if ( child != pane )
                {
                    child.IsVisible = _showPrintEditor;
                }
            }

            Grid.SetColumn( pane, _showPrintEditor ? count - 1 : 0 );
            Grid.SetColumnSpan( pane, _showPrintEditor ? 1 : count );
        }
    }

    private void ShowPrintPreviewState() =>
        Printing.RefreshPreviewCommands( PrintRibbon.Commands.Values,
            ( id, active ) => ShowCommandToggle( id, active ),
            command => UpdateCommandAvailability( [ command.Id ], id => CommandTip( id, command.Title ) ) );
}

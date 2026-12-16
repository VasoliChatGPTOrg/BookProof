using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private WorkspaceLayoutPicker LayoutPicker => field ??= new( this, new LayoutPickerHost( this ), UiText.Lookup );

    private Button ProofingDictionariesMenu() => RibbonIconMenu( ProofingText.RibbonDictionaries,
        "dictionary",
        [ .. StudioCommandCatalog.On( StudioCommandSurface.ProofingDictionaries ).Select( command => ( command.Title, command.Id ) ),
            ( ProofingText.RibbonManageDictionaries, "manage-dictionaries" ),
            ( ControlsText.RibbonImport, "import-dictionary" ),
            ( ControlsText.RibbonExport, "export-dictionary" ) ] );

    private void RememberEditingArrangement( string command ) =>
        State.EditingArrangement = WorkspaceLayoutChoice.ArrangementFor( command );

    private sealed class LayoutPickerHost( StudioWindow window ) : ILayoutPickerHost
    {
        public WorkspaceLayoutChoice Active => WorkspaceLayoutChoice.Active( WorkspaceLayouts.Current( window.State ), window.State.EditingArrangement );
        public WorkspaceKind Workspace => window.ActiveWorkspace.Kind;
        public string WorkspaceTitle => StudioWorkspaces.Title( Workspace );
        public string? CustomName => window.CustomTabs.Workspace?.Name;

        public Control WorkspaceChoices( Flyout flyout ) => window.WorkspaceChoices( flyout );

        public Button Choice( string id, string title, Flyout flyout, Control content ) => window.GalleryListAction( id, title, flyout, content );

        public IEnumerable<Button> SavedLayouts( Flyout flyout )
        {
            foreach ( var saved in window.LayoutsByName.Read() )
            {
                var row = window.GalleryListAction( NamedLayoutPrefix + saved.Name, saved.Name, "panels", flyout );
                row.IsEnabled = window.WorkspaceLayoutUnavailable( LayoutCommand( saved.Kind ) ) is null;
                ToolTip.SetTip( row, UiText.Format( ControlsText.TwoPartDetail, saved.Name, LayoutTitle( saved.Kind ) ) );
                yield return row;
            }
        }

        public Control Actions( Flyout flyout )
        {
            return new StackPanel
            {
                Children =
                {
                    window.GalleryListAction( SaveLayoutAsCommand, UiText.SaveCurrentLayoutCommand, "save", flyout ),
                    window.GalleryListAction( ManageLayoutsCommand, UiText.ManageLayoutsCommand, "settings", flyout ),
                    window.GalleryListAction( "layout-reset", UiText.RibbonResetLayout, "reset-layout", flyout ),
                    window.GalleryListAction( CustomizeWorkspaceCommand, UiText.CustomizeRibbonCommand, "panels", flyout ),
                    window.GalleryListAction( ImportWorkspaceCommand, UiText.ImportWorkspaceCommand, "open", flyout ),
                    window.GalleryListAction( ExportWorkspaceCommand, UiText.ExportWorkspaceCommand, "save", flyout ),
                    window.GalleryListAction( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "document", flyout )
                }
            };
        }
    }
}

using Vipl.BookProof.Ribbon.Rendering;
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

    private sealed class LayoutPickerHost( StudioWindow window ) : ILayoutPickerHost
    {
        public WorkspaceLayoutChoice Active => WorkspaceLayoutChoice.Active( WorkspaceLayouts.Current( window.State ), window.State.EditingArrangement );
        public WorkspaceKind Workspace => window.ActiveWorkspace.Kind;
        public string WorkspaceTitle => StudioWorkspaces.Title( Workspace );
        public GalleryActions Rows => window.GalleryRows;
        public CustomWorkspace? Custom => window.CustomTabs.Workspace;
        public IEnumerable<( WorkspaceKind Kind, string Command, string Icon )> BuiltIn => window.Workspaces.Choices;
        public IEnumerable<CustomWorkspace> Templates => window._runtime.WorkspaceTemplates;
        public IEnumerable<CustomWorkspace> Kept => window.KeptWorkspaces();
        public IEnumerable<NamedWorkspaceLayout> Saved => window.LayoutsByName.Read();
        public bool Available( WorkspaceKind kind ) => window.WorkspaceUnavailable( kind ) is null;
        public bool Available( WorkspaceLayoutKind kind ) => window.WorkspaceLayoutUnavailable( LayoutCommand( kind ) ) is null;
        public string Title( WorkspaceKind kind ) => StudioWorkspaces.Title( kind );
        public string Title( WorkspaceLayoutKind kind ) => LayoutTitle( kind );

        public IEnumerable<( string Command, string Title, string Icon )> Actions =>
        [
            ( SaveLayoutAsCommand, UiText.SaveCurrentLayoutCommand, "save" ),
            ( ManageLayoutsCommand, UiText.ManageLayoutsCommand, "settings" ),
            ( "layout-reset", UiText.RibbonResetLayout, "reset-layout" ),
            ( CustomizeWorkspaceCommand, UiText.CustomizeRibbonCommand, "panels" ),
            ( ImportWorkspaceCommand, UiText.ImportWorkspaceCommand, "open" ),
            ( ExportWorkspaceCommand, UiText.ExportWorkspaceCommand, "save" ),
            ( "maximize-editor", DocumentSurfacesText.MaximizeEditor, "document" )
        ];
    }
}

using Vipl.BookProof.Ribbon.Workspaces;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string NamedLayoutPrefix = WorkspaceLayoutPicker.NamedLayoutPrefix;
    private const string SaveLayoutAsCommand = "layout-save-as";
    private const string ManageLayoutsCommand = "layout-manage";

    private LayoutLibrary LayoutsByName => field ??= new( _runtime.NamedLayouts, () => _closed ? null : Session, UiText.Lookup );

    internal IEnumerable<string> SavedLayoutNames() => LayoutsByName.Read().Select( layout => layout.Name );

    private static string LayoutCommand( WorkspaceLayoutKind kind ) => WorkspaceLayoutChoice.CommandFor( kind );

    private Task SaveLayoutAsAsync() => ShowLayoutResultAsync( LayoutsByName.SaveAsAsync( request => Dialogs.LayoutNameAsync( this, request ), () => Arrangement.Capture() ) );

    private Task ApplyNamedLayoutAsync( string name ) => ShowLayoutResultAsync( LayoutsByName.ApplyAsync( name, Layouts ) );

    private Task ManageLayoutsAsync() => ShowLayoutResultAsync( LayoutsByName.ManageAsync( request => Dialogs.ManageLayoutsAsync( this, request, LayoutTitle ) ) );

    private async Task ShowLayoutResultAsync( Task<string?> result )
    {
        if ( await result is { } message )
        {
            GlobalStatus.Text = message;
        }
    }

    private void RegisterNamedLayouts()
    {
        _commandRouter.Register( SaveLayoutAsCommand, SaveLayoutAsAsync, () => WorkspaceLayoutUnavailable( "layout-save" ) );
        _commandRouter.Register( ManageLayoutsCommand, ManageLayoutsAsync );
        _commandRouter.RegisterPrefix( NamedLayoutPrefix, id => ApplyNamedLayoutAsync( id[ NamedLayoutPrefix.Length .. ] ) );
    }
}

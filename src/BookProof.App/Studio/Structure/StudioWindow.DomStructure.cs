namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DomInspector StructureInspector => field ??= new( _inspector.DomTree, _inspector.Breadcrumb,
        location => Activity.Track( OpenExplorerLocationAsync( location ) ), error => ShowOperationFailure( error, UiText.Inspector ) );
}

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ResourcePreviewPresenter PreviewPresenter => field ??= _owned.Add( new ResourcePreviewPresenter( _inspector.ResourcePreview, _inspector.ResourceStatus ) );

    private void RegisterResourceCommands()
    {
        SessionViews.Add( ClearResourceInspection );
        StructureEditor.RegisterResources( _commandRouter );
    }

    private void InspectResource( ExplorerResource resource ) => StructureEditor.InspectResource( new( resource.Side, resource.Path ) );

    private void ShowResource( Book book, DocumentLocation location, BookResource resource, string? unavailable, bool reveal )
    {
        _inspector.ResourceDetails.Text = UiText.Format( EpubStructureText.CommittedResourceDetails,
            location.Side,
            book.Name,
            resource.Path,
            ResourceExplorer.ResourceGroupLabel( resource.Group ),
            resource.MediaType,
            resource.ByteLength,
            unavailable ?? EpubStructureText.ReplacementKeepsThePathReferencesAndManifestEntry );
        _inspector.Resource.IsVisible = true;
        _inspector.StructurePanel.IsVisible = false;
        foreach ( var control in Commands.GetValueOrDefault( "replace-resource" ) ?? [] )
        {
            control.IsEnabled = unavailable is null;
        }

        PreviewPresenter.Show( location.Side, resource, book.Resources[ resource.Path ] );
        _ = Activity.Track( PreviewPresenter.Loading );
        if ( !reveal )
            return;
        State.InspectorHidden = false;
        State.InspectorPinned = true;
        ApplyResponsiveWorkspace();
        SelectTab( _inspector.Tabs, InspectorTab.Structure );
        GlobalStatus.Text = UiText.Format( EpubStructureText.ResourceMetadataInInspector, location.Side, resource.Path );
    }

    private void ClearResourceInspection()
    {
        StructureEditor.LeaveResource();
        PreviewPresenter.Clear();
        _inspector.Resource.IsVisible = false;
        _inspector.StructurePanel.IsVisible = true;
    }
}
